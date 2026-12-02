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

    public float ArenaRadius => arenaRadius;
    public Vector3 Center => transform.position;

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
        if (_spawnedOrAdopted || dummyPrefab == null) return;
        if (Time.unscaledTime < _nextSpawnAttemptAt) return;
        _nextSpawnAttemptAt = Time.unscaledTime + 0.65f;

        PlayerCombat local = PlayerCombat.Local;
        NetworkRunner runner = local != null ? local.Runner : null;
        if (runner == null || !runner.IsRunning) return;

        // Adopt any already-spawned TrainingDummyNPCs inside this ring (prevents double-spawns on reconnect/host migration!)
        int existing = 0;
        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            if (EnemyNPC.All[i] is TrainingDummyNPC td && td.IsSpawned && IsPointInside(td.transform.position, 4f))
                existing++;
        }
        if (existing > 0)
        {
            _spawnedOrAdopted = true;
            return;
        }

        // Only MasterClient / Solo spawns networked dummies
        if (!EnemyNPC.ShouldLocalClientTakeOverAuthority(runner)) return;

        int count = localDummyPositions != null && localDummyPositions.Length > 0 ? localDummyPositions.Length : 1;
        for (int i = 0; i < count; i++)
        {
            Vector3 worldPos = transform.TransformPoint(localDummyPositions[i]);
            worldPos.y = SandboxWorldSpawner.SampleGroundY(worldPos, transform.position.y);

            Vector3 lookToCenter = transform.position - worldPos;
            lookToCenter.y = 0f;
            Quaternion rot = lookToCenter.sqrMagnitude > 0.25f
                ? Quaternion.LookRotation(lookToCenter.normalized, Vector3.up)
                : Quaternion.Euler(0f, 180f, 0f);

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
