using Fusion;
using UnityEngine;

/// <summary>
/// เชื่อมกล่อง WORLD CHAT บน ExtendedHUD_Canvas เข้ากับ Photon Fusion 2 (Shared Mode)
/// ใช้ Static RPC ส่งข้อความข้ามเครื่องถึงผู้เล่นทุกคน พร้อมดึงชื่อจริงจาก PlayerCapsule
/// </summary>
public class WorldChatLiveBinder : MonoBehaviour
{
    private static readonly Color ColWorldChannel = new Color32(244, 208, 108, 255);
    private static readonly Color ColSystemChannel = new Color32(110, 231, 183, 255);

    private ExtendedHUDController _subscribedHud;

    private void OnEnable()
    {
        TrySubscribe();
    }

    private void Update()
    {
        if (_subscribedHud == null)
            TrySubscribe();
    }

    private void OnDisable()
    {
        if (_subscribedHud != null)
        {
            _subscribedHud.OnWorldChatSubmitted -= HandleLocalChatSubmitted;
            _subscribedHud = null;
        }
    }

    private void TrySubscribe()
    {
        var hud = ExtendedHUDController.Instance;
        if (hud == null || hud == _subscribedHud) return;

        _subscribedHud = hud;
        _subscribedHud.OnWorldChatSubmitted -= HandleLocalChatSubmitted;
        _subscribedHud.OnWorldChatSubmitted += HandleLocalChatSubmitted;
    }

    private void HandleLocalChatSubmitted(string rawMessage)
    {
        if (string.IsNullOrWhiteSpace(rawMessage)) return;

        string senderName = ResolveLocalPlayerName();
        NetworkRunner runner = ResolveActiveRunner();

        // กรณีเชื่อมต่อ Photon Fusion อยู่ -> กระจายข้อความไปยังทุกเครื่องในห้องผ่าน Static RPC
        if (runner != null && runner.IsRunning)
        {
            RPC_BroadcastWorldChat(runner, senderName, rawMessage);
        }
        else
        {
            // กรณีเทสออฟไลน์ยังไม่ได้เข้าห้อง -> แสดงผลในเครื่องตัวเองทันที
            ExtendedHUDController.Instance?.AddChatMessage("World", senderName, rawMessage, ColWorldChannel);
        }
    }

    [Rpc]
    public static void RPC_BroadcastWorldChat(NetworkRunner runner, NetworkString<_32> senderName, NetworkString<_128> message, RpcInfo info = default)
    {
        var hud = ExtendedHUDController.Instance;
        if (hud == null) return;

        string sender = senderName.ToString();
        string text = message.ToString();
        if (string.IsNullOrEmpty(text)) return;

        hud.AddChatMessage("World", string.IsNullOrEmpty(sender) ? "Player" : sender, text, ColWorldChannel);
    }

    private static NetworkRunner ResolveActiveRunner()
    {
        if (PlayerCombat.Local != null && PlayerCombat.Local.Runner != null && PlayerCombat.Local.Runner.IsRunning)
            return PlayerCombat.Local.Runner;

        return FindAnyObjectByType<NetworkRunner>();
    }

    private static string ResolveLocalPlayerName()
    {
        var local = PlayerCombat.Local;
        if (local != null && local.IsSpawned)
        {
            var cap = local.GetComponent<PlayerCapsule>();
            if (cap != null && !string.IsNullOrEmpty(cap.Nick.Value))
                return cap.Nick.Value;

            if (local.Object != null && local.Object.IsValid && local.Object.InputAuthority.PlayerId > 0)
                return $"Player {local.Object.InputAuthority.PlayerId}";
        }
        return "Player";
    }
}