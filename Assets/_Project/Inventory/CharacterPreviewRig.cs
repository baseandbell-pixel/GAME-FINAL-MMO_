using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ระบบกล้องพรีวิวตัวละคร 3D แบบเรียลไทม์ (Live 3D Character Preview RenderTexture) สำหรับหน้าซ้ายของสมุด [I]:
///   - ส่องโมเดลตัวละคร Local Player จริง + ดาบ GreatSword ที่ถือ/สะพายอยู่จริง โดยไม่แตะต้อง Photon Fusion NetworkTransform
///   - ใช้ Layer แยกเฉพาะช่วงเปิดสมุด (PreviewLayer = 30) และคืน Layer เดิมให้ทุก Renderer ทันทีเมื่อปิดหน้าต่าง/OnDisable/OnDestroy
///   - พื้นหลังโปร่งใส (RGBA32 Alpha = 0) เพื่อซ้อนทับลงบนหน้ากระดาษพาร์ชเมนต์ได้อย่างกลมกลืน พร้อมไฟสตูดิโออุ่นและรองรับการลากเมาส์หมุนตัวละคร 360°
///   - กินทรัพยากรเป็น 0 เมื่อปิดหน้าต่างสมุด (ปิด Camera + Light อัตโนมัติ)
/// </summary>
[DisallowMultipleComponent]
public sealed class CharacterPreviewRig : MonoBehaviour
{
    private const int PreviewLayer = 30;
    private const int TextureWidth = 512;
    private const int TextureHeight = 640;

    public RenderTexture Texture => _rt;
    public bool IsActive => _active;

    private RenderTexture _rt;
    private Camera _cam;
    private Light _keyLight;
    private Light _rimLight;
    private bool _active;
    private float _orbitYaw;
    private float _nextLayerSyncAt;

    private readonly Dictionary<GameObject, int> _savedLayers = new Dictionary<GameObject, int>(48);
    private readonly List<Renderer> _rendererBuffer = new List<Renderer>(48);

    public static CharacterPreviewRig Create(Transform parent)
    {
        var go = new GameObject("CharacterPreviewRig");
        go.transform.SetParent(parent, false);
        return go.AddComponent<CharacterPreviewRig>();
    }

    private void Awake()
    {
        BuildRig();
        SetPreviewActive(false);
    }

    private void OnDisable()
    {
        SetPreviewActive(false);
    }

    private void OnDestroy()
    {
        RestorePlayerLayers();
        if (_cam != null) _cam.targetTexture = null;
        if (_rt != null)
        {
            _rt.Release();
            Destroy(_rt);
            _rt = null;
        }
    }

    public void SetPreviewActive(bool active)
    {
        if (_active == active)
        {
            if (active) SyncPlayerVisualLayers();
            return;
        }

        _active = active;
        if (_cam != null) _cam.enabled = active;
        if (_keyLight != null) _keyLight.enabled = active;
        if (_rimLight != null) _rimLight.enabled = active;

        if (active)
        {
            _orbitYaw = 0f;
            if (InventoryManager.Local != null)
            {
                InventoryManager.Local.Changed -= OnLocalInventoryChangedForPreview;
                InventoryManager.Local.Changed += OnLocalInventoryChangedForPreview;
            }
            SyncPlayerVisualLayers();
            UpdateCameraFraming();
        }
        else
        {
            if (InventoryManager.Local != null)
                InventoryManager.Local.Changed -= OnLocalInventoryChangedForPreview;
            RestorePlayerLayers();
        }
    }

    private void OnLocalInventoryChangedForPreview()
    {
        if (!_active) return;
        SyncPlayerVisualLayers();
    }

    /// <summary>หมุนมุมกล้องพรีวิวรอบตัวละครเมื่อผู้เล่นลากเมาส์บนภาพ 3D</summary>
    public void AddOrbitYaw(float deltaDegrees)
    {
        _orbitYaw = (_orbitYaw + deltaDegrees) % 360f;
    }

    public void ResetOrbit()
    {
        _orbitYaw = 0f;
    }

    private void LateUpdate()
    {
        if (!_active || _cam == null) return;

        // ซิงก์ Renderer เป็นระยะเผื่อผู้เล่นเพิ่งสวมใส่/สลับอาวุธหรือชักดาบ
        if (Time.unscaledTime >= _nextLayerSyncAt)
        {
            _nextLayerSyncAt = Time.unscaledTime + 0.35f;
            SyncPlayerVisualLayers();
        }

        UpdateCameraFraming();
    }

    private void BuildRig()
    {
        _rt = new RenderTexture(TextureWidth, TextureHeight, 24, RenderTextureFormat.ARGB32)
        {
            name = "GrimoireCharacterPreviewRT",
            antiAliasing = 1,
            filterMode = FilterMode.Bilinear,
            useMipMap = false,
            autoGenerateMips = false
        };
        _rt.Create();

        var camGo = new GameObject("PreviewCamera");
        camGo.transform.SetParent(transform, false);
        _cam = camGo.AddComponent<Camera>();
        _cam.targetTexture = _rt;
        _cam.clearFlags = CameraClearFlags.SolidColor;
        _cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        _cam.cullingMask = 1 << PreviewLayer;
        _cam.fieldOfView = 30f;
        _cam.nearClipPlane = 0.1f;
        _cam.farClipPlane = 12f;
        _cam.depth = -50f;
        _cam.allowHDR = false;
        _cam.allowMSAA = false;
        _cam.enabled = false;

        // ไฟหลักโทนอุ่นหน้าตัวละคร (เฉพาะ Layer พรีวิว ไม่กระทบแสงในฉากหลัก)
        var keyGo = new GameObject("PreviewKeyLight");
        keyGo.transform.SetParent(camGo.transform, false);
        keyGo.transform.localPosition = new Vector3(0.85f, 0.95f, 0.35f);
        _keyLight = keyGo.AddComponent<Light>();
        _keyLight.type = LightType.Point;
        _keyLight.color = new Color(1.0f, 0.92f, 0.78f, 1f);
        _keyLight.intensity = 2.6f;
        _keyLight.range = 8f;
        _keyLight.cullingMask = 1 << PreviewLayer;
        _keyLight.shadows = LightShadows.None;
        _keyLight.enabled = false;

        // ไฟริมไลต์สีทองอุ่นด้านข้างช่วยตัดขอบเกราะและดาบให้คมชัด
        var rimGo = new GameObject("PreviewRimLight");
        rimGo.transform.SetParent(camGo.transform, false);
        rimGo.transform.localPosition = new Vector3(-1.15f, 0.65f, 1.4f);
        _rimLight = rimGo.AddComponent<Light>();
        _rimLight.type = LightType.Point;
        _rimLight.color = new Color(0.95f, 0.78f, 0.45f, 1f);
        _rimLight.intensity = 1.8f;
        _rimLight.range = 8f;
        _rimLight.cullingMask = 1 << PreviewLayer;
        _rimLight.shadows = LightShadows.None;
        _rimLight.enabled = false;
    }

    private Transform ResolvePlayerVisualRoot()
    {
        var capsule = PlayerCapsule.Local;
        if (capsule != null)
            return capsule.CharacterVisual != null ? capsule.CharacterVisual : capsule.transform;

        var combat = PlayerCombat.Local;
        return combat != null ? combat.transform : null;
    }

    private void SyncPlayerVisualLayers()
    {
        Transform visualRoot = ResolvePlayerVisualRoot();
        if (visualRoot == null) return;

        _rendererBuffer.Clear();
        visualRoot.GetComponentsInChildren(true, _rendererBuffer);
        for (int i = 0; i < _rendererBuffer.Count; i++)
        {
            Renderer r = _rendererBuffer[i];
            if (r == null) continue;
            // ข้ามข้อความลอยบนหัว (TMP) และ VFX อนุภาค
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
            if (r.GetComponent<TMPro.TMP_Text>() != null || r.GetComponentInParent<Canvas>() != null) continue;

            GameObject go = r.gameObject;
            // ไม่เปลี่ยน Layer ของ Root ที่มี CharacterController/Collider หลักเพื่อไม่กระทบ Physics
            if (go.GetComponent<CharacterController>() != null) continue;

            if (go.layer != PreviewLayer)
            {
                if (!_savedLayers.ContainsKey(go))
                    _savedLayers[go] = go.layer;
                go.layer = PreviewLayer;
            }
        }
    }

    private void RestorePlayerLayers()
    {
        if (_savedLayers.Count == 0) return;
        foreach (var kv in _savedLayers)
        {
            if (kv.Key != null)
                kv.Key.layer = kv.Value;
        }
        _savedLayers.Clear();
    }

    private void UpdateCameraFraming()
    {
        Transform visualRoot = ResolvePlayerVisualRoot();
        if (visualRoot == null) return;

        // คำนวณกรอบตัวละครจากจุดยืนจริง (ประมาณความสูง 1.85m และจัดกึ่งกลางช่วงอก)
        Vector3 basePos = visualRoot.position;
        Vector3 focusPoint = basePos + Vector3.up * 0.96f;
        float distance = 3.25f;

        // ตรวจสอบความสูงจาก Bounds จริงของ SkinnedMeshRenderer หากมี
        bool hasBounds = false;
        Bounds combined = default;
        for (int i = 0; i < _rendererBuffer.Count; i++)
        {
            Renderer r = _rendererBuffer[i];
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (r is SkinnedMeshRenderer smr)
            {
                if (!hasBounds) { combined = smr.bounds; hasBounds = true; }
                else combined.Encapsulate(smr.bounds);
            }
        }

        if (hasBounds && combined.size.y > 0.4f && combined.size.y < 5f)
        {
            focusPoint = combined.center + Vector3.up * 0.03f;
            float halfHeight = combined.extents.y;
            float fovRad = _cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
            distance = Mathf.Clamp((halfHeight / Mathf.Tan(fovRad)) * 1.12f, 1.35f, 4.4f);
        }

        // ตั้งกล้องหน้าตัวละครเอียงเล็กน้อย (-16° เพื่อโชว์ท่าถือดาบและเกราะสวยงาม) + มุมหมุนจากเมาส์
        float baseYaw = visualRoot.eulerAngles.y + 180f - 16f + _orbitYaw;
        Quaternion orbitRot = Quaternion.Euler(5f, baseYaw, 0f);
        Vector3 camPos = focusPoint - (orbitRot * Vector3.forward) * distance;

        _cam.transform.position = camPos;
        _cam.transform.LookAt(focusPoint, Vector3.up);
    }
}
