using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// ศูนย์กลางควบคุมการบล็อกอินพุตเกมเพลย์เมื่อเปิดหน้าต่าง UI (Self-Healing HashSet):
///   - ใช้ HashSet เก็บชื่อผู้บล็อกจริง (Push ชื่อเดิมซ้ำไม่บวกเบิ้ล, Pop ชื่อที่ไม่มีไม่ติดลบ)
///   - ล้าง Blocker อัตโนมัติทุกครั้งที่โหลดฉากใหม่ (SceneManager.sceneLoaded) ป้องกันอาการ Softlock ตอนกลับ Lobby แล้วเข้าเกมใหม่
///   - มี MarkEscapeConsumed() เพื่อกันปุ่ม [Esc] ปิดหน้าต่างชั้นบนแล้วไปเด้งเปิด System Menu ซ้อนในเฟรมเดียวกัน
/// </summary>
public static class GameplayInput
{
    private static readonly HashSet<string> _activeBlockers = new HashSet<string>(System.StringComparer.Ordinal);
    private static int _lastEscapeConsumedFrame = -1;
    private static bool _sceneHookRegistered;

    /// <summary>True while any blocking UI (Inventory, World Map, Shop, Blacksmith, System Menu) is open.</summary>
    public static bool IsBlocked => _activeBlockers.Count > 0;

    /// <summary>จำนวนหน้าต่าง UI ที่กำลังบล็อกอินพุตอยู่ในขณะนี้</summary>
    public static int ActiveBlockerCount => _activeBlockers.Count;

    /// <summary>True หากมี UI ชั้นบนรับปุ่ม [Esc] เพื่อปิดตัวเองไปแล้วในเฟรมนี้</summary>
    public static bool WasEscapeConsumedThisFrame => _lastEscapeConsumedFrame == Time.frameCount;

    public static void MarkEscapeConsumed()
    {
        _lastEscapeConsumedFrame = Time.frameCount;
    }

    public static void PushBlocker(string who)
    {
        EnsureSceneHook();
        string key = string.IsNullOrEmpty(who) ? "UnknownUI" : who;
        if (_activeBlockers.Add(key))
        {
            Debug.Log($"[GameplayInput] Blocker +1 by {key} (total {_activeBlockers.Count}).");
        }
    }

    public static void PopBlocker(string who)
    {
        string key = string.IsNullOrEmpty(who) ? "UnknownUI" : who;
        if (_activeBlockers.Remove(key))
        {
            Debug.Log($"[GameplayInput] Blocker -1 by {key} (total {_activeBlockers.Count}).");
        }
    }

    public static bool HasBlocker(string who)
    {
        return !string.IsNullOrEmpty(who) && _activeBlockers.Contains(who);
    }

    /// <summary>ล้างตัวบล็อกอินพุตทั้งหมด (ใช้ตอนเปลี่ยนฉากหรือกู้คืนเมื่อเน็ตหลุด)</summary>
    public static void ClearAllBlockers(string reason = "Reset")
    {
        if (_activeBlockers.Count > 0)
        {
            Debug.Log($"[GameplayInput] Cleared {_activeBlockers.Count} active blocker(s) ({reason}).");
            _activeBlockers.Clear();
        }
        _lastEscapeConsumedFrame = -1;
    }

    public static string GetActiveBlockersSummary()
    {
        if (_activeBlockers.Count == 0) return "None";
        return string.Join(", ", _activeBlockers);
    }

    private static void EnsureSceneHook()
    {
        if (_sceneHookRegistered) return;
        _sceneHookRegistered = true;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Single)
        {
            ClearAllBlockers($"SceneLoaded:{scene.name}");
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        _activeBlockers.Clear();
        _lastEscapeConsumedFrame = -1;
        if (_sceneHookRegistered)
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            _sceneHookRegistered = false;
        }
    }
}
