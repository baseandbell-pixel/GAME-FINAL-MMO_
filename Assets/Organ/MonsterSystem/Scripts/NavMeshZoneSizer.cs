using UnityEngine;

/// <summary>
/// Lightweight zero-Update-cost Inspector &amp; Scene-View resize controller for NavMeshZones and individual NavMeshSurface zones.
/// Lets designers visually drag width/depth/height handles in Scene View or slide values in Inspector and 1-click Bake!
/// </summary>
[DisallowMultipleComponent]
public class NavMeshZoneSizer : MonoBehaviour
{
    [Tooltip("ล็อกขนาดที่ปรับเองไว้ ไม่ให้สคริปต์ Builder รีเซ็ตกลับเป็นค่าเริ่มต้น")]
    public bool lockCustomSize = true;

    [Tooltip("ลิงก์ความกว้าง (X) และความยาว (Z) ให้ขยายเท่ากันเป็นสี่เหลี่ยมจัตุรัส")]
    public bool linkWidthAndDepth = true;

    [Tooltip("Bake NavMesh ให้อัตโนมัติทันทีหลังปล่อยเมาส์จากการลากขยายใน Scene View")]
    public bool autoBakeOnHandleRelease = false;

    [Tooltip("ขนาดปัจจุบันที่บันทึกไว้ (เมตร: กว้าง X, สูง Y, ยาว Z)")]
    public Vector3 savedVolumeSize = new Vector3(90f, 28f, 90f);

    [Tooltip("โซนมอนสเตอร์ (MonsterSpawnZone) ที่ผูกกับ NavMesh นี้ — ใช้ซิงก์ตำแหน่งและ Bake ใหม่ในคลิกเดียว")]
    public MonsterSpawnZone linkedZone;
}
