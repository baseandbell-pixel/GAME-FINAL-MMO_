using System;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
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
    public GameObject menuPanel;          // เธซเธเนเธฒเธเธ” Start Game
    public Button startGameButton;        // เธเธธเนเธก Start Game เธเธเธซเธเนเธฒ MenuPanel (เน€เธเธดเธ” CreateRoomPanel)
    public Button quickJoinButton;        // เธเธธเนเธก Quick Join เน€เธ”เธดเธก (เธ–เนเธฒเธกเธต)
    public GameObject createRoomPanel;    // เธซเธเนเธฒ List เธซเนเธญเธ + เธเธธเนเธก Create
    public GameObject lobbyPanel;         // เธซเธเนเธฒ Lobby เธฃเธญเธเธนเนเน€เธฅเนเธ 4 เธเธ
    public LobbyNetwork lobbyNetwork;
    public GameObject mainMenu3DScene;    // เธเธฒเธ 3D เธซเธเนเธฒเน€เธกเธเธนเธซเธฅเธฑเธ
    public GameObject lobbyStage3D;       // เธเธฒเธ 3D เธซเธเนเธฒเธฅเนเธญเธเธเธตเน (เธ•เธฑเธงเธฅเธฐเธเธฃ 4 เธเนเธญเธ)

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
    private LobbyOptionsPanelUI _lobbyOptionsPanel;
    private LobbyGrimoireStyler _grimoireStyler;
    private bool _returnToLobbyAfterOptions;
    private bool _busy;
    private bool _pass;

    /// <summary>
    /// Lightweight hover SFX hook that only implements IPointerEnterHandler so it never blocks ScrollRect scrolling.
    /// </summary>
    private sealed class ButtonHoverSoundHook : MonoBehaviour, IPointerEnterHandler
    {
        public GUIControl owner;
        public Button button;

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (owner != null && button != null && button.interactable)
            {
                owner.PlayButtonHoverSound();
            }
        }
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        if (lobbyNetwork == null || !lobbyNetwork.gameObject.activeInHierarchy || !lobbyNetwork.enabled)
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

        // เธเธฑเธ”เธเธทเนเธเธซเธฅเธฑเธเธซเธเนเธฒ Login เนเธซเนเน€เธ•เนเธกเธเธญเธ—เธธเธเธญเธฑเธ•เธฃเธฒเธชเนเธงเธ (เนเธกเนเน€เธซเธฅเธทเธญเธเธญเธเธ”เธณ)
        if (loginBG != null)
        {
            var bgRt = loginBG.GetComponent<RectTransform>();
            if (bgRt != null)
            {
                bgRt.anchorMin = Vector2.zero;
                bgRt.anchorMax = Vector2.one;
                bgRt.pivot = new Vector2(0.5f, 0.5f);
                bgRt.anchoredPosition = Vector2.zero;
                bgRt.sizeDelta = Vector2.zero;
            }
        }

        // เธญเธฑเธเน€เธเธฃเธ”เธซเธเนเธฒ Settings เนเธซเนเนเธเนเธเธฒเธเนเธ”เนเน€เธซเธกเธทเธญเธเธฃเธฐเธเธเธ•เธฑเนเธเธเนเธฒเนเธเน€เธเธก (เธ เธฒเธฉเธฒ / เน€เธชเธตเธขเธ 4 เนเธเธเน€เธเธฅ / เธเธฃเธฒเธเธดเธ / เธเธฅเนเธญเธ & HUD)
        if (optionsPanel != null)
        {
            _lobbyOptionsPanel = optionsPanel.GetComponent<LobbyOptionsPanelUI>();
            if (_lobbyOptionsPanel == null)
                _lobbyOptionsPanel = optionsPanel.AddComponent<LobbyOptionsPanelUI>();
            _lobbyOptionsPanel.Initialize(CloseSubPanels);
        }

        // เธเธธเธกเธเธตเธก Dark Fantasy Obsidian & Antique Gold เธฃเธงเธกเธจเธนเธเธขเนเนเธซเนเธเธฃเธเธ—เธฑเนเธ 6 เธซเธเนเธฒเธเธญเธเน€เธเธกเนเธเธเธฒเธ Lobby
        _grimoireStyler = GetComponent<LobbyGrimoireStyler>();
        if (_grimoireStyler == null)
            _grimoireStyler = gameObject.AddComponent<LobbyGrimoireStyler>();
        _grimoireStyler.Initialize(this);

        GameAudioManager.EnsureExists();
        GameAudioManager.VolumeChanged -= SyncLobbyAudioFromSettings;
        GameAudioManager.VolumeChanged += SyncLobbyAudioFromSettings;

        OptimizeLobby3DStages();
        SetupAudioAndButtonSounds();
        SyncLobbyAudioFromSettings();
    }

    /// <summary>
    /// เนเธเนเธญเธฒเธเธฒเธฃเนเธซเธฅเธเนเธเธเธฒเธ Lobby:
    /// - เธเธดเธ” LobbyStage_3D เธ•เธฑเธงเธเนเธณเธ—เธตเนเธเนเธฒเธเธญเธขเธนเนเนเธ Prefab (เธเธถเนเธเน€เธเธขเนเธซเธฅเธ”เนเธกเธ FinalTestv1 เธเนเธญเธ 3 เธฃเธญเธเนเธฅเธฐเน€เธเธดเธ”เธเธฅเนเธญเธเธเนเธญเธเธ•เธฅเธญเธ”เน€เธงเธฅเธฒ)
    /// - เธฅเธ” FarClip เธเธฅเนเธญเธเธเธฒเธ 3D เน€เธซเธฅเธทเธญ 160m, เธเธดเธ”เน€เธเธฒเธซเธเนเธฒ/เธ•เนเธเนเธกเน/เธเธฃเนเธญเธเนเธเธฅ, เน€เธเธดเธ” GPU Instancing
    /// - เธเนเธญเธเน€เธกเธเธเธญเธ FinalTestv1 เธ—เธตเนเธญเธขเธนเนเนเธเธฅเน€เธเธดเธ 135m เธซเธฃเธทเธญเธญเธขเธนเนเธ”เนเธฒเธเธซเธฅเธฑเธเธเธฅเนเธญเธ (เธ•เธฑเธ” Draw Call เนเธ”เน ~80-90% เนเธ”เธขเธ เธฒเธเธเธเธเธญเน€เธซเธกเธทเธญเธเน€เธ”เธดเธก)
    /// </summary>
    private void OptimizeLobby3DStages()
    {
        // เธเธดเธ” LobbyStage_3D เธ•เธฑเธงเธเนเธณเธ—เธตเนเนเธกเนเนเธ”เนเนเธเนเธเธฒเธ (เธ–เนเธฒเธกเธต)
        if (transform.parent != null)
        {
            for (int i = 0; i < transform.parent.childCount; i++)
            {
                Transform sibling = transform.parent.GetChild(i);
                if (sibling == null) continue;
                if (sibling.name.Equals("LobbyStage_3D", StringComparison.OrdinalIgnoreCase) &&
                    (lobbyStage3D == null || sibling.gameObject != lobbyStage3D))
                {
                    sibling.gameObject.SetActive(false);
                }
            }
        }

        OptimizeSingle3DStage(mainMenu3DScene);
        OptimizeSingle3DStage(lobbyStage3D);
    }

    private static void OptimizeSingle3DStage(GameObject stageRoot)
    {
        if (stageRoot == null) return;

        Camera stageCam = stageRoot.GetComponentInChildren<Camera>(true);
        if (stageCam != null)
        {
            stageCam.farClipPlane = Mathf.Min(stageCam.farClipPlane, 160f);
            stageCam.allowMSAA = false;
            stageCam.allowHDR = false;

            // เธเธดเธ” AudioListener เธเนเธณเธเธเธเธฅเนเธญเธเธฃเธญเธ (เนเธเน AudioListener เธเธญเธ Main Camera เธซเธฅเธฑเธเธ•เธฑเธงเน€เธ”เธตเธขเธงเธเธญ)
            var listener = stageCam.GetComponent<AudioListener>();
            if (listener != null) listener.enabled = false;
        }

        // เธเนเธเธซเธฒเนเธกเน€เธ”เธฅเนเธกเธ FinalTestv1 เธ—เธตเนเนเธเนเน€เธเนเธเธเธฒเธเธซเธฅเธฑเธเนเธฅเนเธงเธ•เธฑเธ”เธชเนเธงเธเธ—เธตเนเธกเธญเธเนเธกเนเน€เธซเนเธ + เธเธดเธ”เน€เธเธฒเธเธฃเนเธญเธเน€เธฅเนเธเน
        Transform mapRoot = null;
        var allTransforms = stageRoot.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < allTransforms.Length; i++)
        {
            if (allTransforms[i].name.IndexOf("FinalTestv1", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                mapRoot = allTransforms[i];
                break;
            }
        }

        if (mapRoot == null) return;

        bool hasCam = stageCam != null;
        Vector3 camPos = hasCam ? stageCam.transform.position : Vector3.zero;
        Vector3 camFwd = hasCam ? stageCam.transform.forward : Vector3.forward;

        var renderers = mapRoot.GetComponentsInChildren<MeshRenderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            var mr = renderers[i];
            if (mr == null) continue;

            // เน€เธเธดเธ” GPU Instancing เนเธซเนเธ—เธธเธเธงเธฑเธชเธ”เธธ
            var mats = mr.sharedMaterials;
            for (int m = 0; m < mats.Length; m++)
            {
                if (mats[m] != null && !mats[m].enableInstancing)
                    mats[m].enableInstancing = true;
            }

            string n = mr.gameObject.name;
            if (n.IndexOf("Grass", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Bush", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Tree", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Crates", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Barrel", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Fence", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Rock", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                mr.shadowCastingMode = ShadowCastingMode.Off;
            }

            if (hasCam)
            {
                var mf = mr.GetComponent<MeshFilter>();
                Vector3 center;
                float radius;
                if (mf != null && mf.sharedMesh != null)
                {
                    Bounds lb = mf.sharedMesh.bounds;
                    center = mr.transform.TransformPoint(lb.center);
                    Vector3 s = mr.transform.lossyScale;
                    float maxScale = Mathf.Max(Mathf.Abs(s.x), Mathf.Max(Mathf.Abs(s.y), Mathf.Abs(s.z)));
                    radius = lb.extents.magnitude * maxScale;
                }
                else
                {
                    center = mr.transform.position;
                    radius = 12f;
                }

                Vector3 toCenter = center - camPos;
                float distToEdge = toCenter.magnitude - radius;

                // เธเนเธญเธเธงเธฑเธ•เธ–เธธเธ—เธตเนเธญเธขเธนเนเนเธเธฅเน€เธเธดเธ 135m เธซเธฃเธทเธญเธญเธขเธนเนเธ”เนเธฒเธเธซเธฅเธฑเธเธเธฅเนเธญเธเนเธ”เธขเธชเธดเนเธเน€เธเธดเธ
                float forwardProj = Vector3.Dot(toCenter, camFwd);
                if (distToEdge > 135f)
                {
                    mr.enabled = false;
                }
                else if (forwardProj + radius < -10f)
                {
                    mr.enabled = false;
                }
            }
        }
    }

    async void Start()
    {
        // เธเธฅเธ”เธฅเนเธญเธเน€เธกเธฒเธชเนเนเธฅเธฐเธฃเธตเน€เธเนเธ•เธเธงเธฒเธกเน€เธฃเนเธงเน€เธเธกเน€เธชเธกเธญ (เธเธฑเธเน€เธกเธฒเธชเนเธเนเธฒเธเน€เธกเธทเนเธญเธเธฅเธฑเธเธกเธฒเธเธฒเธเธเธฒเธเน€เธฅเนเธเน€เธเธก)
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        Time.timeScale = 1f;

        api = GoogleAPI.instance;

        if (lobbyNetwork == null || !lobbyNetwork.gameObject.activeInHierarchy || !lobbyNetwork.enabled)
            lobbyNetwork = LobbyNetwork.Instance != null ? LobbyNetwork.Instance : FindAnyObjectByType<LobbyNetwork>();

        if (lobbyNetwork != null)
        {
            lobbyNetwork.OnStateChanged -= OnNetworkStateChanged;
            lobbyNetwork.OnStateChanged += OnNetworkStateChanged;
        }

        // เธซเธฒเธเธเธฅเธฑเธเธกเธฒเธเธฒเธเธเธฒเธเน€เธเธกเนเธฅเธฐเธกเธตเธเนเธญเธกเธนเธฅเธฅเนเธญเธเธญเธดเธเธเนเธฒเธเธญเธขเธนเนเนเธฅเนเธง เนเธซเนเน€เธเนเธฒเน€เธกเธเธนเธซเธฅเธฑเธเธ—เธฑเธเธ—เธตเนเธ”เธขเนเธกเนเธ•เนเธญเธเธฅเนเธญเธเธญเธดเธเธเนเธณ
        if (api != null && !string.IsNullOrEmpty(api.uuid) && api.stage >= 10)
        {
            SetStatus($"Welcome back, {api.username}!");
            ShowMenuAfterLogin();
            return;
        }

        ShowLoginScreen();

        SetStatus("Initializing Firebase...");
        try
        {
            await FirebaseGoogleSignIn.InitializeIfNeeded();
            if (this == null) return;
            _auth = FirebaseAuth.DefaultInstance;
            if (_auth != null && _auth.CurrentUser != null)
            {
                _auth.SignOut();
            }
            SetStatus("Ready to sign in.");
        }
        catch (Exception e)
        {
            if (this == null) return;
            SetStatus("Firebase Error: " + e.Message);
        }
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (startGameButton) startGameButton.onClick.RemoveListener(OnClickStartGame);
        if (quickJoinButton) quickJoinButton.onClick.RemoveListener(OnClickQuickJoin);
        if (lobbyNetwork != null) lobbyNetwork.OnStateChanged -= OnNetworkStateChanged;
        GameAudioManager.VolumeChanged -= SyncLobbyAudioFromSettings;

        _oauthCts?.Cancel();
        _oauthCts?.Dispose();
    }

    // --- เธฃเธฐเธเธเน€เธชเธตเธขเธ BGM เนเธฅเธฐ SFX เธเธธเนเธก ---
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
            btn.onClick.RemoveListener(PlayButtonClickSound);
            btn.onClick.AddListener(PlayButtonClickSound);

            var hook = btn.gameObject.GetComponent<ButtonHoverSoundHook>();
            if (hook == null)
            {
                hook = btn.gameObject.AddComponent<ButtonHoverSoundHook>();
            }
            hook.owner = this;
            hook.button = btn;
        }
    }

    private void SyncLobbyAudioFromSettings()
    {
        AudioListener.volume = GameAudioManager.MasterVolume;

        if (bgmSource != null)
        {
            bgmSource.volume = GameAudioManager.BgmVolume;
            bgmSource.mute = GameAudioManager.BgmVolume <= 0.001f || GameAudioManager.MasterVolume <= 0.001f;
        }

        if (sfxSource != null)
        {
            sfxSource.mute = GameAudioManager.UiVolume <= 0.001f || GameAudioManager.MasterVolume <= 0.001f;
        }
    }

    public void PlayButtonClickSound()
    {
        if (sfxSource != null && buttonClickClip != null)
            sfxSource.PlayOneShot(buttonClickClip, clickVolume * GameAudioManager.UiVolume);
    }

    public void PlayButtonHoverSound()
    {
        if (sfxSource != null && buttonHoverClip != null)
            sfxSource.PlayOneShot(buttonHoverClip, hoverVolume * GameAudioManager.UiVolume);
    }

    public void SwitchBgmByScrollbar(float value)
    {
        GameAudioManager.SetBgmVolume(value < 0.5f ? 0f : 0.65f);
    }

    public void SwitchSfxByScrollbar(float value)
    {
        GameAudioManager.SetUiVolume(value < 0.5f ? 0f : 0.85f);
        GameAudioManager.SetSfxVolume(value < 0.5f ? 0f : 0.90f);
    }

    public void ToggleBgm(bool isOn)
    {
        GameAudioManager.SetBgmVolume(isOn ? 0.65f : 0f);
    }

    public void ToggleSfx(bool isOn)
    {
        GameAudioManager.SetSfxVolume(isOn ? 0.90f : 0f);
        GameAudioManager.SetUiVolume(isOn ? 0.85f : 0f);
    }

    public void SetBgmVolume(float volume)
    {
        GameAudioManager.SetBgmVolume(volume);
    }

    public void SetSfxVolume(float volume)
    {
        GameAudioManager.SetSfxVolume(volume);
        GameAudioManager.SetUiVolume(volume);
    }

    public void SetMasterVolume(float volume)
    {
        GameAudioManager.SetMasterVolume(volume);
    }

    // --- เธฃเธฐเธเธเธชเธฅเธฑเธเธซเธเนเธฒเธเธญ ---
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

        if (lobbyNetwork == null || !lobbyNetwork.gameObject.activeInHierarchy || !lobbyNetwork.enabled)
            lobbyNetwork = LobbyNetwork.Instance != null ? LobbyNetwork.Instance : FindAnyObjectByType<LobbyNetwork>();

        if (lobbyNetwork == null)
        {
            SetStatus("LobbyNetwork is missing in the scene.");
            return;
        }

        SetStatus("Connecting to Photon...");
        bool ok = await lobbyNetwork.ConnectToPhotonAsync();
        if (this == null) return;

        // เน€เธเธดเธ”เนเธซเนเธเธ”เธเธธเนเธกเนเธ”เนเน€เธชเธกเธญเธซเธฅเธฑเธเธเธเธฃเธญเธเน€เธเธทเนเธญเธกเธ•เนเธญ เน€เธเธทเนเธญเธฃเธญเธเธฃเธฑเธเธเธฒเธฃเธเธ” Retry เธซเธฒเธ Photon เธซเธฅเธธเธ”เธเธฑเนเธงเธเธฃเธฒเธง
        if (startGameButton) startGameButton.interactable = true;
        if (quickJoinButton) quickJoinButton.interactable = true;
        if (ok) SetStatus("Ready!");
    }

    public void OpenOptionsPanel()
    {
        _returnToLobbyAfterOptions = false;
        if (menuPanel) menuPanel.SetActive(false);
        if (mainMenu3DScene) mainMenu3DScene.SetActive(false);
        if (creditPanel) creditPanel.SetActive(false);
        if (optionsPanel)
        {
            optionsPanel.SetActive(true);
            if (_lobbyOptionsPanel != null) _lobbyOptionsPanel.RefreshOnOpen();
        }
    }

    public void OpenOptionsFromLobby()
    {
        _returnToLobbyAfterOptions = true;
        if (lobbyPanel) lobbyPanel.SetActive(false);
        if (lobbyStage3D) lobbyStage3D.SetActive(false);
        if (creditPanel) creditPanel.SetActive(false);
        if (optionsPanel)
        {
            optionsPanel.SetActive(true);
            if (_lobbyOptionsPanel != null) _lobbyOptionsPanel.RefreshOnOpen();
        }
    }

    public void OpenCreditPanel()
    {
        _returnToLobbyAfterOptions = false;
        if (menuPanel) menuPanel.SetActive(false);
        if (mainMenu3DScene) mainMenu3DScene.SetActive(true);
        if (optionsPanel) optionsPanel.SetActive(false);
        if (creditPanel) creditPanel.SetActive(true);
    }

    public void CloseSubPanels()
    {
        if (optionsPanel) optionsPanel.SetActive(false);
        if (creditPanel) creditPanel.SetActive(false);

        if (_returnToLobbyAfterOptions)
        {
            _returnToLobbyAfterOptions = false;
            if (lobbyPanel) lobbyPanel.SetActive(true);
            if (lobbyStage3D) lobbyStage3D.SetActive(true);
            return;
        }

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

    // --- เธฃเธฐเธเธ Sign-In เธ—เธธเธเธฃเธนเธเนเธเธ (เธเธนเธเน€เธเนเธฒ GoogleAPI เธเธฃเธ) ---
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
            string uid = result.User.UserId ?? "0000";
            string guestName = "Guest_" + uid.Substring(0, Math.Min(4, uid.Length));
            await FinalizeProfileAndEnterMenu(uid, guestName);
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

        if (this == null) return;
        ShowMenuAfterLogin();
    }

    // --- เธเธธเนเธกเน€เธเนเธฒเน€เธฅเนเธเนเธฅเธฐเธเธฑเธ”เธเธฒเธฃเธซเนเธญเธ ---
    public async void OnClickStartGame()
    {
        if (lobbyNetwork == null || !lobbyNetwork.gameObject.activeInHierarchy || !lobbyNetwork.enabled)
            lobbyNetwork = LobbyNetwork.Instance != null ? LobbyNetwork.Instance : FindAnyObjectByType<LobbyNetwork>();

        if (lobbyNetwork == null)
        {
            SetStatus("LobbyNetwork is missing in the scene.");
            return;
        }

        if (lobbyNetwork.CurrentState == LobbyNetwork.State.Idle ||
            lobbyNetwork.CurrentState == LobbyNetwork.State.Failed)
        {
            if (startGameButton) startGameButton.interactable = false;
            bool ok = await lobbyNetwork.ConnectToPhotonAsync();
            if (this == null) return;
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
        if (lobbyNetwork == null || !lobbyNetwork.gameObject.activeInHierarchy || !lobbyNetwork.enabled)
            lobbyNetwork = LobbyNetwork.Instance != null ? LobbyNetwork.Instance : FindAnyObjectByType<LobbyNetwork>();

        if (lobbyNetwork == null)
        {
            SetStatus("LobbyNetwork is missing in the scene.");
            return;
        }

        if (quickJoinButton != null) quickJoinButton.interactable = false;
        SetStatus("Joining Lobby...");

        bool ok = await lobbyNetwork.QuickJoinAsync();
        if (this == null) return;

        if (ok)
        {
            OpenLobbyPanel();
        }
        else
        {
            if (lobbyPanel) lobbyPanel.SetActive(false);
            if (lobbyStage3D) lobbyStage3D.SetActive(false);
            if (menuPanel) menuPanel.SetActive(true);
            if (mainMenu3DScene) mainMenu3DScene.SetActive(true);
            if (quickJoinButton != null) quickJoinButton.interactable = true;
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
        else if (state == LobbyNetwork.State.ConnectedToPhoton)
        {
            if (startGameButton) startGameButton.interactable = true;
            if (quickJoinButton) quickJoinButton.interactable = true;
        }
        else if (state == LobbyNetwork.State.Idle)
        {
            if (quickJoinButton) quickJoinButton.interactable = true;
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

