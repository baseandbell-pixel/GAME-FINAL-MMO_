using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// ระบบ 3D World Ping สำหรับ Co-op (ต่อยอด 2):
/// - สร้างเสาแสง + วงแหวนกระเพื่อม + ป้ายลอย 3 มิติในโลกจริง (อายุ 10 วินาที)
/// - เล่นเสียง 3D Spatial Audio ณ จุดที่ปิง
/// - เชื่อมกับ MapManager / MinimapUI และ DirectionalMarkerUI เพื่อแสดงหมุดและลูกศรชี้ขอบจอ
/// - กดปุ่มกลางเมาส์ (Middle-Click) เพื่อปักหมุดพิกัดยุทธวิธีในฉากได้ทันที หรือส่งผ่าน [T] Quick Ping
/// </summary>
public class CoopWorldPingSystem : MonoBehaviour
{
    public struct WorldPingEntry
    {
        public int id;
        public int senderPlayerId;
        public string senderName;
        public byte pingKind; // 0=Help, 1=Boss, 2=Revive, 3=Follow, 4=Marker
        public Vector3 worldPos;
        public float createdAt;
        public float expiresAt;
        public GameObject visualRoot;
        public Transform ringTransform;
        public Transform beamTransform;
    }

    public static CoopWorldPingSystem Instance { get; private set; }
    public static readonly List<WorldPingEntry> ActivePings = new();

    private const float PingLifetimeSeconds = 10f;
    private const float LocalPingCooldown = 1.5f;
    private const float WorldStateSyncInterval = 5.0f;

    private static int s_nextId = 1;
    private static Material s_beamMat;
    private static Material s_ringMat;
    private static Mesh s_cylinderMesh;
    private static MaterialPropertyBlock s_propBlock;
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    private float _nextLocalPingAt;
    private float _nextWorldStateSyncAt;
    private bool _requestedInitialSync;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null) return;
        var go = new GameObject("CoopWorldPingSystem");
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
        ClearAllPings();
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        UpdateActivePingVisuals();
        TickMiddleClickTacticalPing();
        TickCoopWorldStateSync();
    }

    private void TickMiddleClickTacticalPing()
    {
        if (GameplayInput.IsBlocked) return;
        var mouse = Mouse.current;
        if (mouse == null || !mouse.middleButton.wasPressedThisFrame) return;

        var local = PlayerCombat.Local;
        if (local == null || !local.IsSpawned) return;
        if (Time.unscaledTime < _nextLocalPingAt) return;

        Camera cam = MultiplayerPerformanceManager.CachedMainCamera;
        if (cam == null) cam = Camera.main;
        if (cam == null) return;

        Vector3 targetPos = local.transform.position + local.transform.forward * 6f;
        Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
        RaycastHit[] hits = Physics.RaycastAll(ray, 120f, ~0, QueryTriggerInteraction.Ignore);
        float bestDist = float.MaxValue;
        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i].collider == null || hits[i].collider.transform.IsChildOf(local.transform)) continue;
            if (hits[i].distance < bestDist)
            {
                bestDist = hits[i].distance;
                targetPos = hits[i].point;
            }
        }

        SendWorldPing(targetPos, 4);
    }

    public void SendWorldPing(Vector3 worldPos, byte pingKind)
    {
        var local = PlayerCombat.Local;
        if (local == null || !local.IsSpawned) return;
        if (Time.unscaledTime < _nextLocalPingAt) return;
        _nextLocalPingAt = Time.unscaledTime + LocalPingCooldown;

        string sender = PartyManager.GetDisplayName(local);
        if (local.Runner != null && local.Runner.IsRunning)
        {
            local.RPC_BroadcastWorldPing(worldPos, pingKind, sender);
        }
        else
        {
            SpawnOrReplacePing(local.Object != null ? local.Object.InputAuthority.PlayerId : 0, sender, worldPos, pingKind);
        }
    }

    public void SpawnOrReplacePing(int senderPlayerId, string senderName, Vector3 worldPos, byte pingKind)
    {
        // จำกัด 1 ปิงล่าสุดต่อ 1 ผู้เล่นเพื่อไม่ให้รกฉาก
        for (int i = ActivePings.Count - 1; i >= 0; i--)
        {
            if (ActivePings[i].senderPlayerId == senderPlayerId)
            {
                if (ActivePings[i].visualRoot != null)
                    Destroy(ActivePings[i].visualRoot);
                ActivePings.RemoveAt(i);
            }
        }

        Color col = GetPingColor(pingKind);
        GameObject root = BuildPingVisual(worldPos, col, out Transform ringTr, out Transform beamTr);

        ActivePings.Add(new WorldPingEntry
        {
            id = s_nextId++,
            senderPlayerId = senderPlayerId,
            senderName = string.IsNullOrEmpty(senderName) ? "Player" : senderName,
            pingKind = pingKind,
            worldPos = worldPos,
            createdAt = Time.unscaledTime,
            expiresAt = Time.unscaledTime + PingLifetimeSeconds,
            visualRoot = root,
            ringTransform = ringTr,
            beamTransform = beamTr
        });

        GameAudioManager.PlayAtPoint(GameSfxCue.UiClick, worldPos, 0.95f);

        if (pingKind == 4)
        {
            PlayerStatusHud.Instance?.ShowToast(
                GameLocalization.Tf("{0} pinged a tactical location!", "{0} ปักหมุดตำแหน่งยุทธวิธี!", senderName),
                col, 2.2f);
        }
    }

    public static Color GetPingColor(byte pingKind)
    {
        return pingKind switch
        {
            0 => new Color(1.00f, 0.44f, 0.28f, 1f), // Help
            1 => new Color(0.95f, 0.26f, 0.36f, 1f), // Boss
            2 => new Color(0.32f, 0.95f, 0.62f, 1f), // Revive
            3 => new Color(0.34f, 0.86f, 1.00f, 1f), // Follow
            _ => new Color(1.00f, 0.84f, 0.26f, 1f)  // Tactical Marker
        };
    }

    public static string GetPingLabel(byte pingKind)
    {
        return pingKind switch
        {
            0 => GameLocalization.T("HELP", "ช่วยด้วย"),
            1 => GameLocalization.T("BOSS", "บอส"),
            2 => GameLocalization.T("REVIVE", "ชุบที"),
            3 => GameLocalization.T("FOLLOW", "ตามมา"),
            _ => GameLocalization.T("PING", "หมุด")
        };
    }

    private void UpdateActivePingVisuals()
    {
        float now = Time.unscaledTime;
        for (int i = ActivePings.Count - 1; i >= 0; i--)
        {
            var p = ActivePings[i];
            if (now >= p.expiresAt)
            {
                if (p.visualRoot != null) Destroy(p.visualRoot);
                ActivePings.RemoveAt(i);
                continue;
            }

            float age = now - p.createdAt;
            float remainFrac = Mathf.Clamp01((p.expiresAt - now) / PingLifetimeSeconds);
            if (p.ringTransform != null)
            {
                float pulse = 1.2f + Mathf.PingPong(age * 3.2f, 1.4f);
                p.ringTransform.localScale = new Vector3(pulse, 0.08f, pulse);
            }
            if (p.beamTransform != null)
            {
                float w = (0.28f + 0.08f * Mathf.Sin(age * 7f)) * Mathf.Lerp(0.35f, 1f, remainFrac);
                p.beamTransform.localScale = new Vector3(w, 8.5f, w);
            }
        }
    }

    private void ClearAllPings()
    {
        for (int i = 0; i < ActivePings.Count; i++)
        {
            if (ActivePings[i].visualRoot != null)
                Destroy(ActivePings[i].visualRoot);
        }
        ActivePings.Clear();
    }

    private static GameObject BuildPingVisual(Vector3 pos, Color color, out Transform ringTr, out Transform beamTr)
    {
        EnsureSharedResources();
        var root = new GameObject("CoopWorldPingVisual");
        root.transform.position = pos;

        // เสาแสงแนวตั้ง
        var beamGo = new GameObject("Beam");
        beamGo.transform.SetParent(root.transform, false);
        beamGo.transform.localPosition = new Vector3(0f, 8.5f, 0f);
        beamGo.transform.localScale = new Vector3(0.32f, 8.5f, 0.32f);
        var beamMf = beamGo.AddComponent<MeshFilter>();
        beamMf.sharedMesh = s_cylinderMesh;
        var beamMr = beamGo.AddComponent<MeshRenderer>();
        beamMr.sharedMaterial = s_beamMat;
        s_propBlock.Clear();
        Color beamCol = new Color(color.r, color.g, color.b, 0.55f);
        s_propBlock.SetColor(BaseColorId, beamCol);
        s_propBlock.SetColor(ColorId, beamCol);
        beamMr.SetPropertyBlock(s_propBlock);
        beamMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        beamMr.receiveShadows = false;
        beamTr = beamGo.transform;

        // วงแหวนบนพื้น
        var ringGo = new GameObject("Ring");
        ringGo.transform.SetParent(root.transform, false);
        ringGo.transform.localPosition = new Vector3(0f, 0.12f, 0f);
        ringGo.transform.localScale = new Vector3(1.8f, 0.08f, 1.8f);
        var ringMf = ringGo.AddComponent<MeshFilter>();
        ringMf.sharedMesh = s_cylinderMesh;
        var ringMr = ringGo.AddComponent<MeshRenderer>();
        ringMr.sharedMaterial = s_ringMat;
        s_propBlock.Clear();
        Color ringCol = new Color(color.r, color.g, color.b, 0.78f);
        s_propBlock.SetColor(BaseColorId, ringCol);
        s_propBlock.SetColor(ColorId, ringCol);
        ringMr.SetPropertyBlock(s_propBlock);
        ringMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ringMr.receiveShadows = false;
        ringTr = ringGo.transform;

        return root;
    }

    private static void EnsureSharedResources()
    {
        if (s_propBlock == null) s_propBlock = new MaterialPropertyBlock();
        if (s_cylinderMesh == null)
        {
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            s_cylinderMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmp);
        }
        if (s_beamMat == null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            s_beamMat = new Material(sh);
            s_beamMat.SetFloat("_Surface", 1f);
            s_beamMat.SetFloat("_Blend", 0f);
            s_beamMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            s_beamMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            s_beamMat.SetInt("_ZWrite", 0);
            s_beamMat.renderQueue = 3100;
        }
        if (s_ringMat == null)
        {
            s_ringMat = new Material(s_beamMat);
        }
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
