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
    [Header("Google OAuth (prefer StreamingAssets/google_oauth_config.json — never commit real secret!)")]
    public string googleDesktopClientId = "";
    public string googleDesktopClientSecret = "";

    [Serializable]
    private sealed class GoogleOAuthFileConfig
    {
        public string clientId;
        public string clientSecret;
    }

    /// <summary>
    /// โหลด Google Desktop OAuth credentials จาก (1) Env Vars, (2) StreamingAssets/google_oauth_config.json (gitignored),
    /// หรือ (3) Inspector fallback เพื่อไม่ให้ฝัง client_secret ไว้ในซอร์สโค้ด/Scene บน Git
    /// </summary>
    public bool ResolveGoogleOAuthCredentials(out string clientId, out string clientSecret)
    {
        clientId = Environment.GetEnvironmentVariable("TWS_GOOGLE_CLIENT_ID")?.Trim() ?? "";
        clientSecret = Environment.GetEnvironmentVariable("TWS_GOOGLE_CLIENT_SECRET")?.Trim() ?? "";
        if (!string.IsNullOrEmpty(clientId) && !string.IsNullOrEmpty(clientSecret))
            return true;

        try
        {
            string cfgPath = System.IO.Path.Combine(Application.streamingAssetsPath, "google_oauth_config.json");
            if (System.IO.File.Exists(cfgPath))
            {
                var parsed = JsonUtility.FromJson<GoogleOAuthFileConfig>(System.IO.File.ReadAllText(cfgPath));
                if (parsed != null)
                {
                    if (string.IsNullOrEmpty(clientId) && !string.IsNullOrWhiteSpace(parsed.clientId))
                        clientId = parsed.clientId.Trim();
                    if (string.IsNullOrEmpty(clientSecret) && !string.IsNullOrWhiteSpace(parsed.clientSecret))
                        clientSecret = parsed.clientSecret.Trim();
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[GUIControl] Failed reading StreamingAssets/google_oauth_config.json: {ex.Message}");
        }

        if (string.IsNullOrEmpty(clientId) && !string.IsNullOrWhiteSpace(googleDesktopClientId))
            clientId = googleDesktopClientId.Trim();
        if (string.IsNullOrEmpty(clientSecret) && !string.IsNullOrWhiteSpace(googleDesktopClientSecret))
            clientSecret = googleDesktopClientSecret.Trim();

        return !string.IsNullOrEmpty(clientId) && !string.IsNullOrEmpty(clientSecret)
            && !clientId.StartsWith("YOUR_", StringComparison.OrdinalIgnoreCase)
            && !clientSecret.StartsWith("YOUR_", StringComparison.OrdinalIgnoreCase);
    }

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
    [HideInInspector] public TMP_InputField regConfirmPassInput;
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
    private bool _userInitiatedSignIn;

    private const string PrefLastLoginEmail = "Auth_LastLoginEmail";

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

        EnsureLoginBindings();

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
            var bgImg = loginBG.GetComponent<Image>();
            if (bgImg != null) bgImg.raycastTarget = false;
        }

        ConfigureLoginInputFields();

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

        var mgr = GameAudioManager.EnsureExists();
        if (mgr != null) mgr.SyncVolumesNow();
        GameAudioManager.VolumeChanged -= SyncLobbyAudioFromSettings;
        GameAudioManager.VolumeChanged += SyncLobbyAudioFromSettings;

        OptimizeLobby3DStages();
        SetupAudioAndButtonSounds();
        SyncLobbyAudioFromSettings();
    }

    private void EnsureLoginBindings()
    {
        Transform searchRoot = loginPanel != null ? loginPanel.transform : transform;
        if (signInWindow == null)
        {
            Transform t = FindChildByName(searchRoot, "SignInWindow");
            if (t != null) signInWindow = t.gameObject;
        }
        if (registerWindow == null)
        {
            Transform t = FindChildByName(searchRoot, "RegisterWindow");
            if (t != null) registerWindow = t.gameObject;
        }
        if (loginEmailInput == null)
            loginEmailInput = FindComponentByName<TMP_InputField>(searchRoot, "Input_LoginEmail");
        if (loginPassInput == null)
            loginPassInput = FindComponentByName<TMP_InputField>(searchRoot, "Input_LoginPass");
        if (emailLoginButton == null)
            emailLoginButton = FindComponentByName<Button>(searchRoot, "Btn_Login");
        if (regAccountInput == null)
            regAccountInput = FindComponentByName<TMP_InputField>(searchRoot, "Input_RegAccount");
        if (regEmailInput == null)
            regEmailInput = FindComponentByName<TMP_InputField>(searchRoot, "Input_RegEmail");
        if (regPassInput == null)
            regPassInput = FindComponentByName<TMP_InputField>(searchRoot, "Input_RegPass");
        if (debug == null)
            debug = FindComponentByName<TMP_Text>(searchRoot, "StatusText");
    }

    private static Transform FindChildByName(Transform root, string targetName)
    {
        if (root == null) return null;
        var all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && string.Equals(all[i].name, targetName, StringComparison.OrdinalIgnoreCase))
                return all[i];
        }
        return null;
    }

    private static T FindComponentByName<T>(Transform root, string targetName) where T : Component
    {
        Transform t = FindChildByName(root, targetName);
        return t != null ? t.GetComponent<T>() : null;
    }

    private void ConfigureLoginInputFields()
    {
        PrepareEmailInput(loginEmailInput);
        PrepareEmailInput(regEmailInput);
        PreparePasswordInput(loginPassInput, OnClickEmailLogin);
        PreparePasswordInput(regPassInput, OnClickRegisterOK);

        if (regAccountInput != null)
        {
            regAccountInput.customCaretColor = true;
            regAccountInput.caretColor = LobbyGrimoireStyler.GoldBright;
        }

        if (loginEmailInput != null && string.IsNullOrEmpty(loginEmailInput.text))
        {
            string savedEmail = PlayerPrefs.GetString(PrefLastLoginEmail, "");
            if (!string.IsNullOrEmpty(savedEmail))
                loginEmailInput.text = savedEmail;
        }

        if (debug != null)
        {
            var drt = debug.rectTransform;
            if (drt != null && drt.sizeDelta.x < 520f)
                drt.sizeDelta = new Vector2(560f, Mathf.Max(drt.sizeDelta.y, 68f));
            debug.textWrappingMode = TextWrappingModes.Normal;
            debug.enableAutoSizing = true;
            debug.fontSizeMin = 12f;
            debug.fontSizeMax = 20f;
            debug.alignment = TextAlignmentOptions.Center;
            debug.raycastTarget = false;
        }
    }

    private static void PrepareEmailInput(TMP_InputField input)
    {
        if (input == null) return;
        input.contentType = TMP_InputField.ContentType.Standard;
        input.characterValidation = TMP_InputField.CharacterValidation.None;
        input.lineType = TMP_InputField.LineType.SingleLine;
        input.customCaretColor = true;
        input.caretColor = LobbyGrimoireStyler.GoldBright;
        input.ForceLabelUpdate();
    }

    private static void PreparePasswordInput(TMP_InputField input, Action onSubmit)
    {
        if (input == null) return;
        input.contentType = TMP_InputField.ContentType.Password;
        input.characterValidation = TMP_InputField.CharacterValidation.None;
        input.lineType = TMP_InputField.LineType.SingleLine;
        input.customCaretColor = true;
        input.caretColor = LobbyGrimoireStyler.GoldBright;
        if (onSubmit != null)
        {
            input.onSubmit.RemoveAllListeners();
            input.onSubmit.AddListener(_ => onSubmit());
        }
        input.ForceLabelUpdate();
    }

    private static string SanitizeEmail(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return string.Empty;
        return raw.Replace("\u200B", "").Replace("\uFEFF", "").Replace("\r", "").Replace("\n", "").Trim();
    }

    private static string SanitizePassword(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return string.Empty;
        return raw.Replace("\u200B", "").Replace("\uFEFF", "").Replace("\r", "").Replace("\n", "");
    }

    private static string FormatAuthError(Exception ex)
    {
        if (ex == null) return GameLocalization.T("Unknown error", "เกิดข้อผิดพลาดไม่ทราบสาเหตุ");
        Exception root = ex.GetBaseException() ?? ex;
        string msg = root.Message ?? ex.Message ?? "Auth error";
        string lower = msg.ToLowerInvariant();
        if (lower.Contains("invalid_login_credentials") || lower.Contains("invalid-credential") ||
            lower.Contains("wrong-password") || lower.Contains("password is invalid"))
            return GameLocalization.T("Invalid email or password.", "อีเมลหรือรหัสผ่านไม่ถูกต้อง");
        if (lower.Contains("user-not-found") || lower.Contains("no user record"))
            return GameLocalization.T("Account not found. Please register first.", "ไม่พบบัญชีนี้ กรุณาสมัครสมาชิกก่อน");
        if (lower.Contains("invalid-email") || lower.Contains("badly formatted"))
            return GameLocalization.T("Email format is invalid.", "รูปแบบอีเมลไม่ถูกต้อง");
        if (lower.Contains("email-already-in-use"))
            return GameLocalization.T("This email is already registered.", "อีเมลนี้ถูกใช้งานแล้ว");
        if (lower.Contains("weak-password") || lower.Contains("6 characters"))
            return GameLocalization.T("Password must be at least 6 characters.", "รหัสผ่านต้องยาวอย่างน้อย 6 ตัวอักษร");
        if (lower.Contains("network") || lower.Contains("timeout"))
            return GameLocalization.T("Network error. Check internet connection.", "เชื่อมต่อไม่สำเร็จ กรุณาตรวจสอบอินเทอร์เน็ต");
        return msg;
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
            if (allTransforms[i].name.IndexOf("MMORPG_Map_V4_Final", StringComparison.OrdinalIgnoreCase) >= 0 ||
                allTransforms[i].name.IndexOf("FinalTestv1", StringComparison.OrdinalIgnoreCase) >= 0)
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
            // Note: Do NOT force enableInstancing = true at runtime because Standalone Builds strip unused instancing variants.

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
        SyncLobbyAudioFromSettings();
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

        SetStatus(GameLocalization.T("Initializing Firebase...", "กำลังเชื่อมต่อระบบบัญชี..."));
        try
        {
            await FirebaseGoogleSignIn.InitializeIfNeeded();
            if (this == null) return;
            _auth = FirebaseAuth.DefaultInstance;
            if (!_userInitiatedSignIn && _auth != null && _auth.CurrentUser != null)
            {
                _auth.SignOut();
            }
            if (!_userInitiatedSignIn && !_busy)
                SetStatus(GameLocalization.T("Ready to sign in.", "พร้อมเข้าสู่ระบบ"));
        }
        catch (Exception e)
        {
            if (this == null) return;
            Debug.LogError("[GUIControl] Firebase init error: " + e);
            SetStatus("Firebase Error: " + FormatAuthError(e));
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
        if (menuBgmClip != null)
        {
            GameAudioManager.SetSharedMenuBgm(menuBgmClip);
            if (bgmSource != null && bgmSource.isPlaying)
                bgmSource.Stop();
            GameAudioManager.PlayBgm(menuBgmClip);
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
        AudioListener.volume = GameAudioManager.ComputeListenerVolume(GameAudioManager.MasterVolume);

        if (bgmSource != null)
        {
            if (menuBgmClip != null && bgmSource.isPlaying)
                bgmSource.Stop();
            bgmSource.volume = GameAudioManager.GetEffectiveBgmVolume();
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
        {
            float effVol = clickVolume * GameAudioManager.GetChannelUiGain();
            if (effVol > 0.001f)
                sfxSource.PlayOneShot(buttonClickClip, effVol);
            return;
        }
        GameAudioManager.Play(GameSfxCue.UiClick);
    }

    public void PlayButtonHoverSound()
    {
        if (sfxSource != null && buttonHoverClip != null)
        {
            float effVol = hoverVolume * GameAudioManager.GetChannelUiGain();
            if (effVol > 0.001f)
                sfxSource.PlayOneShot(buttonHoverClip, effVol);
            return;
        }
        GameAudioManager.PlayUiHover();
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
        if (loginPanel)
        {
            loginPanel.SetActive(true);
            loginPanel.transform.SetAsLastSibling();
        }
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
        if (mainMenu3DScene && !mainMenu3DScene.activeSelf)
        {
            GrimoireLoadingScreenUI.ShowAndWaitStageReady(
                () =>
                {
                    if (mainMenu3DScene != null) mainMenu3DScene.SetActive(true);
                },
                GameLocalization.T("PREPARING MAIN HALL", "กำลังเตรียมหน้าต่างหลัก"),
                null,
                fastIfCached: true);
        }
        else if (mainMenu3DScene)
        {
            mainMenu3DScene.SetActive(true);
        }
        if (_grimoireStyler != null) _grimoireStyler.RefreshMainMenuProfilePill();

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
        bool ok = false;
        try
        {
            ok = await lobbyNetwork.ConnectToPhotonAsync();
        }
        catch (Exception ex)
        {
            Debug.LogError($"[GUIControl] ShowMenuAfterLogin connect threw: {ex.Message}");
            if (this != null) SetStatus("Connection failed — click button to retry.");
        }
        finally
        {
            if (this != null)
            {
                if (startGameButton) startGameButton.interactable = true;
                if (quickJoinButton) quickJoinButton.interactable = true;
            }
        }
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
        if (_grimoireStyler != null)
            _grimoireStyler.EnsureCreditPanelReady();

        if (creditPanel == null)
        {
            Debug.LogWarning("[GUIControl] CreditPanel missing; staying on Main Menu.");
            return;
        }

        if (menuPanel) menuPanel.SetActive(false);
        if (mainMenu3DScene) mainMenu3DScene.SetActive(true);
        if (optionsPanel) optionsPanel.SetActive(false);
        creditPanel.SetActive(true);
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

        bool needWarm = lobbyStage3D != null && !lobbyStage3D.activeSelf;
        if (needWarm)
        {
            GrimoireLoadingScreenUI.ShowAndWaitStageReady(
                () =>
                {
                    if (lobbyStage3D != null) lobbyStage3D.SetActive(true);
                    if (lobbyPanel != null) lobbyPanel.SetActive(true);
                },
                GameLocalization.T("ENTERING PARTY LOBBY", "กำลังเข้าสู่ห้องปาร์ตี้"),
                null,
                fastIfCached: true);
        }
        else
        {
            if (lobbyPanel) lobbyPanel.SetActive(true);
            if (lobbyStage3D) lobbyStage3D.SetActive(true);
        }
    }

    public void BackToMenuPanel()
    {
        if (createRoomPanel) createRoomPanel.SetActive(false);
        if (lobbyPanel) lobbyPanel.SetActive(false);
        if (lobbyStage3D) lobbyStage3D.SetActive(false);
        if (menuPanel) menuPanel.SetActive(true);
        if (mainMenu3DScene && !mainMenu3DScene.activeSelf)
        {
            GrimoireLoadingScreenUI.ShowAndWaitStageReady(
                () =>
                {
                    if (mainMenu3DScene != null) mainMenu3DScene.SetActive(true);
                },
                GameLocalization.T("RETURNING TO MAIN HALL", "กำลังกลับสู่หน้าเมนูหลัก"),
                null,
                fastIfCached: true);
        }
        else if (mainMenu3DScene)
        {
            mainMenu3DScene.SetActive(true);
        }
        if (_grimoireStyler != null) _grimoireStyler.RefreshMainMenuProfilePill();
    }

    // --- เธฃเธฐเธเธ Sign-In เธ—เธธเธเธฃเธนเธเนเธเธ (เธเธนเธเน€เธเนเธฒ GoogleAPI เธเธฃเธ) ---
    public void OnClickSignIn() => OnClickGoogleSignIn();

    public async void OnClickGoogleSignIn()
    {
        if (_busy) return;
        if (!ResolveGoogleOAuthCredentials(out string resolvedClientId, out string resolvedClientSecret))
        {
            SetStatus(GameLocalization.T(
                "Missing Google OAuth config (place StreamingAssets/google_oauth_config.json).",
                "ไม่พบไฟล์ตั้งค่า Google Sign-In (StreamingAssets/google_oauth_config.json)"));
            return;
        }

        _userInitiatedSignIn = true;
        _busy = true;
        _pass = false;
        if (api != null) api.stage = 0;
        if (signInbutton != null) signInbutton.interactable = false;
        SetStatus(GameLocalization.T("Opening browser for Google Sign-In...", "กำลังเปิดเบราว์เซอร์เพื่อเข้าสู่ระบบ Google..."));
        GrimoireLoadingScreenUI.Show(
            GameLocalization.T("GOOGLE SIGN-IN", "เข้าสู่ระบบด้วย GOOGLE"),
            GameLocalization.T("Complete sign-in in your browser...", "กรุณายืนยันตัวตนในหน้าต่างเบราว์เซอร์..."),
            autoHideOnSceneLoad: false, maxTimeoutSec: 90f);

        try
        {
            _oauthCts?.Cancel();
            _oauthCts?.Dispose();
            _oauthCts = new CancellationTokenSource();

            var oauth = new GoogleOAuthLoopback(
                resolvedClientId,
                resolvedClientSecret,
                "openid", "email", "profile"
            );
            GoogleTokenResponse tokens = await oauth.SignInAsync(_oauthCts.Token);

            SetStatus(GameLocalization.T("Exchanging token with Firebase...", "กำลังยืนยันตัวตนกับเซิร์ฟเวอร์..."));
            FirebaseUser user = await FirebaseGoogleSignIn.SignInWithIdTokenAsync(tokens.id_token);

            Debug.Log($"Firebase UID: {user.UserId}");
            string fallbackName = string.IsNullOrEmpty(user.DisplayName) ? user.Email : user.DisplayName;
            await FinalizeProfileAndEnterMenu(user.UserId, fallbackName);
            _pass = true;
        }
        catch (Exception ex)
        {
            Debug.LogError("Google sign-in failed: " + ex);
            SetStatus(GameLocalization.T("Sign-in failed: ", "เข้าสู่ระบบไม่สำเร็จ: ") + FormatAuthError(ex));
            if (api != null) api.stage = 1;
            _pass = false;
        }
        finally
        {
            GrimoireLoadingScreenUI.Hide(0.15f);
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
        string email = loginEmailInput != null ? SanitizeEmail(loginEmailInput.text) : "";
        string password = loginPassInput != null ? SanitizePassword(loginPassInput.text) : "";

        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
        {
            SetStatus(GameLocalization.T("Please enter email and password.", "กรุณากรอกอีเมลและรหัสผ่านให้ครบ"));
            return;
        }

        if (!email.Contains("@") || !email.Contains("."))
        {
            SetStatus(GameLocalization.T("Please enter a valid email address.", "กรุณากรอกรูปแบบอีเมลให้ถูกต้อง"));
            return;
        }

        _userInitiatedSignIn = true;
        _busy = true;
        if (emailLoginButton != null) emailLoginButton.interactable = false;
        SetStatus(GameLocalization.T("Signing in...", "กำลังเข้าสู่ระบบ..."));
        GrimoireLoadingScreenUI.Show(
            GameLocalization.T("SIGNING IN", "กำลังเข้าสู่ระบบ"),
            email,
            autoHideOnSceneLoad: false, maxTimeoutSec: 25f);

        try
        {
            await FirebaseGoogleSignIn.InitializeIfNeeded();
            if (this == null) return;
            _auth = FirebaseAuth.DefaultInstance;

            var result = await _auth.SignInWithEmailAndPasswordAsync(email, password);
            if (this == null) return;
            if (result == null || result.User == null)
                throw new Exception("Firebase returned empty user session.");

            PlayerPrefs.SetString(PrefLastLoginEmail, email);
            PlayerPrefs.Save();

            string fallbackName = string.IsNullOrEmpty(result.User.DisplayName) ? email.Split('@')[0] : result.User.DisplayName;
            await FinalizeProfileAndEnterMenu(result.User.UserId, fallbackName);
        }
        catch (Exception e)
        {
            Debug.LogError("[GUIControl] Email sign-in failed: " + e);
            SetStatus(GameLocalization.T("Sign in failed: ", "เข้าสู่ระบบไม่สำเร็จ: ") + FormatAuthError(e));
        }
        finally
        {
            GrimoireLoadingScreenUI.Hide(0.15f);
            if (emailLoginButton != null) emailLoginButton.interactable = true;
            _busy = false;
        }
    }

    public async void OnClickRegisterOK()
    {
        if (_busy) return;
        string username = regAccountInput != null ? SanitizeEmail(regAccountInput.text) : "";
        string email = regEmailInput != null ? SanitizeEmail(regEmailInput.text) : "";
        string password = regPassInput != null ? SanitizePassword(regPassInput.text) : "";

        if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
        {
            SetStatus(GameLocalization.T("Please fill in all fields.", "กรุณากรอกข้อมูลให้ครบทุกช่อง"));
            return;
        }

        if (password.Length < 6)
        {
            SetStatus(GameLocalization.T("Password must be at least 6 characters.", "รหัสผ่านต้องยาวอย่างน้อย 6 ตัวอักษร"));
            return;
        }

        if (regConfirmPassInput != null)
        {
            string confirmPassword = SanitizePassword(regConfirmPassInput.text);
            if (!string.Equals(password, confirmPassword, StringComparison.Ordinal))
            {
                SetStatus(GameLocalization.T("Passwords do not match. Please re-enter.", "รหัสผ่านทั้งสองช่องไม่ตรงกัน กรุณากรอกใหม่"));
                regConfirmPassInput.ActivateInputField();
                return;
            }
        }

        _userInitiatedSignIn = true;
        _busy = true;
        if (registerOkButton != null) registerOkButton.interactable = false;
        SetStatus(GameLocalization.T("Registering...", "กำลังสมัครสมาชิก..."));
        GrimoireLoadingScreenUI.Show(
            GameLocalization.T("CREATING ACCOUNT", "กำลังสร้างบัญชีผู้ใช้"),
            email,
            autoHideOnSceneLoad: false, maxTimeoutSec: 25f);

        try
        {
            await FirebaseGoogleSignIn.InitializeIfNeeded();
            if (this == null) return;
            _auth = FirebaseAuth.DefaultInstance;

            var result = await _auth.CreateUserWithEmailAndPasswordAsync(email, password);
            if (this == null) return;
            if (result == null || result.User == null)
                throw new Exception("Firebase returned empty user session.");

            UserProfile profile = new UserProfile { DisplayName = username };
            await result.User.UpdateUserProfileAsync(profile);

            PlayerPrefs.SetString(PrefLastLoginEmail, email);
            PlayerPrefs.Save();

            await FinalizeProfileAndEnterMenu(result.User.UserId, username);
        }
        catch (Exception e)
        {
            Debug.LogError("[GUIControl] Register failed: " + e);
            SetStatus(GameLocalization.T("Registration failed: ", "สมัครสมาชิกไม่สำเร็จ: ") + FormatAuthError(e));
        }
        finally
        {
            GrimoireLoadingScreenUI.Hide(0.15f);
            if (registerOkButton != null) registerOkButton.interactable = true;
            _busy = false;
        }
    }

    public async void OnClickGuestLogin()
    {
        if (_busy) return;
        _userInitiatedSignIn = true;
        _busy = true;
        if (guestLoginButton != null) guestLoginButton.interactable = false;
        SetStatus(GameLocalization.T("Signing in as Guest...", "กำลังเข้าสู่ระบบแบบผู้เยี่ยมชม..."));
        GrimoireLoadingScreenUI.Show(
            GameLocalization.T("GUEST ACCESS", "เข้าสู่ระบบผู้เยี่ยมชม"),
            GameLocalization.T("Preparing adventurer profile...", "กำลังเตรียมข้อมูลนักผจญภัย..."),
            autoHideOnSceneLoad: false, maxTimeoutSec: 25f);

        try
        {
            await FirebaseGoogleSignIn.InitializeIfNeeded();
            if (this == null) return;
            _auth = FirebaseAuth.DefaultInstance;

            if (_auth.CurrentUser != null)
            {
                _auth.SignOut();
            }

            var result = await _auth.SignInAnonymouslyAsync();
            if (this == null) return;
            string uid = result.User.UserId ?? "0000";
            string guestName = "Guest_" + uid.Substring(0, Math.Min(4, uid.Length));
            await FinalizeProfileAndEnterMenu(uid, guestName);
        }
        catch (Exception e)
        {
            Debug.LogError("[GUIControl] Guest sign-in failed: " + e);
            SetStatus(GameLocalization.T("Guest sign in failed: ", "เข้าสู่ระบบผู้เยี่ยมชมไม่สำเร็จ: ") + FormatAuthError(e));
        }
        finally
        {
            GrimoireLoadingScreenUI.Hide(0.15f);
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
    private void EnsureCharacterCreatedBeforeRoom(System.Action onReady)
    {
        if (CharacterProfileManager.HasAnyCreatedProfile())
        {
            onReady?.Invoke();
            return;
        }

        var charSelect = CharacterSelectPopupUI.Instance != null
            ? CharacterSelectPopupUI.Instance
            : FindAnyObjectByType<CharacterSelectPopupUI>(FindObjectsInactive.Include);

        if (charSelect == null)
        {
            onReady?.Invoke();
            return;
        }

        bool restoreMenu = menuPanel != null && menuPanel.activeSelf;
        bool restoreMenu3D = mainMenu3DScene != null && mainMenu3DScene.activeSelf;
        if (menuPanel) menuPanel.SetActive(false);
        if (mainMenu3DScene) mainMenu3DScene.SetActive(false);

        charSelect.OpenForMandatoryCreation(
            onCreated: () =>
            {
                if (this == null) return;
                onReady?.Invoke();
            },
            onCancelled: () =>
            {
                if (this == null) return;
                if (menuPanel && restoreMenu) menuPanel.SetActive(true);
                if (mainMenu3DScene && restoreMenu3D) mainMenu3DScene.SetActive(true);
            },
            allowCancel: true);
    }

    public void OnClickStartGame()
    {
        EnsureCharacterCreatedBeforeRoom(ExecuteOpenCreateRoomAfterHeroCheckAsync);
    }

    private async void ExecuteOpenCreateRoomAfterHeroCheckAsync()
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
            bool ok = false;
            try
            {
                ok = await lobbyNetwork.ConnectToPhotonAsync();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[GUIControl] OpenCreateRoom connect threw: {ex.Message}");
                if (this != null) SetStatus("Failed to connect to server.");
            }
            finally
            {
                if (this != null && startGameButton) startGameButton.interactable = true;
            }
            if (this == null || !ok) return;
        }

        if (menuPanel) menuPanel.SetActive(false);
        if (mainMenu3DScene) mainMenu3DScene.SetActive(false);
        if (lobbyPanel) lobbyPanel.SetActive(false);
        if (lobbyStage3D) lobbyStage3D.SetActive(false);
        if (createRoomPanel) createRoomPanel.SetActive(true);
    }

    public void OnClickQuickJoin()
    {
        EnsureCharacterCreatedBeforeRoom(ExecuteQuickJoinAfterHeroCheckAsync);
    }

    private async void ExecuteQuickJoinAfterHeroCheckAsync()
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

        bool ok = false;
        try
        {
            ok = await lobbyNetwork.QuickJoinAsync();
        }
        catch (Exception ex)
        {
            Debug.LogError($"[GUIControl] QuickJoinAsync threw: {ex.Message}");
            if (this != null) SetStatus("Quick Join failed — please try again.");
        }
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
        GrimoireConfirmModalUI.Show(
            GameLocalization.T("QUIT GAME", "ออกจากเกม"),
            GameLocalization.T(
                "Are you sure you want to leave the realm and close the game?",
                "คุณแน่ใจหรือไม่ว่าต้องการออกจากเกม?"),
            GameLocalization.T("QUIT", "ออกเกม"),
            GameLocalization.T("CANCEL", "ยกเลิก"),
            ExecuteQuitGame,
            isDanger: true);
    }

    private void ExecuteQuitGame()
    {
        Application.Quit();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }

    // ------------------------------------------------------------------ D1 & D2: Tab Cycling, Forgot Password, Sign Out

    private void Update()
    {
        if (loginPanel == null || !loginPanel.activeInHierarchy) return;
        if (GrimoireConfirmModalUI.IsAnyOpen || GrimoireLoadingScreenUI.IsVisible) return;

        var kb = Keyboard.current;
        if (kb != null && kb.tabKey.wasPressedThisFrame)
        {
            bool reverse = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
            CycleLoginTabFocus(reverse);
        }
    }

    private void CycleLoginTabFocus(bool reverse)
    {
        TMP_InputField[] order = (registerWindow != null && registerWindow.activeInHierarchy)
            ? new[] { regAccountInput, regEmailInput, regPassInput, regConfirmPassInput }
            : new[] { loginEmailInput, loginPassInput };

        int activeIdx = -1;
        for (int i = 0; i < order.Length; i++)
        {
            if (order[i] != null && order[i].isFocused)
            {
                activeIdx = i;
                break;
            }
        }

        int step = reverse ? -1 : 1;
        int start = activeIdx < 0 ? (reverse ? order.Length - 1 : 0) : activeIdx + step;
        for (int tries = 0; tries < order.Length; tries++)
        {
            int idx = ((start + tries * step) % order.Length + order.Length) % order.Length;
            if (order[idx] != null && order[idx].gameObject.activeInHierarchy && order[idx].interactable)
            {
                order[idx].Select();
                order[idx].ActivateInputField();
                return;
            }
        }
    }

    public async void OnClickForgotPassword()
    {
        if (_busy) return;
        string email = loginEmailInput != null ? SanitizeEmail(loginEmailInput.text) : "";
        if (string.IsNullOrEmpty(email) || !email.Contains("@") || !email.Contains("."))
        {
            SetStatus(GameLocalization.T(
                "Enter your email above first, then click Forgot Password.",
                "กรุณากรอกอีเมลในช่องด้านบนก่อน แล้วค่อยกด ลืมรหัสผ่าน"));
            if (loginEmailInput != null) loginEmailInput.ActivateInputField();
            return;
        }

        _busy = true;
        SetStatus(GameLocalization.T("Sending password reset email...", "กำลังส่งอีเมลรีเซ็ตรหัสผ่าน..."));
        try
        {
            await FirebaseGoogleSignIn.InitializeIfNeeded();
            if (this == null) return;
            _auth = FirebaseAuth.DefaultInstance;
            await _auth.SendPasswordResetEmailAsync(email);
            if (this == null) return;
            SetStatus(GameLocalization.Tf(
                "Password reset link sent to {0}. Check your inbox!",
                "ส่งลิงก์ตั้งรหัสผ่านใหม่ไปที่ {0} แล้ว กรุณาตรวจสอบกล่องจดหมาย",
                email));
        }
        catch (Exception ex)
        {
            Debug.LogError("[GUIControl] Password reset failed: " + ex);
            SetStatus(GameLocalization.T("Reset failed: ", "ส่งอีเมลรีเซ็ตไม่สำเร็จ: ") + FormatAuthError(ex));
        }
        finally
        {
            _busy = false;
        }
    }

    public void OnClickSignOut()
    {
        if (_busy) return;
        GrimoireConfirmModalUI.Show(
            GameLocalization.T("SIGN OUT / SWITCH ACCOUNT", "ออกจากระบบ / สลับบัญชี"),
            GameLocalization.T(
                "Return to the Sign-In screen to switch accounts?",
                "ต้องการออกจากบัญชีปัจจุบันเพื่อกลับไปหน้าล็อกอินหรือไม่?"),
            GameLocalization.T("SIGN OUT", "ออกจากระบบ"),
            GameLocalization.T("CANCEL", "ยกเลิก"),
            ExecuteSignOut,
            isDanger: false);
    }

    private void ExecuteSignOut()
    {
        try
        {
            if (_auth == null) _auth = FirebaseAuth.DefaultInstance;
            if (_auth != null && _auth.CurrentUser != null)
                _auth.SignOut();
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[GUIControl] Firebase SignOut warning: " + ex.Message);
        }

        if (lobbyNetwork != null)
            lobbyNetwork.LeaveLobby();

        CharacterProfileManager.ResetSessionSelection();
        CharacterProfileManager.ClearPendingLobbyProfileSlot();

        if (api == null) api = GoogleAPI.instance;
        if (api != null)
        {
            api.uuid = "";
            api.username = "";
            api.stage = 0;
            api.profileLoaded = false;
        }

        _userInitiatedSignIn = false;
        if (loginPassInput != null) loginPassInput.text = "";
        if (regConfirmPassInput != null) regConfirmPassInput.text = "";
        ShowLoginScreen();
        SetStatus(GameLocalization.T("Signed out. Ready to sign in.", "ออกจากระบบแล้ว พร้อมเข้าสู่ระบบใหม่"));
    }
}

