using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ผลลัพธ์การชนของใบดาบจริง (พร้อมจุดสัมผัสและทิศทางการเหวี่ยงดาบสำหรับ VFX / Hit Reaction / Directional Camera Shake)
/// </summary>
public struct BladeHitResult
{
    public EnemyNPC Target;
    public Vector3 HitPoint;
    public Vector3 HitDirection;
}

/// <summary>
/// ตัวตรวจจับการฟาดของใบดาบจริงแบบ Continuous Sweep (CapsuleCast + ClosestPoint ระหว่างเฟรมก่อนและเฟรมปัจจุบัน)
/// แก้ปัญหา "ตีเหมือนตีอากาศ" (ลบระยะ fallback 2.65m) และกันดาบเหวี่ยงเร็วทะลุศัตรู (Anti-Tunneling)
/// </summary>
[DisallowMultipleComponent]
public class BladeSweepDetector : MonoBehaviour
{
    [Header("Blade Anchors (จุดโคนดาบ-ปลายดาบ)")]
    [SerializeField] private Transform swordRoot;
    [SerializeField] private Transform bladeBase;
    [SerializeField] private Transform bladeTip;

    [Header("Sweep Tuning")]
    [Tooltip("รัศมีแคปซูลรอบใบดาบใหญ่ (เมตร) — ปรับให้สมจริงกับระยะกวาดดาบใหญ่ ไม่ต้องเดินชิดอกศัตรู")]
    [SerializeField] private float defaultBladeRadius = 0.38f;
    [Tooltip("ระยะเผื่อจากขอบ Collider ของศัตรู (เมตร) สำหรับวงฟันดาบใหญ่")]
    [SerializeField] private float maxEdgeGraceMeters = 0.65f;
    [SerializeField] private LayerMask hitMask = ~0;

    public bool IsSweepActive => _sweepActive;
    public Transform SwordRoot => swordRoot;
    public Transform BladeBase => bladeBase;
    public Transform BladeTip => bladeTip;

    public void BindBladeTransforms(Transform newSwordRoot, Transform newBase, Transform newTip)
    {
        if (newSwordRoot != null) swordRoot = newSwordRoot;
        if (newBase != null) bladeBase = newBase;
        if (newTip != null) bladeTip = newTip;
        _hasPreviousSample = false;
    }

    public Vector3 BladeBaseWorld => bladeBase != null ? bladeBase.position : transform.position + Vector3.up * 1.0f + transform.forward * 0.4f;
    public Vector3 BladeTipWorld => bladeTip != null ? bladeTip.position : transform.position + Vector3.up * 1.0f + transform.forward * 1.75f;
    public Vector3 BladeMidWorld => (BladeBaseWorld + BladeTipWorld) * 0.5f;

    private bool _sweepActive;
    private int _activeSweepId;
    private bool _hasPreviousSample;
    private Vector3 _prevBase;
    private Vector3 _prevTip;
    private Vector3 _lastSwingDirection = Vector3.forward;

    // Pre-allocated zero-GC buffers
    private readonly Collider[] _overlapBuffer = new Collider[24];
    private readonly RaycastHit[] _castBuffer = new RaycastHit[24];
    private readonly HashSet<EnemyNPC> _hitTargetsThisSweep = new HashSet<EnemyNPC>();

    private void Awake()
    {
        ResolveBladeAnchors();
    }

    /// <summary>
    /// ค้นหาโมเดล Sword_Hand และสร้าง/ผูกจุด BladeBase กับ BladeTip ตามแนวใบดาบจริง (Local Z ของโมเดล GreatSword)
    /// </summary>
    public void ResolveBladeAnchors()
    {
        if (swordRoot == null)
        {
            Transform fallbackHitbox = null;
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Sword_Hand")
                {
                    swordRoot = t;
                    break;
                }
                if (fallbackHitbox == null && t.name == "WeaponHitbox")
                    fallbackHitbox = t;
            }
            if (swordRoot == null && fallbackHitbox != null)
                swordRoot = fallbackHitbox;
        }

        if (swordRoot == null) return;

        if (bladeBase == null)
        {
            Transform existingBase = swordRoot.Find("BladeBase");
            if (existingBase != null) bladeBase = existingBase;
        }
        if (bladeTip == null)
        {
            Transform existingTip = swordRoot.Find("BladeTip");
            if (existingTip != null) bladeTip = existingTip;
        }

        if (bladeBase == null || bladeTip == null)
        {
            Vector3 localBase = new Vector3(0f, 0f, -2.0f);
            Vector3 localTip = new Vector3(0f, 0f, 4.25f);

            MeshFilter mf = swordRoot.GetComponentInChildren<MeshFilter>(true);
            if (mf != null && mf.sharedMesh != null)
            {
                Bounds b = mf.sharedMesh.bounds;
                // หาแกนที่ยาวที่สุดของใบดาบอัตโนมัติ (ในโมเดล GreatSword คือแกน Z)
                if (b.size.z >= b.size.x && b.size.z >= b.size.y)
                {
                    localBase = new Vector3(b.center.x, b.center.y, Mathf.Lerp(b.min.z, b.max.z, 0.22f));
                    localTip = new Vector3(b.center.x, b.center.y, b.max.z);
                }
                else if (b.size.y >= b.size.x && b.size.y >= b.size.z)
                {
                    localBase = new Vector3(b.center.x, Mathf.Lerp(b.min.y, b.max.y, 0.22f), b.center.z);
                    localTip = new Vector3(b.center.x, b.max.y, b.center.z);
                }
                else
                {
                    localBase = new Vector3(Mathf.Lerp(b.min.x, b.max.x, 0.22f), b.center.y, b.center.z);
                    localTip = new Vector3(b.max.x, b.center.y, b.center.z);
                }
            }

            if (bladeBase == null)
            {
                var go = new GameObject("BladeBase");
                go.transform.SetParent(swordRoot, false);
                go.transform.localPosition = localBase;
                bladeBase = go.transform;
            }
            if (bladeTip == null)
            {
                var go = new GameObject("BladeTip");
                go.transform.SetParent(swordRoot, false);
                go.transform.localPosition = localTip;
                bladeTip = go.transform;
            }
        }
    }

    public void BeginSweep(int sweepId)
    {
        ResolveBladeAnchors();
        _activeSweepId = sweepId;
        _sweepActive = true;
        _hitTargetsThisSweep.Clear();
        _prevBase = BladeBaseWorld;
        _prevTip = BladeTipWorld;
        _hasPreviousSample = true;
        _lastSwingDirection = transform.forward;
    }

    public void EndSweep()
    {
        _sweepActive = false;
        _hasPreviousSample = false;
    }

    public bool HasAlreadyHit(EnemyNPC target)
    {
        return target != null && _hitTargetsThisSweep.Contains(target);
    }

    public void MarkTargetHit(EnemyNPC target)
    {
        if (target != null) _hitTargetsThisSweep.Add(target);
    }

    /// <summary>
    /// ตรวจจับศัตรูที่โดนใบดาบในเฟรมนี้ด้วย Capsule Overlap + Continuous Sweep + ClosestPoint Edge Check
    /// </summary>
    public int SampleSweep(List<BladeHitResult> outHits, float radiusOverride = -1f, float edgeGraceOverride = -1f)
    {
        outHits.Clear();
        if (!_sweepActive) return 0;

        ResolveBladeAnchors();
        Physics.SyncTransforms();

        Vector3 currBase = BladeBaseWorld;
        Vector3 currTip = BladeTipWorld;
        Vector3 currMid = (currBase + currTip) * 0.5f;

        if (!_hasPreviousSample)
        {
            _prevBase = currBase;
            _prevTip = currTip;
            _hasPreviousSample = true;
        }

        Vector3 prevMid = (_prevBase + _prevTip) * 0.5f;
        Vector3 tipDelta = currTip - _prevTip;
        Vector3 midDelta = currMid - prevMid;
        Vector3 swingDir = tipDelta.sqrMagnitude > 0.0004f
            ? tipDelta.normalized
            : (midDelta.sqrMagnitude > 0.0004f ? midDelta.normalized : _lastSwingDirection);
        if (swingDir.sqrMagnitude > 0.001f)
            _lastSwingDirection = swingDir;

        float radius = radiusOverride > 0f ? radiusOverride : defaultBladeRadius;
        float grace = edgeGraceOverride >= 0f ? Mathf.Min(edgeGraceOverride, 0.85f) : maxEdgeGraceMeters;

        // 1) ตรวจ OverlapCapsule ตามแนวใบดาบปัจจุบัน
        int overlapCount = Physics.OverlapCapsuleNonAlloc(
            currBase, currTip, radius, _overlapBuffer, hitMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < overlapCount; i++)
        {
            Collider col = _overlapBuffer[i];
            if (col == null || col.transform.IsChildOf(transform) || col.transform == transform) continue;
            EnemyNPC npc = col.GetComponentInParent<EnemyNPC>();
            if (npc == null || !npc.IsSpawned || !npc.IsAlive || npc.BodyCollider == null) continue;
            if (!_hitTargetsThisSweep.Add(npc)) continue;

            Vector3 contact = ClosestPointOnColliderToSegment(npc.BodyCollider, currBase, currTip);
            outHits.Add(new BladeHitResult
            {
                Target = npc,
                HitPoint = contact,
                HitDirection = _lastSwingDirection
            });
        }

        // 2) Continuous CapsuleCast จากแนวใบดาบเฟรมก่อน -> เฟรมนี้ (กันดาบเหวี่ยงเร็วทะลุศัตรู)
        float sweepDist = midDelta.magnitude;
        if (sweepDist > 0.02f)
        {
            Vector3 sweepNorm = midDelta / sweepDist;
            int castCount = Physics.CapsuleCastNonAlloc(
                _prevBase, _prevTip, radius * 0.9f, sweepNorm, _castBuffer, sweepDist, hitMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < castCount; i++)
            {
                RaycastHit hit = _castBuffer[i];
                Collider col = hit.collider;
                if (col == null || col.transform.IsChildOf(transform) || col.transform == transform) continue;
                EnemyNPC npc = col.GetComponentInParent<EnemyNPC>();
                if (npc == null || !npc.IsSpawned || !npc.IsAlive || npc.BodyCollider == null) continue;
                if (!_hitTargetsThisSweep.Add(npc)) continue;

                Vector3 contact = hit.point.sqrMagnitude > 0.0001f
                    ? hit.point
                    : ClosestPointOnColliderToSegment(npc.BodyCollider, currBase, currTip);
                outHits.Add(new BladeHitResult
                {
                    Target = npc,
                    HitPoint = contact,
                    HitDirection = _lastSwingDirection
                });
            }
        }

        // 3) ขอบเขต Grace เล็กๆ (<= 0.35m ในแนวราบ XZ จากผิว Collider จริงถึงแนวใบดาบ + ความสูงวงฟัน <= 0.80m สำหรับมอนตัวเตี้ยเช่น Slime/Goblin)
        if (grace > 0.001f)
        {
            float maxPlanarDistSqr = (radius + grace) * (radius + grace);
            const float maxVerticalSlashSlack = 0.80f;
            for (int i = 0; i < EnemyNPC.All.Count; i++)
            {
                EnemyNPC npc = EnemyNPC.All[i];
                if (npc == null || !npc.IsSpawned || !npc.IsAlive || npc.BodyCollider == null) continue;
                if (_hitTargetsThisSweep.Contains(npc)) continue;

                // Quick coarse reject
                if ((npc.transform.position - currMid).sqrMagnitude > 25f) continue;

                Vector3 closestOnBody = ClosestPointOnColliderToSegment(npc.BodyCollider, currBase, currTip);
                Vector3 closestOnBlade = ClosestPointOnSegment(currBase, currTip, closestOnBody);
                Vector3 diff = closestOnBody - closestOnBlade;
                float planarSqr = diff.x * diff.x + diff.z * diff.z;
                if (planarSqr <= maxPlanarDistSqr && Mathf.Abs(diff.y) <= maxVerticalSlashSlack)
                {
                    _hitTargetsThisSweep.Add(npc);
                    outHits.Add(new BladeHitResult
                    {
                        Target = npc,
                        HitPoint = closestOnBody,
                        HitDirection = _lastSwingDirection
                    });
                }
            }
        }

        _prevBase = currBase;
        _prevTip = currTip;
        return outHits.Count;
    }

    /// <summary>
    /// หาจุดบนพื้นผิว BodyCollider ของศัตรูที่ใกล้กับแนวใบดาบมากที่สุด (ใช้กับ VFX จุดสัมผัส & Impact Assist)
    /// </summary>
    public static Vector3 ClosestPointOnColliderToSegment(Collider col, Vector3 segA, Vector3 segB)
    {
        if (col == null) return (segA + segB) * 0.5f;
        Vector3 mid = (segA + segB) * 0.5f;
        Vector3 pMid = col.ClosestPoint(mid);
        Vector3 pTip = col.ClosestPoint(segB);
        Vector3 pBase = col.ClosestPoint(segA);

        float dMid = (pMid - ClosestPointOnSegment(segA, segB, pMid)).sqrMagnitude;
        float dTip = (pTip - ClosestPointOnSegment(segA, segB, pTip)).sqrMagnitude;
        float dBase = (pBase - ClosestPointOnSegment(segA, segB, pBase)).sqrMagnitude;

        if (dTip <= dMid && dTip <= dBase) return pTip;
        if (dBase <= dMid && dBase <= dTip) return pBase;
        return pMid;
    }

    public static Vector3 ClosestPointOnSegment(Vector3 a, Vector3 b, Vector3 p)
    {
        Vector3 ab = b - a;
        float lenSqr = ab.sqrMagnitude;
        if (lenSqr < 0.000001f) return a;
        float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / lenSqr);
        return a + ab * t;
    }
}
