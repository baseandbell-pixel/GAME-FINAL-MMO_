using System.Collections.Generic;
using Fusion;
using UnityEngine;

/// <summary>
/// Circular Town Training &amp; PvP Sparring Arena (inside 2D_South_Training_Arena_And_Tavern).
/// Carves a combat-allowed pocket inside SafeZone so players can freely draw weapons, test ALL combos &amp; skills
/// on networked Blink DummyTarget practice dummies, and even spar 1v1 PvP when both players flag PvP ON!
/// </summary>
[DisallowMultipleComponent]
public class TrainingArenaZone : MonoBehaviour
{
    public static readonly List<TrainingArenaZone> All = new List<TrainingArenaZone>();

    [Header("Training Ring Bounds")]
    [Min(4f)] [SerializeField] private float arenaRadius = 15.5f;

    [Header("Practice Dummy Spawner (Networked Blink DummyTarget)")]
    [SerializeField] private EnemyNPC dummyPrefab = null;
    [SerializeField] private Vector3[] localDummyPositions =
    {
        new Vector3(0f, 0f, 0f),
        new Vector3(-5.2f, 0f, 4.4f),
        new Vector3(5.2f, 0f, 4.4f),
        new Vector3(-4.8f, 0f, -4.6f),
        new Vector3(4.8f, 0f, -4.6f)
    };

    private bool _spawnedOrAdopted;
    private float _nextSpawnAttemptAt;
    private float _clientWaitStartedAt = -1f;
    private bool _floorEnsured;
    private GameObject _safetyFloorGo;
    private readonly List<TrainingDummyNPC> _localFallbackDummies = new List<TrainingDummyNPC>(6);

    public float ArenaRadius => arenaRadius;
    public Vector3 Center => transform.position;

    private void Start()
    {
        EnsureSolidArenaFloor();
    }

    private void EnsureSolidArenaFloor()
    {
        if (_floorEnsured) return;
        _floorEnsured = true;

        // 1. เช็กพื้นเดิมในเขตลานดัมมี่ (เช่น Arena_Sand / 2D_South_Training_Arena) หาก Collider ถูกปิดอยู่ให้เปิดคืน
        Vector3 center = transform.position;
        float probeRadius = Mathf.Max(arenaRadius + 4f, 18f);
        var renderers = FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude);
        float? measuredSandTopY = null;
        for (int i = 0; i < renderers.Length; i++)
        {
            MeshRenderer mr = renderers[i];
            if (mr == null) continue;
            Vector3 p = mr.bounds.center;
            float dx = p.x - center.x;
            float dz = p.z - center.z;
            if (dx * dx + dz * dz > probeRadius * probeRadius) continue;

            string n = mr.gameObject.name;
            bool isArenaFloor = n.IndexOf("Arena_Sand", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                                n.IndexOf("Training_Arena", System.StringComparison.OrdinalIgnoreCase) >= 0;
            if (!isArenaFloor) continue;

            if (n.IndexOf("Arena_Sand", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                measuredSandTopY = mr.bounds.max.y;
                var existingCol = mr.GetComponent<Collider>();
                if (existingCol != null && !existingCol.enabled)
                    existingCol.enabled = true;
            }
        }

        // 2. สร้างพื้นกันตกแมพแบบถาวร (Invisible Safety Floor BoxCollider) ครอบคลุมลานดัมมี่ทั้งหมด
        //    วางผิวบนให้เสมอกับระดับพื้นลานทรายจริง ป้องกันผู้เล่นทั้ง Host และ Client เดินตกแมพ 100%
        float groundY = measuredSandTopY.HasValue
            ? measuredSandTopY.Value
            : SandboxWorldSpawner.SampleGroundY(center, center.y);

        if (_safetyFloorGo == null)
        {
            _safetyFloorGo = new GameObject("TrainingArena_SafetyFloor");
            _safetyFloorGo.layer = 0; // Default layer (solid ground)
            _safetyFloorGo.transform.SetParent(transform, false);
            var box = _safetyFloorGo.AddComponent<BoxCollider>();
            box.isTrigger = false;
            float span = Mathf.Max(arenaRadius * 2.35f, 34f);
            box.size = new Vector3(span, 2.0f, span);
        }

        // วางผิวด้านบนของ BoxCollider (center.y + 1.0f) ให้ตรงกับ groundY - 0.03f
        _safetyFloorGo.transform.position = new Vector3(center.x, groundY - 1.03f, center.z);
        _safetyFloorGo.transform.rotation = Quaternion.identity;
    }

    public void Configure(float radius, EnemyNPC prefab, Vector3[] worldDummyPoints)
    {
        arenaRadius = Mathf.Max(5f, radius);
        dummyPrefab = prefab;
        if (worldDummyPoints != null && worldDummyPoints.Length > 0)
        {
            localDummyPositions = new Vector3[worldDummyPoints.Length];
            for (int i = 0; i < worldDummyPoints.Length; i++)
                localDummyPositions[i] = transform.InverseTransformPoint(worldDummyPoints[i]);
        }
    }

    private void OnEnable()
    {
        if (!All.Contains(this)) All.Add(this);
    }

    private void OnDisable()
    {
        All.Remove(this);
    }

    public bool IsPointInside(Vector3 worldPos, float extraMargin = 0f)
    {
        Vector3 a = transform.position;
        Vector3 b = worldPos;
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b) <= (arenaRadius + extraMargin);
    }

    public static bool IsPointInTrainingArena(Vector3 worldPos, float extraMargin = 0f)
    {
        for (int i = 0; i < All.Count; i++)
        {
            var z = All[i];
            if (z != null && z.isActiveAndEnabled && z.IsPointInside(worldPos, extraMargin))
                return true;
        }
        return false;
    }

    private void Update()
    {
        if (dummyPrefab == null) return;
        if (Time.unscaledTime < _nextSpawnAttemptAt) return;
        _nextSpawnAttemptAt = Time.unscaledTime + 0.65f;

        PlayerCombat local = PlayerCombat.Local;
        NetworkRunner runner = local != null ? local.Runner : null;
        if (runner == null || !runner.IsRunning) return;

        // ตรวจว่ามี Networked TrainingDummyNPC จากห้องซิงก์เข้ามาแล้วหรือยัง
        int networkedExisting = 0;
        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            if (EnemyNPC.All[i] is TrainingDummyNPC td && td.IsSpawned && !td.IsLocalFallback && IsPointInside(td.transform.position, 4f))
                networkedExisting++;
        }
        if (networkedExisting > 0)
        {
            // หากหุ่นจาก Network เข้ามาครบแล้ว ให้ลบหุ่น Local Fallback (ถ้ามี) เพื่อไม่ให้ซ้อนกัน
            for (int i = 0; i < _localFallbackDummies.Count; i++)
            {
                if (_localFallbackDummies[i] != null) Destroy(_localFallbackDummies[i].gameObject);
            }
            _localFallbackDummies.Clear();
            _spawnedOrAdopted = true;
            return;
        }

        if (_spawnedOrAdopted) return;

        // ฝั่ง Host / Solo: สร้างหุ่นแบบ Networked ปกติ
        if (EnemyNPC.ShouldLocalClientTakeOverAuthority(runner))
        {
            int count = localDummyPositions != null && localDummyPositions.Length > 0 ? localDummyPositions.Length : 1;
            for (int i = 0; i < count; i++)
            {
                ComputeDummyPose(i, out Vector3 worldPos, out Quaternion rot);
                runner.Spawn(dummyPrefab, worldPos, rot, null, (r, obj) =>
                {
                    var npc = obj.GetComponent<EnemyNPC>();
                    if (npc != null)
                    {
                        npc.CampId = 0;
                        npc.IsBoss = false;
                        npc.ScaledLevel = 1;
                    }
                });
            }
            _spawnedOrAdopted = true;
            return;
        }

        // ฝั่งผู้เล่นที่เข้าห้อง (Client): รอ Network 1.8 วินาที หากยังไม่มีหุ่นซิงก์เข้ามา ให้สร้างหุ่น Client-Local ให้เห็นและตีซ้อมได้ทันที!
        if (_clientWaitStartedAt < 0f)
        {
            _clientWaitStartedAt = Time.unscaledTime;
            return;
        }
        if (Time.unscaledTime - _clientWaitStartedAt < 1.8f) return;

        if (_localFallbackDummies.Count == 0)
        {
            int count = localDummyPositions != null && localDummyPositions.Length > 0 ? localDummyPositions.Length : 1;
            for (int i = 0; i < count; i++)
            {
                ComputeDummyPose(i, out Vector3 worldPos, out Quaternion rot);
                EnemyNPC inst = Instantiate(dummyPrefab, worldPos, rot);
                if (inst is TrainingDummyNPC td)
                {
                    td.InitializeAsLocalFallback();
                    _localFallbackDummies.Add(td);
                }
            }
        }
    }

    private void ComputeDummyPose(int i, out Vector3 worldPos, out Quaternion rot)
    {
        worldPos = transform.TransformPoint(localDummyPositions[i]);
        worldPos.y = SandboxWorldSpawner.SampleGroundY(worldPos, transform.position.y);

        Vector3 lookToCenter = transform.position - worldPos;
        lookToCenter.y = 0f;
        rot = lookToCenter.sqrMagnitude > 0.25f
            ? Quaternion.LookRotation(lookToCenter.normalized, Vector3.up)
            : Quaternion.Euler(0f, 180f, 0f);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1.0f, 0.72f, 0.18f, 0.85f);
        const int segs = 40;
        Vector3 prev = transform.position + new Vector3(arenaRadius, 0.2f, 0f);
        for (int i = 1; i <= segs; i++)
        {
            float a = (i / (float)segs) * Mathf.PI * 2f;
            Vector3 next = transform.position + new Vector3(Mathf.Cos(a) * arenaRadius, 0.2f, Mathf.Sin(a) * arenaRadius);
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
    }
}
