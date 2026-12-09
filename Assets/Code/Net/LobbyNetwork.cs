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
    public const int MinRoomPlayers = 4;
    public const int DefaultMaxPlayers = 4;
    public const int MaxPlayers = 8;
    public const string DefaultFixedRegion = "asia";

    /// <summary>
    /// คืนค่า FusionAppSettings ที่ล็อก AppVersion ตาม Application.version และบังคับ FixedRegion = "asia" (ถ้าไม่ได้ตั้งไว้)
    /// เพื่อป้องกันคนเล่นคนละแพตช์ (เช่น 1.0.3 vs 1.0.4) หรืออยู่คนละ ISP ในไทยถูกโยนไปคนละ Region จนหาห้องกันไม่เจอ
    /// </summary>
    public static Fusion.Photon.Realtime.FusionAppSettings BuildScopedPhotonAppSettings()
    {
        var global = Fusion.Photon.Realtime.PhotonAppSettings.Global;
        var copy = (global != null && global.AppSettings != null)
            ? global.AppSettings.GetCopy()
            : new Fusion.Photon.Realtime.FusionAppSettings();

        string ver = Application.version;
        if (!string.IsNullOrWhiteSpace(ver))
            copy.AppVersion = ver.Trim();
        else if (string.IsNullOrWhiteSpace(copy.AppVersion))
            copy.AppVersion = "1.0.4";

        if (string.IsNullOrWhiteSpace(copy.FixedRegion))
            copy.FixedRegion = DefaultFixedRegion;

        return copy;
    }

    public static LobbyNetwork Instance { get; private set; }
    // Fired when Photon disconnects or shuts down unexpectedly while in a gameplay scene
    public static event Action<string> UnexpectedGameDisconnect;

    public LobbyPlayer lobbyPlayerPrefab;

    [Header("Gameplay")]
    [Tooltip("Name of the map scene to load when the first player presses PLAY. It must be in Build Settings.")]
    public string gameSceneName = "MMORPG_WorldMap";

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

    public string LastSessionName { get; private set; }
    public string LastRoomDisplayName { get; private set; }
    public bool LastRoomIsPrivate { get; private set; }
    public string LastRoomPassword { get; private set; }
    public int LastRoomMaxPlayers { get; private set; } = DefaultMaxPlayers;
    public string LastGameSceneName { get; private set; } = "MMORPG_WorldMap";

    /// <summary>จำนวนผู้เล่นสูงสุดจริงของห้องปัจจุบัน (4–8 ตามที่ Host ตั้งไว้ตอนสร้างห้อง)</summary>
    public int ActiveRoomMaxPlayers
    {
        get
        {
            if (Runner != null && Runner.SessionInfo.IsValid && Runner.SessionInfo.MaxPlayers > 0)
                return Mathf.Clamp(Runner.SessionInfo.MaxPlayers, MinRoomPlayers, MaxPlayers);
            return Mathf.Clamp(LastRoomMaxPlayers, MinRoomPlayers, MaxPlayers);
        }
    }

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
        if (transform.parent == null)
            DontDestroyOnLoad(gameObject);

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

        var scopedSettings = BuildScopedPhotonAppSettings();
        var result = await Runner.JoinSessionLobby(SessionLobby.Shared, customAppSettings: scopedSettings);
        if (!result.Ok)
        {
            await DestroyRunnerSafelyAsync(Runner);
            SetState(State.Failed, $"Photon connect failed: {result.ShutdownReason}");
            return false;
        }

        SetState(State.ConnectedToPhoton, "Connected to Lobby.");
        return true;
    }

    /// <summary>รีเฟรชรายการห้องสดจาก Photon SessionLobby (หากค้างหรือหลุดจาก SessionLobby จะเชื่อมต่อใหม่ให้ทันที)</summary>
    public async Task<bool> ForceRefreshSessionListAsync()
    {
        if (_isLeaving) return false;
        if (CurrentState == State.InLobby || CurrentState == State.Starting || CurrentState == State.InGame || CurrentState == State.Joining)
            return false;

        if (Runner != null)
        {
            var oldRunner = Runner;
            if (!oldRunner.IsShutdown)
            {
                try { await oldRunner.Shutdown(); } catch { }
            }
            await DestroyRunnerSafelyAsync(oldRunner);
            SetState(State.Idle, "Refreshing room list...");
        }
        return await ConnectToPhotonAsync();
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

        // ค้นหาห้อง Public ที่ยังว่างและยังไม่เข้าเกม (รองรับทุกขนาด 4–8 คน) จาก Session List ก่อน เพื่อไม่ให้ Quick Join ข้ามห้อง 5–8 คน
        SessionInfo bestPublicRoom = default;
        bool foundPublicRoom = false;
        if (_cachedSessions != null)
        {
            for (int i = 0; i < _cachedSessions.Count; i++)
            {
                var s = _cachedSessions[i];
                if (!s.IsValid || !s.IsVisible || !s.IsOpen) continue;
                int cap = s.MaxPlayers > 0 ? s.MaxPlayers : DefaultMaxPlayers;
                if (s.PlayerCount >= cap) continue;
                bool sPriv = s.Properties != null && s.Properties.TryGetValue("isPrivate", out var privP) && ((int)privP) != 0;
                bool sInGame = s.Properties != null && s.Properties.TryGetValue("inGame", out var igP) && ((int)igP) != 0;
                if (sPriv || sInGame) continue;
                if (!foundPublicRoom || s.PlayerCount > bestPublicRoom.PlayerCount)
                {
                    bestPublicRoom = s;
                    foundPublicRoom = true;
                }
            }
        }
        if (foundPublicRoom && !string.IsNullOrEmpty(bestPublicRoom.Name))
        {
            SetState(State.ConnectedToPhoton, "Joining open room...");
            return await JoinRoomAsync(bestPublicRoom.Name, isPrivate: false, password: "");
        }

        var quickFilter = new Dictionary<string, SessionProperty>
        {
            { "isPrivate", 0 },
            { "inGame", 0 }
        };

        var result = await Runner.StartGame(new StartGameArgs
        {
            GameMode = GameMode.Shared,
            SessionName = null,
            SessionProperties = quickFilter,
            PlayerCount = DefaultMaxPlayers,
            MatchmakingMode = Photon.Realtime.MatchmakingMode.FillRoom,
            EnableClientSessionCreation = true,
            CustomPhotonAppSettings = BuildScopedPhotonAppSettings(),
            SceneManager = Runner.GetComponent<INetworkSceneManager>() ?? Runner.gameObject.AddComponent<NetworkSceneManagerDefault>(),
            ObjectProvider = Runner.GetComponent<INetworkObjectProvider>() ?? Runner.gameObject.AddComponent<NetworkObjectProviderDefault>(),
        });

        if (!result.Ok)
        {
            await DestroyRunnerSafelyAsync(Runner);
            SetState(State.Failed, $"Quick Join failed: {result.ShutdownReason}");
            return false;
        }

        RecordCurrentSessionForReconnect(
            Runner.SessionInfo.IsValid ? Runner.SessionInfo.Name : null,
            displayRoomName: null,
            isPrivate: false,
            password: "",
            maxPlayers: Runner.SessionInfo.IsValid && Runner.SessionInfo.MaxPlayers > 0 ? Runner.SessionInfo.MaxPlayers : DefaultMaxPlayers);

        SpawnLocalPlayer();
        SetState(State.InLobby, $"Joined room {Runner.SessionInfo.Name}");
        return true;
    }

    /// <summary>���ҧ��ͧ���� �ͧ�Ѻ��� Public ��� Private (��������ʼ�ҹ)</summary>
    public async Task<bool> CreateRoomAsync(string customRoomName = null, bool isPrivate = false, string password = null, int maxPlayers = DefaultMaxPlayers)
    {
        if (_isLeaving) return false;
        int clampedMaxPlayers = Mathf.Clamp(maxPlayers, MinRoomPlayers, MaxPlayers);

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

        string uniqueSessionId = $"Room_{Guid.NewGuid().ToString("N").Substring(0, 6)}";
        string cleanPassword = isPrivate && !string.IsNullOrEmpty(password) ? password.Trim() : "";
        string passwordHash = string.IsNullOrEmpty(cleanPassword) ? "" : ComputePasswordHash(cleanPassword, uniqueSessionId);

        var sessionProps = new Dictionary<string, SessionProperty>
        {
            { "roomName", displayRoomName },
            { "hostName", hostName },
            { "isPrivate", isPrivate ? 1 : 0 },
            { "passwordHash", passwordHash },
            { "inGame", 0 }
        };

        var result = await Runner.StartGame(new StartGameArgs
        {
            GameMode = GameMode.Shared,
            SessionName = uniqueSessionId,
            SessionProperties = sessionProps,
            PlayerCount = clampedMaxPlayers,
            IsVisible = true,
            IsOpen = true,
            EnableClientSessionCreation = true,
            CustomPhotonAppSettings = BuildScopedPhotonAppSettings(),
            SceneManager = Runner.GetComponent<INetworkSceneManager>() ?? Runner.gameObject.AddComponent<NetworkSceneManagerDefault>(),
            ObjectProvider = Runner.GetComponent<INetworkObjectProvider>() ?? Runner.gameObject.AddComponent<NetworkObjectProviderDefault>(),
        });

        if (!result.Ok)
        {
            await DestroyRunnerSafelyAsync(Runner);
            SetState(State.Failed, $"Create room failed: {result.ShutdownReason}");
            return false;
        }

        RecordCurrentSessionForReconnect(uniqueSessionId, displayRoomName, isPrivate, cleanPassword, clampedMaxPlayers);

        SpawnLocalPlayer();
        SetState(State.InLobby, $"Created room: {displayRoomName}");
        return true;
    }

    /// <summary>���������ͧ������������Ǩҡ��¡��</summary>
    public async Task<bool> JoinRoomAsync(string sessionName, bool isPrivate = false, string password = "")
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
            CustomPhotonAppSettings = BuildScopedPhotonAppSettings(),
            SceneManager = Runner.GetComponent<INetworkSceneManager>() ?? Runner.gameObject.AddComponent<NetworkSceneManagerDefault>(),
            ObjectProvider = Runner.GetComponent<INetworkObjectProvider>() ?? Runner.gameObject.AddComponent<NetworkObjectProviderDefault>(),
        });

        if (!result.Ok)
        {
            await DestroyRunnerSafelyAsync(Runner);
            SetState(State.Failed, $"Join room failed: {result.ShutdownReason}");
            return false;
        }

        string roomDisplay = null;
        bool roomInGame = false;
        string expectedHash = null;
        string legacyPlainPassword = null;
        if (Runner.SessionInfo.IsValid && Runner.SessionInfo.Properties != null)
        {
            if (Runner.SessionInfo.Properties.TryGetValue("roomName", out var rnProp))
                roomDisplay = (string)rnProp;
            if (Runner.SessionInfo.Properties.TryGetValue("isPrivate", out var privProp))
                isPrivate = ((int)privProp) != 0;
            if (Runner.SessionInfo.Properties.TryGetValue("inGame", out var igProp))
                roomInGame = ((int)igProp) != 0;
            if (Runner.SessionInfo.Properties.TryGetValue("passwordHash", out var phProp) && phProp.IsString)
                expectedHash = (string)phProp;
            else if (Runner.SessionInfo.Properties.TryGetValue("password", out var pwProp) && pwProp.IsString)
                legacyPlainPassword = (string)pwProp;
        }

        // ตรวจสอบรหัสผ่านห้อง Private จริงก่อนอนุญาตให้เข้าเล่น (รองรับทั้ง v2 per-room salted hash, v1 fixed-salt และ plaintext เดิม)
        if (isPrivate && (!string.IsNullOrEmpty(expectedHash) || !string.IsNullOrEmpty(legacyPlainPassword)))
        {
            string activeSessionId = (Runner.SessionInfo.IsValid && !string.IsNullOrEmpty(Runner.SessionInfo.Name))
                ? Runner.SessionInfo.Name
                : sessionName;
            bool passwordOk = !string.IsNullOrEmpty(expectedHash)
                ? VerifyRoomPassword(password, expectedHash, isHashed: true, sessionId: activeSessionId)
                : VerifyRoomPassword(password, legacyPlainPassword, isHashed: false, sessionId: activeSessionId);
            if (!passwordOk)
            {
                await DestroyRunnerSafelyAsync(Runner);
                SetState(State.Failed, "Incorrect room password.");
                return false;
            }
        }

        int joinedMaxPlayers = Runner.SessionInfo.IsValid && Runner.SessionInfo.MaxPlayers > 0
            ? Runner.SessionInfo.MaxPlayers
            : DefaultMaxPlayers;
        RecordCurrentSessionForReconnect(sessionName, displayRoomName: roomDisplay, isPrivate: isPrivate, password: password ?? "", maxPlayers: joinedMaxPlayers);

        if (roomInGame)
        {
            int chosenSlot = CharacterProfileManager.EnsureActiveOrDefaultProfileSlot();
            CharacterProfileManager.SetPendingLobbyProfileSlot(chosenSlot);
            SetState(State.InGame, $"Rejoining active game in {Runner.SessionInfo.Name}");
            return true;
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

        string targetScene = ResolveNormalizedGameScene(gameSceneName);

        // Keep the room open so disconnected friends or late-joiners can rejoin from the Lobby.
        if (Runner != null && Runner.SessionInfo.IsValid)
        {
            Runner.SessionInfo.IsOpen = true;
            Runner.SessionInfo.IsVisible = true;
            var updatedProps = Runner.SessionInfo.Properties != null
                ? new Dictionary<string, SessionProperty>(Runner.SessionInfo.Properties)
                : new Dictionary<string, SessionProperty>();
            updatedProps["inGame"] = 1;
            Runner.SessionInfo.UpdateCustomProperties(updatedProps);
        }

        int chosenSlot = CharacterProfileManager.EnsureActiveOrDefaultProfileSlot();
        CharacterProfileManager.SetPendingLobbyProfileSlot(chosenSlot);
        LastGameSceneName = targetScene;

        GrimoireLoadingScreenUI.Show(
            GameLocalization.T("ENTERING THE REALM", "กำลังเข้าสู่โลกแห่งการผจญภัย"),
            GameLocalization.T("Summoning party & loading world resources...", "กำลังอัญเชิญปาร์ตี้และโหลดทรัพยากรแผนที่..."));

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
        try
        {
            var oldRunner = Runner;
            if (oldRunner != null)
            {
                oldRunner.RemoveCallbacks(this);
                Runner = null;
                await oldRunner.Shutdown();
                await DestroyRunnerSafelyAsync(oldRunner);
            }

            ResetLocalLobbyCache();
            SetState(State.Idle, "Left the room.");
        }
        catch (Exception ex)
        {
            Debug.LogError($"[LobbyNetwork] LeaveLobby error: {ex.Message}");
            ResetLocalLobbyCache();
            SetState(State.Failed, "Left room with connection error.");
        }
        finally
        {
            _isLeaving = false;
        }

        try
        {
            if (this != null)
                await ConnectToPhotonAsync();
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[LobbyNetwork] Post-leave reconnect failed: {ex.Message}");
        }
    }

    void ResetLocalLobbyCache()
    {
        LobbyPlayer.All.Clear();
        _cachedSessions.Clear();
        MasterClient = PlayerRef.None;
        _lastMaster = PlayerRef.None;
        FishingController.ResetRoomStateOnSceneLoad();
        AnglerNpcInteractable.ResetOutpostPlacementStatic();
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
            if (Runner != null && Runner.IsRunning)
            {
                try { await Runner.Shutdown(); } catch { }
            }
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

    private void RecordCurrentSessionForReconnect(string sessionName, string displayRoomName, bool isPrivate, string password, int maxPlayers = 0)
    {
        if (!string.IsNullOrEmpty(sessionName))
            LastSessionName = sessionName;
        if (!string.IsNullOrEmpty(displayRoomName))
            LastRoomDisplayName = displayRoomName;
        LastRoomIsPrivate = isPrivate;
        LastRoomPassword = password ?? "";
        if (maxPlayers >= MinRoomPlayers)
            LastRoomMaxPlayers = Mathf.Clamp(maxPlayers, MinRoomPlayers, MaxPlayers);
    }

    private static string ResolveNormalizedGameScene(string rawScene)
    {
        string targetScene = string.IsNullOrWhiteSpace(rawScene) ? "MMORPG_WorldMap" : rawScene.Trim();
        if (targetScene.Equals("Dev_Kulphat", StringComparison.OrdinalIgnoreCase) ||
            targetScene.Equals("Dev_Kulpat", StringComparison.OrdinalIgnoreCase) ||
            targetScene.Equals("TestScene", StringComparison.OrdinalIgnoreCase) ||
            targetScene.Equals("Map1", StringComparison.OrdinalIgnoreCase) ||
            targetScene.Equals("SimpleScene", StringComparison.OrdinalIgnoreCase))
        {
            targetScene = "MMORPG_WorldMap";
        }
        return targetScene;
    }

    /// <summary>
    /// เชื่อมต่ออินเทอร์เน็ตและห้องเล่นเกมใหม่อัตโนมัติหลังเน็ตหลุด โดยคืนค่าสถานะและข้อความแจ้งเตือนให้ UI ทราบ
    /// ป้องกันการแอบสร้างห้องเดี่ยวใหม่โดยพลการ (จะสร้างห้องใหม่ต่อเมื่อผู้ใช้เลือก allowCreateFallbackRoom = true เท่านั้น)
    /// </summary>
    public async Task<(bool ok, string statusMessage)> TryReconnectInGameAsync(string fallbackSceneName = "MMORPG_WorldMap", bool allowCreateFallbackRoom = false)
    {
        if (_isLeaving)
        {
            return (false, GameLocalization.T(
                "Connection cleanup in progress, please wait a moment...",
                "กำลังเคลียร์การเชื่อมต่อเดิม กรุณารอสักครู่แล้วกดใหม่"));
        }

        if (Application.internetReachability == NetworkReachability.NotReachable)
        {
            return (false, GameLocalization.T(
                "No internet connection detected yet. Please check your Wi-Fi / LAN and press Retry.",
                "ยังไม่พบสัญญาณอินเทอร์เน็ต กรุณาตรวจสอบเน็ตแล้วกด 'ลองเชื่อมต่อใหม่'"));
        }

        _isLeaving = true;
        try
        {
            var prevRunner = Runner;
            if (prevRunner != null)
                await DestroyRunnerSafelyAsync(prevRunner);
            ResetLocalLobbyCache();
            SetState(State.Idle, "Preparing reconnect...");
        }
        finally
        {
            _isLeaving = false;
        }

        bool photonOk = await ConnectToPhotonAsync();
        if (!photonOk || Runner == null)
        {
            return (false, GameLocalization.T(
                "Server is still unreachable. Check your internet and press Retry again.",
                "ยังไม่สามารถติดต่อเซิร์ฟเวอร์เกมได้ กรุณาตรวจสอบเน็ตแล้วกดลองใหม่อีกครั้ง"));
        }

        string targetScene = ResolveNormalizedGameScene(!string.IsNullOrEmpty(LastGameSceneName) ? LastGameSceneName : fallbackSceneName);
        int chosenSlot = CharacterProfileManager.EnsureActiveOrDefaultProfileSlot();
        CharacterProfileManager.SetPendingLobbyProfileSlot(chosenSlot);

        if (GameSystemMenuUI.Instance != null)
            GameSystemMenuUI.Instance.HideDisconnectModal();
        GrimoireLoadingScreenUI.Show(
            GameLocalization.T("RECONNECTING TO REALM", "กำลังเชื่อมต่อกลับเข้าสู่เกม"),
            GameLocalization.T("Restoring world & character progress...", "กำลังซิงก์ข้อมูลตัวละครและโหลดโลกเกม..."),
            autoHideOnSceneLoad: true,
            maxTimeoutSec: 20f);

        if (Runner == null) EnsureRunnerExists();

        INetworkSceneManager sceneMgr = Runner.GetComponent<INetworkSceneManager>();
        if (sceneMgr == null) sceneMgr = Runner.gameObject.AddComponent<NetworkSceneManagerDefault>();
        INetworkObjectProvider objProvider = Runner.GetComponent<INetworkObjectProvider>();
        if (objProvider == null) objProvider = Runner.gameObject.AddComponent<NetworkObjectProviderDefault>();

        StartGameResult result = default;
        bool joined = false;

        // 1) พยายามกลับเข้าห้องเดิมก่อน สูงสุด 2 รอบ (เผื่อกรณี Master Client เพิ่งสลับคนพอดี)
        if (!string.IsNullOrEmpty(LastSessionName))
        {
            for (int attempt = 0; attempt < 2 && !joined; attempt++)
            {
                if (attempt > 0)
                {
                    await Task.Delay(650);
                    if (Runner != null)
                        await DestroyRunnerSafelyAsync(Runner);
                    EnsureRunnerExists();
                    sceneMgr = Runner.GetComponent<INetworkSceneManager>() ?? Runner.gameObject.AddComponent<NetworkSceneManagerDefault>();
                    objProvider = Runner.GetComponent<INetworkObjectProvider>() ?? Runner.gameObject.AddComponent<NetworkObjectProviderDefault>();
                }
                SetState(State.Joining, attempt == 0 ? "Rejoining previous session..." : "Retrying friend's room...");
                result = await Runner.StartGame(new StartGameArgs
                {
                    GameMode = GameMode.Shared,
                    SessionName = LastSessionName,
                    EnableClientSessionCreation = false,
                    CustomPhotonAppSettings = BuildScopedPhotonAppSettings(),
                    SceneManager = sceneMgr,
                    ObjectProvider = objProvider,
                });
                joined = result.Ok;
            }
        }

        // 2) หากห้องเดิมปิดไปแล้ว จะไม่แอบสร้างห้องเดี่ยวอัตโนมัติ (ยกเว้นผู้เล่นกดเลือก Host New Room เองอย่างชัดเจน)
        if (!joined && allowCreateFallbackRoom)
        {
            if (Runner != null)
                await DestroyRunnerSafelyAsync(Runner);
            EnsureRunnerExists();
            sceneMgr = Runner.GetComponent<INetworkSceneManager>();
            if (sceneMgr == null) sceneMgr = Runner.gameObject.AddComponent<NetworkSceneManagerDefault>();
            objProvider = Runner.GetComponent<INetworkObjectProvider>();
            if (objProvider == null) objProvider = Runner.gameObject.AddComponent<NetworkObjectProviderDefault>();

            string hostName = GoogleAPI.instance != null && !string.IsNullOrEmpty(GoogleAPI.instance.username)
                ? GoogleAPI.instance.username
                : "Player";
            string roomName = !string.IsNullOrEmpty(LastRoomDisplayName) ? LastRoomDisplayName : $"{hostName}'s Room";
            string sessionId = $"Room_{Guid.NewGuid().ToString("N").Substring(0, 6)}";
            string reconnectPw = LastRoomIsPrivate && !string.IsNullOrEmpty(LastRoomPassword) ? LastRoomPassword.Trim() : "";
            string reconnectPwHash = string.IsNullOrEmpty(reconnectPw) ? "" : ComputePasswordHash(reconnectPw, sessionId);
            var sessionProps = new Dictionary<string, SessionProperty>
            {
                { "roomName", roomName },
                { "hostName", hostName },
                { "isPrivate", LastRoomIsPrivate ? 1 : 0 },
                { "passwordHash", reconnectPwHash },
                { "inGame", 1 }
            };

            result = await Runner.StartGame(new StartGameArgs
            {
                GameMode = GameMode.Shared,
                SessionName = sessionId,
                SessionProperties = sessionProps,
                PlayerCount = Mathf.Clamp(LastRoomMaxPlayers, MinRoomPlayers, MaxPlayers),
                IsVisible = true,
                IsOpen = true,
                EnableClientSessionCreation = true,
                CustomPhotonAppSettings = BuildScopedPhotonAppSettings(),
                SceneManager = sceneMgr,
                ObjectProvider = objProvider,
            });
            joined = result.Ok;
            if (joined) LastSessionName = sessionId;
        }

        if (!joined)
        {
            GrimoireLoadingScreenUI.Hide(0f);
            await DestroyRunnerSafelyAsync(Runner);
            SetState(State.Failed, $"Reconnect failed: {result.ShutdownReason}");
            string failMsg = string.IsNullOrEmpty(LastSessionName) || allowCreateFallbackRoom
                ? GameLocalization.Tf(
                    "Could not rejoin room ({0}). Press Retry or Return to Lobby.",
                    "ไม่สามารถกลับเข้าห้องได้ ({0}) กรุณากดลองใหม่หรือกลับหน้าล็อบบี้",
                    result.ShutdownReason)
                : GameLocalization.Tf(
                    "Could not rejoin your friends' room ({0} — room may have closed or filled). Press Retry, Host New Solo Room, or Return to Lobby.",
                    "ไม่สามารถกลับเข้าห้องเพื่อนได้ ({0} — ห้องเดิมอาจปิดหรือเต็มแล้ว) กด 'ลองเชื่อมต่อใหม่', 'เปิดห้องใหม่' หรือ 'กลับหน้าล็อบบี้'",
                    result.ShutdownReason);
            GameSystemMenuUI.EnsureExists().ShowDisconnectModal(failMsg);
            return (false, failMsg);
        }

        if (IsFirstPlayer)
        {
            SetState(State.Starting, "Loading realm...");
            _ = Runner.LoadScene(targetScene, LoadSceneMode.Single);
        }
        else
        {
            SetState(State.InGame, "Reconnected.");
        }

        return (true, GameLocalization.T("Reconnected!", "เชื่อมต่อสำเร็จ!"));
    }

    public void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason)
    {
        GrimoireLoadingScreenUI.Hide(0f);
        bool wasInGame = CurrentState == State.InGame || IsInGameplayScene();
        SetState(State.Failed, $"Disconnected: {reason}");
        if (!_isLeaving && wasInGame)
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
    public void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken)
    {
        Debug.Log($"[LobbyNetwork] Host migration event received (Shared Mode master handoff active).");
    }
    public void OnSceneLoadDone(NetworkRunner runner)
    {
        if (CurrentState == State.Starting || IsInGameplayScene())
            SetState(State.InGame, "In game.");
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

    private const string RoomPwSaltPrefix = "TMRKKxOG_RoomPw:";
    private const string RoomPwHashV2Prefix = "v2:";

    public static string ComputePasswordHash(string rawPassword)
    {
        return ComputePasswordHash(rawPassword, sessionId: null);
    }

    /// <summary>
    /// แฮชรหัสผ่านห้อง Private ด้วย SHA-256: หากระบุ sessionId จะผูกเข้ากับ Salt เฉพาะห้อง (รูปแบบ "v2:&lt;base64&gt;")
    /// เพื่อไม่ให้สองห้องที่ตั้งรหัสเดียวกันมีค่าแฮชซ้ำกัน; หากไม่ระบุ sessionId จะคืนรูปแบบ v1 เดิมเพื่อรองรับห้องเก่า
    /// </summary>
    public static string ComputePasswordHash(string rawPassword, string sessionId)
    {
        string cleanPw = (rawPassword ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(cleanPw)) return string.Empty;
        string cleanSession = (sessionId ?? string.Empty).Trim();
        using var sha = System.Security.Cryptography.SHA256.Create();
        if (!string.IsNullOrEmpty(cleanSession))
        {
            byte[] bytes = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes($"{RoomPwSaltPrefix}{cleanSession}:{cleanPw}"));
            return RoomPwHashV2Prefix + Convert.ToBase64String(bytes);
        }
        byte[] legacyBytes = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(RoomPwSaltPrefix + cleanPw));
        return Convert.ToBase64String(legacyBytes);
    }

    public static bool VerifyRoomPassword(string rawPassword, string expectedSecret, bool isHashed, string sessionId = null)
    {
        if (string.IsNullOrEmpty(expectedSecret)) return true;
        string clean = (rawPassword ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(clean)) return false;

        string actual;
        if (!isHashed)
        {
            actual = clean;
        }
        else if (expectedSecret.StartsWith(RoomPwHashV2Prefix, StringComparison.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(sessionId)) return false;
            actual = ComputePasswordHash(clean, sessionId);
        }
        else
        {
            // Backwards-compatible verification for v1 fixed-salt rooms hosted by older client builds
            actual = ComputePasswordHash(clean, sessionId: null);
        }

        return FixedTimeEquals(actual, expectedSecret);
    }

    private static bool FixedTimeEquals(string a, string b)
    {
        if (a == null || b == null || a.Length != b.Length) return false;
        int diff = 0;
        for (int i = 0; i < a.Length; i++)
            diff |= a[i] ^ b[i];
        return diff == 0;
    }
}