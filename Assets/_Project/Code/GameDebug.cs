using System.Diagnostics;
using UnityEngine;

/// <summary>
/// ตัวช่วย Debug Logging แบบ Conditional (ทำงานเฉพาะใน Unity Editor และ Development Build)
/// ใน Release Build คอมไพเลอร์จะตัดคำสั่งทิ้งทั้งหมดตั้งแต่ต้นทาง (0 CPU, 0 GC Allocation, 0 Disk I/O)
/// </summary>
public static class GameDebug
{
    [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
    public static void Log(string message)
    {
        UnityEngine.Debug.Log(message);
    }

    [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
    public static void LogWarning(string message)
    {
        UnityEngine.Debug.LogWarning(message);
    }
}
