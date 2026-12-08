using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Dynamic translucent Fog/Rune Ring Barrier around Boss Arenas while a Boss fight is active!
/// - Smoothly rises when any Boss inside the zone enters Combat (Chasing / Attacking / Staggered).
/// - Visually seals the arena perimeter and enforces Anti-Cheese Arena Rules:
///   players standing OUTSIDE the active barrier cannot deal free ranged cheese damage to the Boss!
/// - Smoothly dissolves when all Bosses in the zone die or reset to Idle.
/// </summary>
[DisallowMultipleComponent]
public class BossArenaBarrier : MonoBehaviour
{
    public static readonly List<BossArenaBarrier> All = new List<BossArenaBarrier>();
    private const int SegmentCount = 24;

    private MonsterSpawnZone _zone;
    private GameObject _ringRoot;
    private Renderer[] _segmentRenderers;
    private Color _themeColor = new Color(0.86f, 0.24f, 0.18f, 1f);
    private float _currentAlpha;
    private bool _barrierActive;
    private float _radius;
    private float _nextScanAt;

    public bool IsBarrierActive => _barrierActive;
    public float BarrierRadius => _radius > 1f ? _radius : (_zone != null ? _zone.TerritoryRadius + 2.5f : 28.5f);

    private void OnEnable()
    {
        if (!All.Contains(this)) All.Add(this);
    }

    private void OnDisable()
    {
        All.Remove(this);
    }

    /// <summary>
    /// Returns true if this Boss belongs to an active BossArenaBarrier and the attacker is standing OUTSIDE the arena ring!
    /// Prevents players from running outside the Fog Wall and cheesing the Boss from stairs/cliffs.
    /// </summary>
    public static bool IsAttackerOutsideBossArena(EnemyNPC boss, PlayerCombat attacker)
    {
        if (boss == null || attacker == null || !boss.IsSpawned || boss.Object == null || !boss.Object.IsValid || !boss.IsBoss) return false;
        Vector3 bPos = boss.transform.position;
        Vector3 pPos = attacker.transform.position;

        for (int i = 0; i < All.Count; i++)
        {
            BossArenaBarrier b = All[i];
            if (b == null || !b.isActiveAndEnabled || !b._barrierActive) continue;
            Vector3 c = b.transform.position;
            float r = b.BarrierRadius;
            float bossDistSqr = (bPos.x - c.x) * (bPos.x - c.x) + (bPos.z - c.z) * (bPos.z - c.z);
            if (bossDistSqr > (r + 12f) * (r + 12f)) continue;

            float atkDistSqr = (pPos.x - c.x) * (pPos.x - c.x) + (pPos.z - c.z) * (pPos.z - c.z);
            float allowed = r + 1.8f;
            return atkDistSqr > allowed * allowed;
        }
        return false;
    }

    public static bool IsPointInsideAnyActiveBarrier(Vector3 worldPos)
    {
        for (int i = 0; i < All.Count; i++)
        {
            BossArenaBarrier b = All[i];
            if (b == null || !b.isActiveAndEnabled || !b._barrierActive) continue;
            Vector3 c = b.transform.position;
            float r = b.BarrierRadius;
            float dx = worldPos.x - c.x;
            float dz = worldPos.z - c.z;
            if (dx * dx + dz * dz <= (r + 1.5f) * (r + 1.5f))
                return true;
        }
        return false;
    }

    private void Awake()
    {
        _zone = GetComponent<MonsterSpawnZone>();
    }

    private void Update()
    {
        if (_zone == null || !_zone.IsBossZone) return;

        if (Time.time >= _nextScanAt)
        {
            _nextScanAt = Time.time + 0.35f;
            ScanZoneCombatState();
        }

        float targetAlpha = _barrierActive ? 0.32f : 0f;
        if (Mathf.Abs(_currentAlpha - targetAlpha) > 0.002f)
        {
            _currentAlpha = Mathf.MoveTowards(_currentAlpha, targetAlpha, Time.deltaTime * (_barrierActive ? 0.75f : 0.55f));
            ApplyBarrierVisual(_currentAlpha);
        }
        else if (_ringRoot != null && _currentAlpha <= 0.002f && _ringRoot.activeSelf)
        {
            _ringRoot.SetActive(false);
        }

        if (_ringRoot != null && _ringRoot.activeSelf)
        {
            _ringRoot.transform.Rotate(0f, 6.5f * Time.deltaTime, 0f, Space.Self);
        }
    }

    private void ScanZoneCombatState()
    {
        Vector3 center = transform.position;
        float checkRad = Mathf.Max(22f, _zone.TerritoryRadius + 10f);
        bool engaged = false;
        Color foundTheme = _themeColor;

        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            EnemyNPC e = EnemyNPC.All[i];
            if (e == null || !e.IsSpawned || !e.IsBoss || !e.IsAlive) continue;

            Vector3 diff = e.transform.position - center;
            diff.y = 0f;
            if (diff.sqrMagnitude > checkRad * checkRad) continue;

            if (e.State == NpcState.Chasing || e.State == NpcState.Attacking || e.State == NpcState.Staggered)
            {
                engaged = true;
                var bridge = e.GetComponent<MonsterAnimatorBridge>();
                if (bridge != null && bridge.Config != null)
                    foundTheme = bridge.Config.bossHudAccentColor;
                break;
            }
        }

        _barrierActive = engaged;
        if (engaged)
        {
            _themeColor = foundTheme;
            if (_ringRoot == null) BuildBarrierRing();
        }
    }

    private void BuildBarrierRing()
    {
        _radius = Mathf.Clamp(_zone != null ? _zone.TerritoryRadius + 2.5f : 28.5f, 18f, 80f);
        _ringRoot = new GameObject("BossArenaFogBarrier");
        _ringRoot.transform.SetParent(transform, false);
        _ringRoot.transform.localPosition = Vector3.zero;

        _segmentRenderers = new Renderer[SegmentCount];
        float segWidth = (2f * Mathf.PI * _radius / SegmentCount) * 1.04f;
        const float wallHeight = 5.2f;

        for (int i = 0; i < SegmentCount; i++)
        {
            float ang = (i / (float)SegmentCount) * Mathf.PI * 2f;
            Vector3 localPos = new Vector3(Mathf.Cos(ang) * _radius, wallHeight * 0.45f, Mathf.Sin(ang) * _radius);

            var panel = GameObject.CreatePrimitive(PrimitiveType.Quad);
            panel.name = $"FogWall_{i}";
            var col = panel.GetComponent<Collider>();
            if (col != null) Destroy(col);
            panel.transform.SetParent(_ringRoot.transform, false);
            panel.transform.localPosition = localPos;
            panel.transform.localRotation = Quaternion.LookRotation(new Vector3(-localPos.x, 0f, -localPos.z).normalized, Vector3.up);
            panel.transform.localScale = new Vector3(segWidth, wallHeight, 1f);

            var mr = panel.GetComponent<Renderer>();
            if (mr != null)
            {
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                UrpMaterialHelper.ApplyTransparentColor(mr, new Color(_themeColor.r, _themeColor.g, _themeColor.b, 0f));
                // Also render backside so players both inside and outside see the glowing arena boundary!
                if (mr.material != null && mr.material.HasProperty("_Cull"))
                    mr.material.SetFloat("_Cull", 0f);
                _segmentRenderers[i] = mr;
            }
        }

        _ringRoot.SetActive(false);
    }

    private void ApplyBarrierVisual(float alpha)
    {
        if (_ringRoot == null || _segmentRenderers == null) return;
        bool show = alpha > 0.005f;
        if (_ringRoot.activeSelf != show) _ringRoot.SetActive(show);
        if (!show) return;

        Color c = new Color(_themeColor.r, _themeColor.g, _themeColor.b, alpha);
        for (int i = 0; i < _segmentRenderers.Length; i++)
        {
            Renderer r = _segmentRenderers[i];
            if (r == null || r.material == null) continue;
            if (r.material.HasProperty("_BaseColor")) r.material.SetColor("_BaseColor", c);
            if (r.material.HasProperty("_Color")) r.material.SetColor("_Color", c);
        }
    }
}
