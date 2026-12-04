using UnityEngine;
using UnityEngine.SceneManagement;

public enum BgmZoneKind
{
    None = 0,
    Lobby = 1,
    TownSafeZone = 2,
    OpenField = 3,
    BossArena = 4
}

/// <summary>
/// ตัวสลับเพลงพื้นหลัง (BGM) อัตโนมัติตามโซนที่ผู้เล่นอยู่ (ติดอยู่บน AudioSystem_Hub.prefab):
///   - Lobby -> library.bgmLobby
///   - Safe Zone (Town) -> library.bgmTown
///   - Boss Arena / กำลังสู้บอส -> library.bgmBoss
///   - นอกเมือง (Open Field / Camps) -> library.bgmField
/// ตรวจเฉพาะทุก 0.5 วินาที (Zero-GC), เชื่อมเข้ากับแถบ BGM Volume × Master Volume อัตโนมัติ, และเงียบสะอาดถ้ายังไม่ได้ใส่ไฟล์เพลง
/// </summary>
[DisallowMultipleComponent]
public sealed class ZoneBgmController : MonoBehaviour
{
    [Header("Zone BGM Settings")]
    [Min(0.2f)] [SerializeField] private float checkIntervalSeconds = 0.5f;
    [Min(0.1f)] [SerializeField] private float crossfadeSeconds = 1.2f;

    public BgmZoneKind CurrentZone { get; private set; } = BgmZoneKind.None;

    private float _nextCheckTime;

    private void Update()
    {
        if (Time.unscaledTime < _nextCheckTime) return;
        _nextCheckTime = Time.unscaledTime + checkIntervalSeconds;

        BgmZoneKind resolved = ResolveCurrentZone();
        if (resolved == CurrentZone) return;

        CurrentZone = resolved;
        ApplyZoneBgm(resolved);
    }

    public BgmZoneKind ResolveCurrentZone()
    {
        string sceneName = SceneManager.GetActiveScene().name;
        if (string.IsNullOrEmpty(sceneName) || sceneName.StartsWith("Lobby", System.StringComparison.OrdinalIgnoreCase))
            return BgmZoneKind.Lobby;

        if ((BossHudUI.Instance != null && BossHudUI.Instance.IsVisible) ||
            (SandboxWorldSpawner.Instance != null && SandboxWorldSpawner.Instance.IsLocalPlayerInBossArena))
            return BgmZoneKind.BossArena;

        if (SafeZone.Instance != null && SafeZone.Instance.IsLocalPlayerInside)
            return BgmZoneKind.TownSafeZone;

        return BgmZoneKind.OpenField;
    }

    private void ApplyZoneBgm(BgmZoneKind zone)
    {
        var mgr = GameAudioManager.Instance;
        if (mgr == null) return;

        AudioClip libClip = mgr.Library != null
            ? zone switch
            {
                BgmZoneKind.Lobby => mgr.Library.bgmLobby,
                BgmZoneKind.TownSafeZone => mgr.Library.bgmTown,
                BgmZoneKind.BossArena => mgr.Library.bgmBoss,
                BgmZoneKind.OpenField => mgr.Library.bgmField,
                _ => null
            }
            : null;

        AudioClip target = libClip != null ? libClip : GameAudioManager.GetSharedMenuBgm();
        if (target != null)
        {
            GameAudioManager.CrossfadeBgm(target, crossfadeSeconds);
        }
    }
}
