using Fusion;
using UnityEngine;

/// <summary>
/// Put one of these in the map scene. As soon as the runner is ready it spawns
/// the local player's character (shared mode: each client spawns and owns its own)
/// and points the camera at it.
/// </summary>
public class GameSceneController : MonoBehaviour
{
    [Header("Playable Character Prefabs (Roster)")]
    [Tooltip("Prefab ของตัวละคร Aurelia (GreatSword Vanguard — Greek9.prefab)")]
    public NetworkObject aureliaPrefab;
    [Tooltip("Prefab ของตัวละคร Elara (Arcane Mage — Elf6.prefab)")]
    public NetworkObject elaraPrefab;

    [Header("Pre-Spawn Profile Selection")]
    [Tooltip("บังคับแสดง Popup เลือก Profile/ตัวละครก่อนเกิด (ป้องกันเปลี่ยนตัวไปๆมาๆ ในเกม)")]
    public bool requireProfileSelectionBeforeSpawn = true;
    [Tooltip("อ้างอิงหน้า Popup เลือก Profile ในฉาก (ปล่อยว่างได้ จะค้นหาอัตโนมัติ)")]
    public CharacterSelectPopupUI characterSelectPopup;

    [Header("Legacy Fallback Prefab")]
    [Tooltip("Prefab สำรองกรณีไม่ได้ใส่ใน Roster ด้านบน")]
    public NetworkObject characterPrefab;
    [Tooltip("ของเดิมเพื่อน (เผื่อฉากเก่าใช้)")]
    public PlayerCapsule playerCapsulePrefab;

    [Header("Spawn")]
    [Tooltip("Optional. One empty transform per seat; leave empty to spawn on a small circle.")]
    public Transform[] spawnPoints;
    public float fallbackSpawnRadius = 3f;

    [Header("Camera")]
    public SoulsCamera soulsCamera;
    public PlayerFollowCamera followCamera;

    NetworkRunner _runner;
    bool _spawnRequested;
    bool _popupRequested;
    float _nextSpawnAttempt;
    float _nextRunnerFindAt;

    void Update()
    {
        var activeLobbyRunner = LobbyNetwork.Instance != null ? LobbyNetwork.Instance.Runner : null;
        if (_runner != null && (!_runner.IsRunning || (activeLobbyRunner != null && activeLobbyRunner != _runner)))
        {
            _runner = null;
            if (PlayerCombat.Local == null) _spawnRequested = false;
        }

        if (_runner == null)
        {
            _runner = LobbyNetwork.Instance != null ? LobbyNetwork.Instance.Runner : null;
            if (_runner == null && Time.unscaledTime >= _nextRunnerFindAt)
            {
                _nextRunnerFindAt = Time.unscaledTime + 0.5f;
                _runner = FindAnyObjectByType<NetworkRunner>();
            }
        }

        if (_runner == null || !_runner.IsRunning) return;

        if (!_spawnRequested)
        {
            if (requireProfileSelectionBeforeSpawn && !CharacterProfileManager.HasSelectedProfileForSession)
            {
                EnsurePreSpawnPopupOpen();
                return;
            }
            TrySpawnLocalPlayer();
        }

        // ผูก SoulsCamera เข้ากับตัวละคร Local ทันทีที่ Spawn เสร็จ
        if (soulsCamera != null && soulsCamera.target == null && NetworkCharacter.Local != null)
        {
            BindSoulsCamera(NetworkCharacter.Local.transform);
        }

        // รองรับระบบ Action Camera
        if (followCamera != null && followCamera.target == null && PlayerCapsule.Local != null)
        {
            followCamera.target = PlayerCapsule.Local.transform;
        }
    }

    void EnsurePreSpawnPopupOpen()
    {
        if (LobbyNetwork.Instance != null || CharacterProfileManager.HasAnyCreatedProfile())
        {
            int chosenSlot = CharacterProfileManager.PendingLobbyProfileSlot >= 0
                ? CharacterProfileManager.PendingLobbyProfileSlot
                : CharacterProfileManager.EnsureActiveOrDefaultProfileSlot();

            if (CharacterProfileManager.TryConfirmProfileForSession(chosenSlot, out _))
            {
                GrimoireLoadingScreenUI.Show(
                    GameLocalization.T("ENTERING THE REALM", "กำลังเข้าสู่โลกแห่งการผจญภัย"),
                    GameLocalization.T("Preparing character & world resources...", "กำลังเตรียมตัวละครและโหลดทรัพยากรแผนที่..."),
                    autoHideOnSceneLoad: false, maxTimeoutSec: 12f);
                return;
            }
        }

        if (characterSelectPopup == null)
            characterSelectPopup = CharacterSelectPopupUI.Instance ?? FindAnyObjectByType<CharacterSelectPopupUI>(FindObjectsInactive.Include);

        if (characterSelectPopup == null)
        {
            // กรณีฉากทดสอบเก่าไม่มี Popup ให้ใช้ Profile Slot 0 สำรองโดยไม่ค้างหน้าจอ
            if (!_popupRequested)
            {
                _popupRequested = true;
                Debug.LogWarning("[GameSceneController] CharacterSelectPopupUI not found in scene — falling back to default character prefab.");
                TrySpawnLocalPlayer();
            }
            return;
        }

        if (!characterSelectPopup.IsOpen && !_popupRequested)
        {
            _popupRequested = true;
            characterSelectPopup.OpenForPreSpawn();
        }
    }

    NetworkObject ResolveSelectedCharacterPrefab()
    {
        CharacterIdentityId chosen = CharacterProfileManager.HasSelectedProfileForSession
            ? CharacterProfileManager.ActiveCharacterId
            : CharacterIdentityId.Aurelia;

        if (chosen == CharacterIdentityId.Elara && elaraPrefab != null)
            return elaraPrefab;
        if (chosen == CharacterIdentityId.Aurelia && aureliaPrefab != null)
            return aureliaPrefab;

        return aureliaPrefab != null ? aureliaPrefab : (characterPrefab != null ? characterPrefab : elaraPrefab);
    }

    void TrySpawnLocalPlayer()
    {
        NetworkObject prefabToSpawn = ResolveSelectedCharacterPrefab();
        if (prefabToSpawn == null && playerCapsulePrefab == null)
        {
            Debug.LogError("[GameSceneController] No character prefab is assigned.");
            _spawnRequested = true;
            return;
        }

        if (Time.time < _nextSpawnAttempt) return;

        int seat = _runner.LocalPlayer.PlayerId;
        Vector3 spawnPos = GetSpawnPosition(seat);
        Quaternion spawnRot = GetSpawnRotation(seat);

        try
        {
            if (prefabToSpawn != null)
            {
                var spawnedObj = _runner.Spawn(prefabToSpawn, spawnPos, spawnRot, _runner.LocalPlayer);
                _spawnRequested = true;
                GrimoireLoadingScreenUI.Hide(0.30f);
                Debug.Log($"[GameSceneController] Spawned '{prefabToSpawn.name}' (Profile Slot {CharacterProfileManager.ActiveProfileSlot + 1}, Hero={CharacterProfileManager.ActiveCharacterId}).");

                if (soulsCamera != null && spawnedObj != null)
                {
                    BindSoulsCamera(spawnedObj.transform);
                }
                if (followCamera != null && spawnedObj != null)
                {
                    followCamera.target = spawnedObj.transform;
                }
            }
            else
            {
                var capsule = _runner.Spawn(playerCapsulePrefab, spawnPos, spawnRot, _runner.LocalPlayer);
                _spawnRequested = true;
                GrimoireLoadingScreenUI.Hide(0.30f);

                if (followCamera != null && capsule != null)
                {
                    followCamera.target = capsule.transform;
                }
            }
        }
        catch (NetworkObjectSpawnException e)
        {
            _nextSpawnAttempt = Time.time + 0.25f;
            Debug.LogWarning($"[GameSceneController] Spawn not ready yet, retrying: {e.Message}");
        }
    }

    void BindSoulsCamera(Transform targetTransform)
    {
        if (soulsCamera == null || targetTransform == null) return;

        soulsCamera.target = targetTransform;
        var lockSys = targetTransform.GetComponent<LockOnSystem>();
        if (lockSys != null)
        {
            soulsCamera.lockSys = lockSys;
        }
    }

    Vector3 GetSpawnPosition(int seat)
    {
        if (spawnPoints != null && spawnPoints.Length > 0)
        {
            int absSeat = Mathf.Abs(seat);
            var t = spawnPoints[absSeat % spawnPoints.Length];
            if (t != null)
            {
                int ring = absSeat / spawnPoints.Length;
                if (ring <= 0) return t.position;
                float ringAngle = absSeat * 137.5f * Mathf.Deg2Rad;
                float dist = 1.45f * ring;
                return t.position + new Vector3(Mathf.Cos(ringAngle) * dist, 0f, Mathf.Sin(ringAngle) * dist);
            }
        }

        float angle = (Mathf.Abs(seat) % LobbyNetwork.MaxPlayers) * (360f / LobbyNetwork.MaxPlayers) * Mathf.Deg2Rad;
        return new Vector3(Mathf.Cos(angle) * fallbackSpawnRadius, 1f, Mathf.Sin(angle) * fallbackSpawnRadius);
    }

    Quaternion GetSpawnRotation(int seat)
    {
        if (spawnPoints != null && spawnPoints.Length > 0)
        {
            var t = spawnPoints[Mathf.Abs(seat) % spawnPoints.Length];
            if (t != null) return t.rotation;
        }
        return Quaternion.identity;
    }
}