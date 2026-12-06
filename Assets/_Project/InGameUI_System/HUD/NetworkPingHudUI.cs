using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// ป้ายแสดงค่า Ping และความเสถียรอินเทอร์เน็ตแบบเรียลไทม์สไตล์ Dark-Fantasy Grimoire:
///   - ดึงค่า RTT จริงจาก Photon Fusion 2 (Runner.GetPlayerRtt) อัปเดตทุก 0.8 วินาที (Zero-GC)
///   - แสดงจุดสีสัญญาณ: เขียว (&lt;60ms ดีมาก), เหลืองอำพัน (60–140ms ปานกลาง), แดง (&gt;140ms กระตุก)
///   - แสดงเฉพาะตอนเชื่อมต่อห้อง Lobby หรืออยู่ในโลกเกม และปิด/เปิดได้จากหน้า Settings
/// </summary>
[DisallowMultipleComponent]
public sealed class NetworkPingHudUI : MonoBehaviour
{
    public static NetworkPingHudUI Instance { get; private set; }

    private GameObject _pillRoot;
    private Image _dotImg;
    private Text _pingText;
    private float _nextSampleAt;
    private int _lastMs = int.MinValue;
    private bool _lastConnected;

    private static readonly Color GoodCol = new Color(0.32f, 0.90f, 0.56f, 1f);
    private static readonly Color WarnCol = new Color(0.98f, 0.78f, 0.30f, 1f);
    private static readonly Color BadCol = new Color(0.96f, 0.34f, 0.30f, 1f);
    private static readonly Color OfflineCol = new Color(0.70f, 0.66f, 0.58f, 0.85f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null) return;
        var existing = FindAnyObjectByType<NetworkPingHudUI>();
        if (existing != null)
        {
            Instance = existing;
            return;
        }
        var go = new GameObject("[NetworkPingHudUI]");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<NetworkPingHudUI>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        GameUserSettings.EnsureLoaded();
        BuildUi();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (_pillRoot == null) return;

        bool shouldShow = ShouldBeVisible(out bool inGameplay);
        if (_pillRoot.activeSelf != shouldShow)
        {
            _pillRoot.SetActive(shouldShow);
            if (shouldShow) _nextSampleAt = 0f;
        }
        if (!shouldShow) return;

        // ปรับตำแหน่งไม่ให้ทับ Left Rail (96px) ในห้อง Lobby และไม่ทับแถบ FPS (x=18..286, y=18..44) ในฉากเกม
        var prt = (RectTransform)_pillRoot.transform;
        bool fpsVisible = inGameplay && MultiplayerPerformanceManager.ShowFpsCounter;
        Vector2 desiredPos = inGameplay
            ? (fpsVisible ? new Vector2(294f, 18f) : new Vector2(18f, 18f))
            : new Vector2(114f, 96f);
        if ((prt.anchoredPosition - desiredPos).sqrMagnitude > 1f)
            prt.anchoredPosition = desiredPos;

        if (Time.unscaledTime < _nextSampleAt) return;
        _nextSampleAt = Time.unscaledTime + 0.8f;

        RefreshPingSample();
    }

    private static bool ShouldBeVisible(out bool inGameplay)
    {
        inGameplay = false;
        if (!GameUserSettings.ShowNetworkPing) return false;
        if (GrimoireLoadingScreenUI.IsVisible) return false;

        string scene = SceneManager.GetActiveScene().name;
        inGameplay = !string.IsNullOrEmpty(scene) && !scene.StartsWith("Lobby", System.StringComparison.OrdinalIgnoreCase);
        if (inGameplay)
        {
            return PlayerCombat.Local != null && PlayerCombat.Local.IsSpawned;
        }

        // ในฉาก Lobby แสดงเฉพาะตอนเข้าห้องปาร์ตี้แล้ว (ไม่เกะกะหน้า Login / Main Menu)
        var net = LobbyNetwork.Instance;
        return net != null && net.CurrentState == LobbyNetwork.State.InLobby;
    }

    private void RefreshPingSample()
    {
        var net = LobbyNetwork.Instance;
        var runner = net != null ? net.Runner : null;
        bool connected = runner != null && runner.IsRunning && runner.LocalPlayer.IsRealPlayer;

        int ms = -1;
        if (connected)
        {
            double rttSec = runner.GetPlayerRtt(runner.LocalPlayer);
            ms = rttSec > 0.0 ? Mathf.Clamp(Mathf.RoundToInt((float)(rttSec * 1000.0)), 1, 999) : 0;
        }

        if (ms == _lastMs && connected == _lastConnected) return;
        _lastMs = ms;
        _lastConnected = connected;

        if (!connected)
        {
            if (_dotImg != null) _dotImg.enabled = false;
            if (_pingText != null)
            {
                _pingText.text = GameLocalization.T("● LOCAL", "● โลคอล");
                _pingText.color = OfflineCol;
            }
            return;
        }

        Color col = ms <= 60 ? GoodCol : (ms <= 140 ? WarnCol : BadCol);
        if (_dotImg != null) _dotImg.enabled = false;
        if (_pingText != null)
        {
            _pingText.text = ms > 0 ? $"● {ms} ms" : "● <1 ms";
            _pingText.color = col;
        }
    }

    private void BuildUi()
    {
        var canvasGo = new GameObject("NetworkPingCanvas");
        canvasGo.transform.SetParent(transform, false);
        UITheme.ConfigureCanvas(canvasGo, UISortOrder.Minimap + 2, addRaycaster: false);

        var pill = new GameObject("PingFontContainer", typeof(RectTransform));
        pill.transform.SetParent(canvasGo.transform, false);
        _pillRoot = pill;

        var prt = (RectTransform)pill.transform;
        prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0f, 0f);
        prt.anchoredPosition = new Vector2(18f, 92f);
        prt.sizeDelta = new Vector2(116f, 24f);

        // แสดงเฉพาะฟอนต์ Ping แบบคมชัด ไม่มีกรอบพื้นหลัง UI
        var txtGo = new GameObject("PingValue", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        txtGo.transform.SetParent(prt, false);
        _pingText = txtGo.GetComponent<Text>();
        _pingText.font = UITheme.GetFont();
        _pingText.fontSize = 14;
        _pingText.fontStyle = FontStyle.Bold;
        _pingText.alignment = TextAnchor.MiddleLeft;
        _pingText.color = GoodCol;
        _pingText.text = "● -- ms";
        _pingText.raycastTarget = false;
        UITheme.AddOutline(txtGo);
        var sh = txtGo.AddComponent<Shadow>();
        sh.effectColor = new Color(0f, 0f, 0f, 0.90f);
        sh.effectDistance = new Vector2(1.5f, -1.5f);
        var trt = _pingText.rectTransform;
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = Vector2.zero;
        trt.offsetMax = Vector2.zero;

        pill.SetActive(false);
    }
}
