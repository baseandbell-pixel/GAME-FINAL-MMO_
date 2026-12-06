using UnityEngine;

/// <summary>
/// ตัวแสดงเส้นระยะพุ่งและวงล็อคเป้าบนพื้นสำหรับสกิล [X] Sovereign Breaker (เห็นเฉพาะเจ้าของเครื่อง Local Player)
/// สร้างวัตถุเพียงครั้งเดียวแบบ Pooled Zero-GC และใช้ Shader URP Particles/Unlit Additive
/// </summary>
[DisallowMultipleComponent]
public class SkillRangeIndicator : MonoBehaviour
{
    private GameObject _root;
    private LineRenderer _pathLine;
    private LineRenderer _targetRing;
    private Material _pathMaterial;
    private Material _ringMaterial;
    private bool _visible;
    private float _hideAtTime = -1f;

    private static readonly Color ColorInRange = new Color(1.00f, 0.78f, 0.24f, 0.62f);
    private static readonly Color ColorEmpowered = new Color(1.00f, 0.94f, 0.45f, 0.78f);
    private static readonly Color ColorTargetLock = new Color(1.00f, 0.26f, 0.18f, 0.72f);
    private static readonly Color ColorNoTarget = new Color(0.75f, 0.78f, 0.85f, 0.45f);
    private static readonly Color ColorArcaneLine = new Color(0.32f, 0.85f, 1.00f, 0.68f);
    private static readonly Color ColorArcaneRing = new Color(0.72f, 0.42f, 1.00f, 0.82f);
    private static readonly Color ColorArcaneEmpowered = new Color(0.88f, 0.72f, 1.00f, 0.90f);

    private const int RingSegments = 32;

    private void OnDisable()
    {
        Hide();
    }

    private void OnDestroy()
    {
        if (_root != null) Destroy(_root);
        if (_pathMaterial != null) Destroy(_pathMaterial);
        if (_ringMaterial != null) Destroy(_ringMaterial);
    }

    private void Update()
    {
        if (_visible && _hideAtTime > 0f && Time.time >= _hideAtTime)
        {
            Hide();
        }
    }

    /// <summary>
    /// แสดงเส้นระยะพุ่งจากเท้าผู้เล่นไปยังจุดปลายทาง และวงแหวนล็อคเป้าที่ตัวศัตรู (หรือจุดลงพื้นกรณีไม่มีเป้า)
    /// </summary>
    public void Show(Vector3 startPos, Vector3 endPos, bool hasTarget, float targetRingRadius, bool empowered, float autoHideSeconds = 0.65f, bool arcaneTheme = false)
    {
        EnsureCreated();
        if (_root == null) return;

        float startY = SandboxWorldSpawner.SampleGroundY(startPos, startPos.y) + 0.08f;
        float endY = SandboxWorldSpawner.SampleGroundY(endPos, endPos.y) + 0.08f;
        Vector3 p0 = new Vector3(startPos.x, startY, startPos.z);
        Vector3 p1 = new Vector3(endPos.x, endY, endPos.z);

        // อัปเดตเส้นแนวพุ่ง 5 จุด (เกาะพื้นเนินอย่างนุ่มนวล)
        const int pathPts = 6;
        _pathLine.positionCount = pathPts;
        for (int i = 0; i < pathPts; i++)
        {
            float t = i / (float)(pathPts - 1);
            Vector3 p = Vector3.Lerp(p0, p1, t);
            p.y = SandboxWorldSpawner.SampleGroundY(p, Mathf.Lerp(startY, endY, t)) + 0.09f;
            _pathLine.SetPosition(i, p);
        }

        Color lineCol = arcaneTheme
            ? (empowered ? ColorArcaneEmpowered : ColorArcaneLine)
            : (!hasTarget ? ColorNoTarget : (empowered ? ColorEmpowered : ColorInRange));
        Color lockAccent = arcaneTheme ? ColorArcaneRing : ColorTargetLock;
        _pathLine.startColor = lineCol;
        _pathLine.endColor = hasTarget ? lockAccent : lineCol;
        if (_pathMaterial != null) _pathMaterial.color = lineCol;

        // อัปเดตวงแหวนปลายทาง/รอบตัวศัตรูที่ล็อคเป้า
        float r = Mathf.Clamp(targetRingRadius, 0.75f, 4.2f);
        _targetRing.positionCount = RingSegments;
        for (int i = 0; i < RingSegments; i++)
        {
            float angle = (i / (float)RingSegments) * Mathf.PI * 2f;
            float rx = p1.x + Mathf.Cos(angle) * r;
            float rz = p1.z + Mathf.Sin(angle) * r;
            _targetRing.SetPosition(i, new Vector3(rx, endY + 0.03f, rz));
        }

        Color ringCol = arcaneTheme
            ? (empowered ? ColorArcaneEmpowered : ColorArcaneRing)
            : (hasTarget ? (empowered ? ColorEmpowered : ColorTargetLock) : ColorNoTarget);
        _targetRing.startColor = ringCol;
        _targetRing.endColor = ringCol;
        if (_ringMaterial != null) _ringMaterial.color = ringCol;

        _root.SetActive(true);
        _visible = true;
        _hideAtTime = autoHideSeconds > 0f ? Time.time + autoHideSeconds : -1f;
    }

    public void Hide()
    {
        _visible = false;
        _hideAtTime = -1f;
        if (_root != null && _root.activeSelf)
            _root.SetActive(false);
    }

    private void EnsureCreated()
    {
        if (_root != null) return;

        _root = new GameObject("Aurelia_SkillRangeIndicator");
        _root.SetActive(false);

        // เส้นแนวพุ่ง
        var pathGo = new GameObject("DashPathLine");
        pathGo.transform.SetParent(_root.transform, false);
        _pathLine = pathGo.AddComponent<LineRenderer>();
        _pathLine.useWorldSpace = true;
        _pathLine.loop = false;
        _pathLine.alignment = LineAlignment.View;
        _pathLine.startWidth = 0.12f;
        _pathLine.endWidth = 0.20f;
        _pathLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _pathLine.receiveShadows = false;
        _pathMaterial = CreateIndicatorMaterial(ColorInRange);
        _pathLine.sharedMaterial = _pathMaterial;

        // วงแหวนล็อคเป้า
        var ringGo = new GameObject("TargetLockRing");
        ringGo.transform.SetParent(_root.transform, false);
        _targetRing = ringGo.AddComponent<LineRenderer>();
        _targetRing.useWorldSpace = true;
        _targetRing.loop = true;
        _targetRing.alignment = LineAlignment.View;
        _targetRing.startWidth = 0.09f;
        _targetRing.endWidth = 0.09f;
        _targetRing.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _targetRing.receiveShadows = false;
        _ringMaterial = CreateIndicatorMaterial(ColorTargetLock);
        _targetRing.sharedMaterial = _ringMaterial;
    }

    private static Material CreateIndicatorMaterial(Color color)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit")
                        ?? Shader.Find("Sprites/Default");
        var mat = new Material(shader);
        mat.color = color;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 2f); // Additive
        if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
        if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.renderQueue = 3020;
        return mat;
    }
}
