using System;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Firebase.Auth;

public class GUIControl : MonoBehaviour
{
    public static GUIControl Instance { get; private set; }

    GoogleAPI api;
    public string googleDesktopClientId = "502120269814-4isn5ldqrnpsn9rl9e2lkr3jkryf10c" + ".apps.googleusercontent.com";
    public string googleDesktopClientSecret = "GOCSPX-" + "LKny796MI5o0F2RLoz_4gHHJ1fQk";

    [Header("Login UI Panels")]
    public GameObject loginPanel;
    public GameObject loginBG;
    public GameObject signInWindow;
    public GameObject registerWindow;

    [Header("Sign In Inputs & Buttons")]
    public TMP_InputField loginEmailInput;
    public TMP_InputField loginPassInput;
    public Button emailLoginButton;
    public Button signInbutton;
    public Button guestLoginButton;
    public Button goToRegisterButton;

    [Header("Register Inputs & Buttons")]
    public TMP_InputField regAccountInput;
    public TMP_InputField regEmailInput;
    public TMP_InputField regPassInput;
    public Button registerOkButton;
    public Button registerCancelButton;

    [Header("Status & Menu Panels")]
    public TMP_Text debug;
    public GameObject menuPanel;          // หน้ากด Start Game
    public Button startGameButton;        // ปุ่ม Start Game บนหน้า MenuPanel (เปิด CreateRoomPanel ของเพื่อน)
    public Button quickJoinButton;        // ปุ่ม Quick Join เดิม (ถ้ามี)
    public GameObject createRoomPanel;    // หน้า List ห้อง + ปุ่ม Create ของเพื่อน
    public GameObject lobbyPanel;         // หน้า Lobby รอผู้เล่น 4 คน
    public LobbyNetwork lobbyNetwork;
    public GameObject mainMenu3DScene;    // ฉาก 3D หน้าเมนูหลักของคุณ
    public GameObject lobbyStage3D;       // ฉาก 3D หน้าล็อบบี้ (ตัวละคร 4 ช่อง)

    [Header("Sub Panels (Options & Credit)")]
    public GameObject optionsPanel;
    public GameObject creditPanel;

    [Header("Audio (BGM & Button SFX)")]
    public AudioSource bgmSource;
    public AudioClip menuBgmClip;
    public AudioSource sfxSource;
    public AudioClip buttonClickClip;
    [Range(0f, 1f)]
    public float clickVolume = 1f;
    public AudioClip buttonHoverClip;
    [Range(0f, 1f)]
    public float hoverVolume = 0.2f;

    private FirebaseAuth _auth;
    private CancellationTokenSource _oauthCts;
    private bool _busy;
    private bool _pass;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        if (lobbyNetwork == null)
            lobbyNetwork = LobbyNetwork.Instance != null ? LobbyNetwork.Instance : FindAnyObjectByType<LobbyNetwork>();

        if (startGameButton != null)
        {
            startGameButton.interactable = false;
            startGameButton.onClick.RemoveAllListeners();
            startGameButton.onClick.AddListener(OnClickStartGame);
        }

        if (quickJoinButton != null)
        {
            quickJoinButton.interactable = false;
            quickJoinButton.onClick.RemoveAllListeners();
            quickJoinButton.onClick.AddListener(OnClickQuickJoin);
        }

        if (emailLoginButton != null)
        {
            emailLoginButton.onClick.RemoveAllListeners();
            emailLoginButton.onClick.AddListener(OnClickEmailLogin);
        }

        if (signInbutton != null)
        {
            signInbutton.onClick.RemoveAllListeners();
            signInbutton.onClick.AddListener(OnClickGoogleSignIn);
        }

        if (guestLoginButton != null)
        {
            guestLoginButton.onClick.RemoveAllListeners();
            guestLoginButton.onClick.AddListener(OnClickGuestLogin);
        }

        if (goToRegisterButton != null)
        {
            goToRegisterButton.onClick.RemoveAllListeners();
            goToRegisterButton.onClick.AddListener(OpenRegisterWindow);
        }

        if (registerOkButton != null)
        {
            registerOkButton.onClick.RemoveAllListeners();
            registerOkButton.onClick.AddListener(OnClickRegisterOK);
        }

        if (registerCancelButton != null)
        {
            registerCancelButton.onClick.RemoveAllListeners();
            registerCancelButton.onClick.AddListener(OpenSignInWindow);
        }

        SetupAudioAndButtonSounds();
    }

    async void Start()
    {
        api = GoogleAPI.instance;

        if (lobbyNetwork == null) lobbyNetwork = LobbyNetwork.Instance;
        if (lobbyNetwork != null) lobbyNetwork.OnStateChanged += OnNetworkStateChanged;

        ShowLoginScreen();

        SetStatus("Initializing Firebase...");
        try
        {
            await FirebaseGoogleSignIn.InitializeIfNeeded();
            _auth = FirebaseAuth.DefaultInstance;
            if (_auth != null && _auth.CurrentUser != null)
            {
                _auth.SignOut();
            }
            SetStatus("Ready to sign in.");
        }
        catch (Exception e)
        {
            SetStatus("Firebase Error: " + e.Message);
        }
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (startGameButton) startGameButton.onClick.RemoveListener(OnClickStartGame);
        if (quickJoinButton) quickJoinButton.onClick.RemoveListener(OnClickQuickJoin);
        if (lobbyNetwork != null) lobbyNetwork.OnStateChanged -= OnNetworkStateChanged;

        _oauthCts?.Cancel();
        _oauthCts?.Dispose();
    }

    // --- ระบบเสียง BGM และ SFX ปุ่ม ---
    private void SetupAudioAndButtonSounds()
    {
        if (bgmSource != null && menuBgmClip != null)
        {
            bgmSource.clip = menuBgmClip;
            bgmSource.loop = true;
            if (!bgmSource.isPlaying) bgmSource.Play();
        }

        Button[] allButtons = GetComponentsInChildren<Button>(true);
        foreach (Button btn in allButtons)
        {
            btn.onClick.AddListener(PlayButtonClickSound);

            EventTrigger trigger = btn.gameObject.GetComponent<EventTrigger>();
            if (trigger == null)
            {
                trigger = btn.gameObject.AddComponent<EventTrigger>();
            }

            EventTrigger.Entry hoverEntry = new EventTrigger.Entry
            {
                eventID = EventTriggerType.PointerEnter
            };
            hoverEntry.callback.AddListener((data) =>
            {
                if (btn.interactable)
                {
                    PlayButtonHoverSound();
                }
            });
            trigger.triggers.Add(hoverEntry);
        }
    }

    public void PlayButtonClickSound()
    {
        if (sfxSource != null && buttonClickClip != null)
            sfxSource.PlayOneShot(buttonClickClip, clickVolume);
    }

    public void PlayButtonHoverSound()
    {
        if (sfxSource != null && buttonHoverClip != null)
            sfxSource.PlayOneShot(buttonHoverClip, hoverVolume);
    }

    public void SwitchBgmByScrollbar(float value)
    {
        if (bgmSource != null) bgmSource.mute = (value < 0.5f);
    }

    public void SwitchSfxByScrollbar(float value)
    {
        if (sfxSource != null) sfxSource.mute = (value < 0.5f);
    }

    public void ToggleBgm(bool isOn)
    {
        if (bgmSource != null) bgmSource.mute = !isOn;
    }

    public void ToggleSfx(bool isOn)
    {
        if (sfxSource != null) sfxSource.mute = !isOn;
    }

    public void SetBgmVolume(float volume)
    {
        if (bgmSource != null) bgmSource.volume = volume;
    }

    public void SetSfxVolume(float volume)
    {
        if (sfxSource != null) sfxSource.volume = volume;
    }

    public void SetMasterVolume(float volume)
    {
        AudioListener.volume = volume;
    }

    // --- ระบบสลับหน้าจอ ---
    public void ShowLoginScreen()
    {
        if (loginBG) loginBG.SetActive(true);
        if (loginPanel) loginPanel.SetActive(true);
        if (signInWindow) signInWindow.SetActive(true);
        if (registerWindow) registerWindow.SetActive(false);
        if (menuPanel) menuPanel.SetActive(false);
        if (createRoomPanel) createRoomPanel.SetActive(false);
        if (lobbyPanel) lobbyPanel.SetActive(false);
        if (optionsPanel) optionsPanel.SetActive(false);
        if (creditPanel) creditPanel.SetActive(false);
        if (mainMenu3DScene) mainMenu3DScene.SetActive(false);
        if (lobbyStage3D) lobbyStage3D.SetActive(false);
    }

    public void OpenRegisterWindow()
    {
        if (signInWindow) signInWindow.SetActive(false);
        if (registerWindow) registerWindow.SetActive(true);
        SetStatus("");
    }

    public void OpenSignInWindow()
    {
        if (registerWindow) registerWindow.SetActive(false);
        if (signInWindow) signInWindow.SetActive(true);
        SetStatus("");
    }

    public async void ShowMenuAfterLogin()
    {
        if (loginBG) loginBG.SetActive(false);
        if (loginPanel) loginPanel.SetActive(false);
        if (registerWindow) registerWindow.SetActive(false);
        if (createRoomPanel) createRoomPanel.SetActive(false);
        if (lobbyPanel) lobbyPanel.SetActive(false);
        if (lobbyStage3D) lobbyStage3D.SetActive(false);
        if (optionsPanel) optionsPanel.SetActive(false);
        if (creditPanel) creditPanel.SetActive(false);

        if (menuPanel) menuPanel.SetActive(true);
        if (mainMenu3DScene) mainMenu3DScene.SetActive(true);

        if (startGameButton) startGameButton.interactable = false;
        if (quickJoinButton) quickJoinButton.interactable = false;

        if (lobbyNetwork == null) lobbyNetwork = LobbyNetwork.Instance;
        if (lobbyNetwork == null)
        {
            SetStatus("LobbyNetwork is missing in the scene.");
            return;
        }

        SetStatus("Connecting to Photon...");
        bool ok = await lobbyNetwork.ConnectToPhotonAsync();
        if (startGameButton) startGameButton.interactable = ok;
        if (quickJoinButton) quickJoinButton.interactable = ok;
        if (ok) SetStatus("Ready!");
    }

    public void OpenOptionsPanel()
    {
        if (menuPanel) menuPanel.SetActive(false);
        if (mainMenu3DScene) mainMenu3DScene.SetActive(false);
        if (creditPanel) creditPanel.SetActive(false);
        if (optionsPanel) optionsPanel.SetActive(true);
    }

    public void OpenCreditPanel()
    {
        if (menuPanel) menuPanel.SetActive(false);
        if (mainMenu3DScene) mainMenu3DScene.SetActive(false);
        if (optionsPanel) optionsPanel.SetActive(false);
        if (creditPanel) creditPanel.SetActive(true);
    }

    public void CloseSubPanels()
    {
        if (optionsPanel) optionsPanel.SetActive(false);
        if (creditPanel) creditPanel.SetActive(false);
        if (menuPanel) menuPanel.SetActive(true);
        if (mainMenu3DScene) mainMenu3DScene.SetActive(true);
    }

    public void OpenLobbyPanel()
    {
        if (menuPanel) menuPanel.SetActive(false);
        if (mainMenu3DScene) mainMenu3DScene.SetActive(false);
        if (createRoomPanel) createRoomPanel.SetActive(false);
        if (lobbyPanel) lobbyPanel.SetActive(true);
        if (lobbyStage3D) lobbyStage3D.SetActive(true);
    }

    public void BackToMenuPanel()
    {
        if (createRoomPanel) createRoomPanel.SetActive(false);
        if (lobbyPanel) lobbyPanel.SetActive(false);
        if (lobbyStage3D) lobbyStage3D.SetActive(false);
        if (menuPanel) menuPanel.SetActive(true);
        if (mainMenu3DScene) mainMenu3DScene.SetActive(true);
    }

    // --- ระบบ Sign-In ทุกรูปแบบ (ผูกเข้า GoogleAPI ของเพื่อนครบ) ---
    public void OnClickSignIn() => OnClickGoogleSignIn();

    public async void OnClickGoogleSignIn()
    {
        if (_busy) return;
        if (string.IsNullOrEmpty(googleDesktopClientId) || string.IsNullOrEmpty(googleDesktopClientSecret))
        {
            SetStatus("Missing Google Client ID or Secret.");
            return;
        }

        _busy = true;
        _pass = false;
        if (api != null) api.stage = 0;
        if (signInbutton != null) signInbutton.interactable = false;
        SetStatus("Opening browser for Google Sign-In...");

        try
        {
            _oauthCts?.Cancel();
            _oauthCts?.Dispose();
            _oauthCts = new CancellationTokenSource();

            var oauth = new GoogleOAuthLoopback(
                googleDesktopClientId,
                googleDesktopClientSecret,
                "openid", "email", "profile"
            );
            GoogleTokenResponse tokens = await oauth.SignInAsync(_oauthCts.Token);

            SetStatus("Exchanging token with Firebase...");
            FirebaseUser user = await FirebaseGoogleSignIn.SignInWithIdTokenAsync(tokens.id_token);

            Debug.Log($"Firebase UID: {user.UserId}");
            string fallbackName = string.IsNullOrEmpty(user.DisplayName) ? user.Email : user.DisplayName;
            await FinalizeProfileAndEnterMenu(user.UserId, fallbackName);
            _pass = true;
        }
        catch (Exception ex)
        {
            Debug.LogError("Google sign-in failed: " + ex);
            SetStatus("Sign-in failed: " + ex.Message);
            if (api != null) api.stage = 1;
            _pass = false;
        }
        finally
        {
            if (signInbutton != null)
            {
                if (_pass && loginPanel == null) signInbutton.gameObject.SetActive(false);
                else signInbutton.interactable = true;
            }
            _busy = false;
        }
    }

    public async void OnClickEmailLogin()
    {
        if (_busy) return;
        string email = loginEmailInput ? loginEmailInput.text.Trim() : "";
        string password = loginPassInput ? loginPassInput.text : "";

        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
        {
            SetStatus("Please enter email and password.");
            return;
        }

        _busy = true;
        if (emailLoginButton != null) emailLoginButton.interactable = false;
        SetStatus("Signing in...");

        try
        {
            await FirebaseGoogleSignIn.InitializeIfNeeded();
            _auth = FirebaseAuth.DefaultInstance;

            var result = await _auth.SignInWithEmailAndPasswordAsync(email, password);
            string fallbackName = string.IsNullOrEmpty(result.User.DisplayName) ? email.Split('@')[0] : result.User.DisplayName;
            await FinalizeProfileAndEnterMenu(result.User.UserId, fallbackName);
        }
        catch (Exception e)
        {
            SetStatus("Sign in failed: " + e.Message);
        }
        finally
        {
            if (emailLoginButton != null) emailLoginButton.interactable = true;
            _busy = false;
        }
    }

    public async void OnClickRegisterOK()
    {
        if (_busy) return;
        string username = regAccountInput ? regAccountInput.text.Trim() : "";
        string email = regEmailInput ? regEmailInput.text.Trim() : "";
        string password = regPassInput ? regPassInput.text : "";

        if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
        {
            SetStatus("Please fill in all fields.");
            return;
        }

        _busy = true;
        if (registerOkButton != null) registerOkButton.interactable = false;
        SetStatus("Registering...");

        try
        {
            await FirebaseGoogleSignIn.InitializeIfNeeded();
            _auth = FirebaseAuth.DefaultInstance;

            var result = await _auth.CreateUserWithEmailAndPasswordAsync(email, password);
            UserProfile profile = new UserProfile { DisplayName = username };
            await result.User.UpdateUserProfileAsync(profile);

            await FinalizeProfileAndEnterMenu(result.User.UserId, username);
        }
        catch (Exception e)
        {
            SetStatus("Registration failed: " + e.Message);
        }
        finally
        {
            if (registerOkButton != null) registerOkButton.interactable = true;
            _busy = false;
        }
    }

    public async void OnClickGuestLogin()
    {
        if (_busy) return;
        _busy = true;
        if (guestLoginButton != null) guestLoginButton.interactable = false;
        SetStatus("Signing in as Guest...");

        try
        {
            await FirebaseGoogleSignIn.InitializeIfNeeded();
            _auth = FirebaseAuth.DefaultInstance;

            if (_auth.CurrentUser != null)
            {
                _auth.SignOut();
            }

            var result = await _auth.SignInAnonymouslyAsync();
            string guestName = "Guest_" + result.User.UserId.Substring(0, 4);
            await FinalizeProfileAndEnterMenu(result.User.UserId, guestName);
        }
        catch (Exception e)
        {
            SetStatus("Guest sign in failed: " + e.Message);
        }
        finally
        {
            if (guestLoginButton != null) guestLoginButton.interactable = true;
            _busy = false;
        }
    }

    async Task FinalizeProfileAndEnterMenu(string uid, string fallbackName)
    {
        if (api == null) api = GoogleAPI.instance;

        if (api != null)
        {
            api.uuid = uid;
            SetStatus("Loading profile...");
            await api.LoadProfileAsync(fallbackName);
            api.stage = 10;
            SetStatus($"Welcome, {api.username}!");
        }
        else
        {
            SetStatus($"Welcome, {fallbackName}!");
        }

        ShowMenuAfterLogin();
    }

    // --- ปุ่มเข้าเล่นและจัดการห้อง ---
    public async void OnClickStartGame()
    {
        if (lobbyNetwork == null) return;

        if (lobbyNetwork.CurrentState == LobbyNetwork.State.Idle ||
            lobbyNetwork.CurrentState == LobbyNetwork.State.Failed)
        {
            if (startGameButton) startGameButton.interactable = false;
            bool ok = await lobbyNetwork.ConnectToPhotonAsync();
            if (startGameButton) startGameButton.interactable = true;
            if (!ok) return;
        }

        if (menuPanel) menuPanel.SetActive(false);
        if (mainMenu3DScene) mainMenu3DScene.SetActive(false);
        if (lobbyPanel) lobbyPanel.SetActive(false);
        if (lobbyStage3D) lobbyStage3D.SetActive(false);
        if (createRoomPanel) createRoomPanel.SetActive(true);
    }

    public async void OnClickQuickJoin()
    {
        if (quickJoinButton != null) quickJoinButton.interactable = false;
        SetStatus("Joining Lobby...");

        if (menuPanel) menuPanel.SetActive(false);
        if (mainMenu3DScene) mainMenu3DScene.SetActive(false);
        if (lobbyPanel) lobbyPanel.SetActive(true);
        if (lobbyStage3D) lobbyStage3D.SetActive(true);

        if (lobbyNetwork != null)
        {
            await lobbyNetwork.QuickJoinAsync();
        }
    }

    public void OnClickLeaveLobby()
    {
        if (lobbyNetwork != null)
        {
            lobbyNetwork.LeaveLobby();
        }

        if (lobbyPanel) lobbyPanel.SetActive(false);
        if (lobbyStage3D) lobbyStage3D.SetActive(false);
        if (createRoomPanel != null)
        {
            createRoomPanel.SetActive(true);
        }
        else
        {
            if (menuPanel) menuPanel.SetActive(true);
            if (mainMenu3DScene) mainMenu3DScene.SetActive(true);
        }

        if (quickJoinButton != null) quickJoinButton.interactable = true;
        SetStatus("Left Lobby.");
    }

    void OnNetworkStateChanged(LobbyNetwork.State state, string message)
    {
        SetStatus(message);

        if (state == LobbyNetwork.State.InLobby)
        {
            OpenLobbyPanel();
        }
        else if (state == LobbyNetwork.State.Idle)
        {
            if (lobbyPanel && lobbyPanel.activeSelf)
            {
                lobbyPanel.SetActive(false);
                if (lobbyStage3D) lobbyStage3D.SetActive(false);
                if (createRoomPanel)
                {
                    createRoomPanel.SetActive(true);
                }
                else
                {
                    if (menuPanel) menuPanel.SetActive(true);
                    if (mainMenu3DScene) mainMenu3DScene.SetActive(true);
                }
            }
        }
    }

    private void SetStatus(string msg)
    {
        if (debug != null) debug.text = msg;
        Debug.Log(msg);
    }

    public void QuitApplicatio()
    {
        Application.Quit();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }
}