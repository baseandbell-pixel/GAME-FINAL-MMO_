using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// เชื่อมกล่อง PARTY [P] บน ExtendedHUD_Canvas เข้ากับผู้เล่นทุกคนในห้องผ่าน PlayerCombat.All แบบเรียลไทม์
/// แสดงชื่อ, เลเวล, หลอดเลือดจริง, ป้ายหัวหน้า [L] และระยะห่างจากตัวเรา (เมตร)
/// </summary>
public class PartyLiveBinder : MonoBehaviour
{
    [Header("Settings")]
    [SerializeField] private float refreshInterval = 0.2f;
    [SerializeField] private bool showLocalPlayerFirst = true;
    [SerializeField] private bool allowToggleWithPKey = true;

    private readonly List<ExtendedHUDController.PartyMemberData> _memberBuffer = new List<ExtendedHUDController.PartyMemberData>(4);
    private float _nextRefreshTime;
    private bool _isHiddenByToggle;

    private void Update()
    {
        if (allowToggleWithPKey && Keyboard.current != null && !GameplayInput.IsBlocked)
        {
            if (Keyboard.current.pKey.wasPressedThisFrame)
            {
                _isHiddenByToggle = !_isHiddenByToggle;
                _nextRefreshTime = 0f;
            }
        }

        if (Time.unscaledTime < _nextRefreshTime) return;
        _nextRefreshTime = Time.unscaledTime + refreshInterval;

        RefreshPartyHud();
    }

    private void RefreshPartyHud()
    {
        var hud = ExtendedHUDController.Instance;
        if (hud == null) return;

        if (_isHiddenByToggle)
        {
            hud.SetPartyMembers(null);
            return;
        }

        _memberBuffer.Clear();

        var local = PlayerCombat.Local;
        bool hasLocal = local != null && local.IsSpawned;
        Vector3 localPos = hasLocal ? local.transform.position : Vector3.zero;

        // 1. ใส่ตัวเราเองไว้บนสุดก่อน (ถ้าเปิด showLocalPlayerFirst)
        if (showLocalPlayerFirst && hasLocal)
        {
            _memberBuffer.Add(BuildMemberData(local, isLocal: true, localPos));
        }

        // 2. ดึงเพื่อนร่วมห้องคนอื่นๆ จาก PlayerCombat.All (สูงสุดรวม 4 คน)
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            if (_memberBuffer.Count >= 4) break;

            var p = PlayerCombat.All[i];
            if (p == null || !p.IsSpawned) continue;
            if (showLocalPlayerFirst && p == local) continue;

            _memberBuffer.Add(BuildMemberData(p, isLocal: p == local, localPos));
        }

        hud.SetPartyMembers(_memberBuffer);
    }

    private static ExtendedHUDController.PartyMemberData BuildMemberData(PlayerCombat p, bool isLocal, Vector3 localPos)
    {
        string displayName = ResolvePlayerName(p, isLocal);
        string distTag;
        if (isLocal)
        {
            distTag = "You";
        }
        else
        {
            Vector3 diff = p.transform.position - localPos;
            diff.y = 0f;
            distTag = $"{diff.magnitude:0}m";
        }

        bool isLeader = p.Runner != null && p.Runner.IsRunning && p.Object != null && p.Object.IsValid
            ? (isLocal ? p.Runner.IsSharedModeMasterClient : false)
            : isLocal;

        return new ExtendedHUDController.PartyMemberData
        {
            isLeader = isLeader,
            level = Mathf.Max(1, p.NetworkLevel),
            name = displayName,
            distanceTag = distTag,
            currentHp = Mathf.Max(0, p.NetworkHealth),
            maxHp = Mathf.Max(1, p.MaxHealth)
        };
    }

    private static string ResolvePlayerName(PlayerCombat p, bool isLocal)
    {
        var cap = p.GetComponent<PlayerCapsule>();
        if (cap != null && !string.IsNullOrEmpty(cap.Nick.Value))
            return cap.Nick.Value;

        if (p.Object != null && p.Object.IsValid && p.Object.InputAuthority.PlayerId > 0)
            return $"Player {p.Object.InputAuthority.PlayerId}";

        return isLocal ? "Player" : "Teammate";
    }
}