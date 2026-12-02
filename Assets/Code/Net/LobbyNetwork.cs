using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fusion;
using Fusion.Sockets;
using UnityEngine;
using UnityEngine.SceneManagement;

public class LobbyNetwork : MonoBehaviour, INetworkRunnerCallbacks
{
    public enum State { Idle, Connecting, ConnectedToPhoton, Joining, InLobby, Starting, InGame, Failed }

    public const int AvatarCount = 10;
    public const int MaxPlayers = 4;

    public static LobbyNetwork Instance { get; private set; }
    // Fired when Photon disconnects or shuts down unexpectedly while in a gameplay scene
    public static event Action<string> UnexpectedGameDisconnect;

    public LobbyPlayer lobbyPlayerPrefab;

    [Header("Gameplay")]
    [Tooltip("Name of the map scene to load when the first player presses PLAY. It must be in Build Settings.")]
    public string gameSceneName = "SimpleScene";

    public event Action<State, string> OnStateChanged;
    public event Action<PlayerRef, bool> OnMasterClientChanged;
    public event Action<IReadOnlyList<SessionInfo>> OnSessionListChanged;

    public State CurrentState { get; private set; } = State.Idle;
    public NetworkRunner Runner { get; private set; }
    public PlayerRef MasterClient { get; private set; } = PlayerRef.None;

    public IReadOnlyList<SessionInfo> CachedSessions => _cachedSessions;

    PlayerRef _lastMaster = PlayerRef.None;
    List<SessionInfo> _cachedSessions = new List<SessionInfo>();
    bool _isLeaving;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            if (GetComponent<GoogleAPI>() != null)
                Destroy(this);
            else
                Destroy(gameObject);
            return;
        }
        Instance = this;

        Application.runInBackground = true;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void OnApplicationQuit()
    {
        if (Runner != null && !Runner.IsShutdown)
        {
            Runner.Shutdown();
        }
    }

    void Update()
    {
        PollMasterClient();
        EnsureRoomStaysOpenInLobby();
    }

    void EnsureRoomStaysOpenInLobby()
    {
        if (CurrentState != State.InLobby || !IsFirstPlayer) return;
        if (Runner == null || !Runner.SessionInfo.IsValid) return;

        if (!Runner.SessionInfo.IsOpen)
            Runner.SessionInfo.IsOpen = true;
        if (!Runner.SessionInfo.IsVisible)
            Runner.SessionInfo.IsVisible = true;
    }

    void PollMasterClient()
    {
        PlayerRef master = PlayerRef.None;
        if (Runner != null && Runner.IsRunning && Runner.GameMode == GameMode.Shared)
            master = Runner.GetMasterClient();

        if (master == _lastMaster) return;

        bool hadPreviousMaster = _lastMaster.IsRealPlayer;
        _lastMaster = master;
        MasterClient = master;

        if (!master.IsRealPlayer || !hadPreviousMaster) return;

        bool localIsMaster = Runner != null && master == Runner.LocalPlayer;
        OnMasterClientChanged?.Invoke(master, localIsMaster);
    }

    void SetState(State state, string message)
    {
        CurrentState = state;
        OnStateChanged?.Invoke(state, message);
    }

    void EnsureRunnerExists()
    {
        if (Runner != null) return;

        var runnerGo = new GameObject("FusionNetworkRunner");
        runnerGo.transform.SetParent(transform);

        Runner = runnerGo.AddComponent<NetworkRunner>();
        Runner.ProvideInput = false;
        Runner.AddCallbacks(this);
    }

    async Task DestroyRunnerSafelyAsync(NetworkRunner targetRunner)
    {
        if (targetRunner == null) return;

        targetRunner.RemoveCallbacks(this);
        if (Runner == targetRunner)
            Runner = null;

        if (targetRunner.gameObject != null)
            Destroy(targetRunner.gameObject);

        await Task.Yield();
    }

    public async Task<bool> ConnectToPhotonAsync()
    {
        if (_isLeaving) return false;
        if (CurrentState == State.Connecting || CurrentState == State.Joining) return false;
        if (CurrentState == State.ConnectedToPhoton || CurrentState == State.InLobby) return true;

        SetState(State.Connecting, "Connecting to Photon...");
        EnsureRunnerExists();

        var result = await Runner.JoinSessionLobby(SessionLobby.Shared);
        if (!result.Ok)
        {
            await DestroyRunnerSafelyAsync(Runner);
            SetState(State.Failed, $"Photon connect failed: {result.ShutdownReason}");
            return false;
        }

        SetState(State.ConnectedToPhoton, "Connected to Lobby.");
        return true;
    }

    public async Task<bool> QuickJoinAsync()
    {
        if (_isLeaving) return false;

        if (CurrentState == State.Idle || CurrentState == State.Failed || Runner == null)
        {
            if (!await ConnectToPhotonAsync()) return false;
        }
        if (CurrentState == State.Joining || CurrentState == State.InLobby) return false;

        SetState(State.Joining, "Looking for a room...");

        var result = await Runner.StartGame(new StartGameArgs
        {
            GameMode = GameMode.Shared,
            SessionName = null,
            PlayerCount = MaxPlayers,
            MatchmakingMode = Photon.Realtime.MatchmakingMode.FillRoom,
            EnableClientSessionCreation = true,
            SceneManager = Runner.GetComponent<INetworkSceneManager>() ?? Runner.gameObject.AddComponent<NetworkSceneManagerDefault>(),
            ObjectProvider = Runner.GetComponent<INetworkObjectProvider>() ?? Runner.gameObject.AddComponent<NetworkObjectProviderDefault>(),
        });

        if (!result.Ok)
        {
            await DestroyRunnerSafelyAsync(Runner);
            SetState(State.Failed, $"Quick Join failed: {result.ShutdownReason}");
            return false;
        }

        SpawnLocalPlayer();
        SetState(State.InLobby, $"Joined room {Runner.SessionInfo.Name}");
        return true;
    }

    /// <summary>���ҧ��ͧ���� �ͧ�Ѻ��� Public ��� Private (��������ʼ�ҹ)</summary>
    public async Task<bool> CreateRoomAsync(string customRoomName = null, bool isPrivate = false, string password = null)
    {
        if (_isLeaving) return false;

        if (CurrentState == State.Idle || CurrentState == State.Failed || Runner == null)
        {
            if (!await ConnectToPhotonAsync()) return false;
        }
        if (CurrentState == State.Joining || CurrentState == State.InLobby) return false;

        SetState(State.Joining, "Creating room...");

        string hostName = GoogleAPI.instance != null && !string.IsNullOrEmpty(GoogleAPI.instance.username)
            ? GoogleAPI.instance.username
            : "Player";

        string displayRoomName = string.IsNullOrWhiteSpace(customRoomName)
            ? $"{hostName}'s Room"
            : customRoomName.Trim();

        string cleanPassword = isPrivate && !string.IsNullOrEmpty(password) ? password.Trim() : "";
        string uniqueSessionId = $"Room_{Guid.NewGuid().ToString("N").Substring(0, 6)}";

        var sessionProps = new Dictionary<string, SessionProperty>
        {
            { "roomName", displayRoomName },
            { "hostName", hostName },
            { "isPrivate", isPrivate ? 1 : 0 },
            { "password", cleanPassword }
        };

        var result = await Runner.StartGame(new StartGameArgs
        {
            GameMode = GameMode.Shared,
            SessionName = uniqueSessionId,
            SessionProperties = sessionProps,
            PlayerCount = MaxPlayers,
            IsVisible = true,
            IsOpen = true,
            EnableClientSessionCreation = true,
            SceneManager = Runner.GetComponent<INetworkSceneManager>() ?? Runner.gameObject.AddComponent<NetworkSceneManagerDefault>(),
            ObjectProvider = Runner.GetComponent<INetworkObjectProvider>() ?? Runner.gameObject.AddComponent<NetworkObjectProviderDefault>(),
        });

        if (!result.Ok)
        {
            await DestroyRunnerSafelyAsync(Runner);
            SetState(State.Failed, $"Create room failed: {result.ShutdownReason}");
            return false;
        }

        SpawnLocalPlayer();
        SetState(State.InLobby, $"Created room: {displayRoomName}");
        return true;
    }

    /// <summary>���������ͧ������������Ǩҡ��¡��</summary>
    public async Task<bool> JoinRoomAsync(string sessionName)
    {
        if (_isLeaving || string.IsNullOrEmpty(sessionName)) return false;

        if (CurrentState == State.Idle || CurrentState == State.Failed || Runner == null)
        {
            if (!await ConnectToPhotonAsync()) return false;
        }
        if (CurrentState == State.Joining || CurrentState == State.InLobby) return false;

        SetState(State.Joining, "Joining room...");

        var result = await Runner.StartGame(new StartGameArgs
        {
            GameMode = GameMode.Shared,
            SessionName = sessionName,
            EnableClientSessionCreation = false,
            SceneManager = Runner.GetComponent<INetworkSceneManager>() ?? Runner.gameObject.AddComponent<NetworkSceneManagerDefault>(),
            ObjectProvider = Runner.GetComponent<INetworkObjectProvider>() ?? Runner.gameObject.AddComponent<NetworkObjectProviderDefault>(),
        });

        if (!result.Ok)
        {
            await DestroyRunnerSafelyAsync(Runner);
            SetState(State.Failed, $"Join room failed: {result.ShutdownReason}");
            return false;
        }

        SpawnLocalPlayer();
        SetState(State.InLobby, $"Joined room {Runner.SessionInfo.Name}");
        return true;
    }

    public bool IsFirstPlayer => Runner != null && Runner.IsRunning && Runner.IsSharedModeMasterClient;

    public void StartGame()
    {
        if (!IsFirstPlayer)
        {
            Debug.LogWarning("[LobbyNetwork] Only the first player (master client) can start the game.");
            return;
        }
        if (string.IsNullOrEmpty(gameSceneName))
        {
            Debug.LogError("[LobbyNetwork] gameSceneName is not set.");
            return;
        }

        string targetScene = gameSceneName.Trim();
        if (targetScene.Equals("Dev_Kulphat", StringComparison.OrdinalIgnoreCase) ||
            targetScene.Equals("TestScene", StringComparison.OrdinalIgnoreCase) ||
            targetScene.Equals("Map1", StringComparison.OrdinalIgnoreCase))
        {
            targetScene = "Dev_Kulpat";
        }

        if (Runner != null && Runner.SessionInfo.IsValid)
            Runner.SessionInfo.IsOpen = false;

        GrimoireLoadingScreenUI.Show(
            GameLocalization.T("ENTERING THE REALM", "กำลังเข้าสู่โลกแห่งการผจญภัย"),
            GameLocalization.T("Summoning party & loading world...", "กำลังอัญเชิญปาร์ตี้และโหลดแผนที่..."));

        SetState(State.Starting, "Loading the map...");
        Runner.LoadScene(targetScene, LoadSceneMode.Single);
    }

    void SpawnLocalPlayer()
    {
        if (lobbyPlayerPrefab == null)
        {
            Debug.LogError("[LobbyNetwork] lobbyPlayerPrefab is not assigned.");
            return;
        }
        if (LobbyPlayer.Local != null) return;

        Runner.Spawn(lobbyPlayerPrefab, Vector3.zero, Quaternion.identity, Runner.LocalPlayer);
    }

    public async void LeaveLobby()
    {
        if (_isLeaving) return;
        _isLeaving = true;

        var oldRunner = Runner;
        if (oldRunner != null)
        {
            oldRunner.RemoveCallbacks(this);
            Runner = null;
            await oldRunner.Shutdown();
            await DestroyRunnerSafelyAsync(oldRunner);
        }

        ResetLocalLobbyCache();
        _isLeaving = false;

        SetState(State.Idle, "Left the room.");
        await ConnectToPhotonAsync();
    }

    void ResetLocalLobbyCache()
    {
        LobbyPlayer.All.Clear();
        _cachedSessions.Clear();
        MasterClient = PlayerRef.None;
        _lastMaster = PlayerRef.None;
    }

    public void OnPlayerJoined(NetworkRunner runner, PlayerRef player) { }

    public void OnPlayerLeft(NetworkRunner runner, PlayerRef player)
    {
        for (int i = LobbyPlayer.All.Count - 1; i >= 0; i--)
        {
            var lp = LobbyPlayer.All[i];
            if (lp == null || lp.Object == null)
            {
                LobbyPlayer.All.RemoveAt(i);
                continue;
            }

            if (lp.Object.InputAuthority == player)
            {
                if (lp.Object.HasStateAuthority && runner != null && runner.IsRunning)
                {
                    runner.Despawn(lp.Object);
                }
                LobbyPlayer.All.RemoveAt(i);
            }
        }

        PollMasterClient();
        EnsureRoomStaysOpenInLobby();
    }

    public async Task LeaveGameAndReturnToLobbyAsync(string lobbySceneName = "Lobby")
    {
        if (_isLeaving) return;
        _isLeaving = true;
        try
        {
            GrimoireLoadingScreenUI.Show(
                GameLocalization.T("RETURNING TO LOBBY", "กำลังกลับสู่หน้าล็อบบี้"),
                GameLocalization.T("Saving character progress...", "กำลังบันทึกความคืบหน้าตัวละคร..."));
            if (PlayerSaveManager.Instance != null) PlayerSaveManager.Instance.SaveNow("ReturnToLobby");
            await DestroyRunnerSafelyAsync(Runner);
            ResetLocalLobbyCache();
            SetState(State.Idle, "Returning to Lobby...");
            GameplayInput.ClearAllBlockers("ReturnToLobby");
            SceneManager.LoadScene(lobbySceneName, LoadSceneMode.Single);
        }
        finally
        {
            _isLeaving = false;
        }
    }

    private static bool IsInGameplayScene()
    {
        string sceneName = SceneManager.GetActiveScene().name;
        return !string.IsNullOrEmpty(sceneName) &&
               !sceneName.StartsWith("Lobby", StringComparison.OrdinalIgnoreCase);
    }

    public void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason)
    {
        if (_isLeaving) return;
        if (Runner != null && Runner != runner) return;

        GrimoireLoadingScreenUI.Hide(0f);
        bool wasInGameplay = CurrentState == State.InGame || IsInGameplayScene();
        _ = HandleExternalShutdownAsync(runner, shutdownReason, wasInGameplay);
    }

    async Task HandleExternalShutdownAsync(NetworkRunner runner, ShutdownReason shutdownReason, bool wasInGameplay)
    {
        if (wasInGameplay && PlayerSaveManager.Instance != null)
        {
            PlayerSaveManager.Instance.SaveNow("NetworkShutdown");
        }
        await DestroyRunnerSafelyAsync(runner);
        ResetLocalLobbyCache();
        SetState(State.Idle, $"Disconnected ({shutdownReason}).");

        if (wasInGameplay)
        {
            UnexpectedGameDisconnect?.Invoke($"Disconnected from room ({shutdownReason}).");
            return;
        }

        await ConnectToPhotonAsync();
    }

    public void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason)
    {
        GrimoireLoadingScreenUI.Hide(0f);
        SetState(State.Failed, $"Disconnected: {reason}");
        if (!_isLeaving && (CurrentState == State.InGame || IsInGameplayScene()))
        {
            if (PlayerSaveManager.Instance != null) PlayerSaveManager.Instance.SaveNow("DisconnectedFromServer");
            UnexpectedGameDisconnect?.Invoke($"Lost connection to server ({reason}).");
        }
    }

    public void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason)
    {
        GrimoireLoadingScreenUI.Hide(0f);
        SetState(State.Failed, $"Connect failed: {reason}");
    }

    public void OnSessionListUpdated(NetworkRunner runner, List<SessionInfo> sessionList)
    {
        _cachedSessions = sessionList != null ? new List<SessionInfo>(sessionList) : new List<SessionInfo>();
        OnSessionListChanged?.Invoke(_cachedSessions);
    }

    public void OnInput(NetworkRunner runner, NetworkInput input) { }
    public void OnInputMissing(NetworkRunner runner, PlayerRef player, NetworkInput input) { }
    public void OnConnectedToServer(NetworkRunner runner) { }
    public void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token) { }
    public void OnUserSimulationMessage(NetworkRunner runner) { }
    public void OnCustomAuthenticationResponse(NetworkRunner runner, Dictionary<string, object> data) { }
    public void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken) { }
    public void OnSceneLoadDone(NetworkRunner runner)
    {
        if (CurrentState == State.Starting) SetState(State.InGame, "In game.");
        GrimoireLoadingScreenUI.Hide(0.45f);
    }
    public void OnSceneLoadStart(NetworkRunner runner)
    {
        if (!GrimoireLoadingScreenUI.IsVisible)
        {
            GrimoireLoadingScreenUI.Show(
                GameLocalization.T("ENTERING THE REALM", "กำลังเข้าสู่โลกแห่งการผจญภัย"),
                GameLocalization.T("Synchronizing with host & loading map...", "กำลังเชื่อมต่อกับหัวหน้าห้องและโหลดแผนที่..."));
        }
    }
    public void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
    public void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
    public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ReadOnlySpan<byte> data) { }
    public void OnReliableDataProgress(NetworkRunner runner, PlayerRef player, ReliableKey key, float progress) { }
}