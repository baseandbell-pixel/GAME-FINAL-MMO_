using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// ระบบกล้องพรีวิวตัวละคร 3D แบบเรียลไทม์ (Live 3D Character Preview RenderTexture) สำหรับหน้าซ้ายของสมุด [I]:
///   - ใช้ Layer 31 แยกอิสระ (ไม่ชนกับต้นไม้ Layer 30 ในฉาก) และปิด Fog ชั่วคราวตอนเรนเดอร์
/// </summary>
[DisallowMultipleComponent]
public sealed class CharacterPreviewRig : MonoBehaviour
{
    private const int PreviewLayer = 31;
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
    private bool _fogWasEnabledBeforeRender;
    private bool _renderHooked;

    private readonly Dictionary<GameObject, int> _savedLayers = new Dictionary<GameObject, int>(48);
    private readonly Dictionary<SkinnedMeshRenderer, bool> _savedOffscreenFlags = new Dictionary<SkinnedMeshRenderer, bool>(16);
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
        if (_renderHooked)
        {
            _renderHooked = false;
            RenderPipelineManager.beginCameraRendering -= OnBeginPreviewCameraRender;
            RenderPipelineManager.endCameraRendering -= OnEndPreviewCameraRender;
        }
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
        if (_cam != null) _cam.enabled = false;
        if (_keyLight != null) _keyLight.enabled = false;
        if (_rimLight != null) _rimLight.enabled = false;

        if (active)
        {
            _orbitYaw = 0f;
            _nextPreviewRenderAt = 0f;
            SyncPlayerVisualLayers();
            UpdateCameraFraming();
            RenderPreviewNow();
        }
        else
        {
            RestorePlayerLayers();
        }
    }

    private float _nextPreviewRenderAt;
    private bool _orbitDirty;
    private const float PreviewRenderInterval = 1f / 24f; // 24 FPS ลื่นตาและประหยัด GPU ลง ~65%

    /// <summary>หมุนมุมกล้องพรีวิวรอบตัวละครเมื่อผู้เล่นลากเมาส์บนภาพ 3D</summary>
    public void AddOrbitYaw(float deltaDegrees)
    {
        _orbitYaw = (_orbitYaw + deltaDegrees) % 360f;
        _orbitDirty = true;
    }

    public void ResetOrbit()
    {
        _orbitYaw = 0f;
        _orbitDirty = true;
    }

    private void RenderPreviewNow()
    {
        if (_cam == null) return;
        if (_cam.enabled) _cam.enabled = false;
        if (_keyLight != null) _keyLight.enabled = true;
        if (_rimLight != null) _rimLight.enabled = true;
        if (_rt != null) _rt.DiscardContents(true, true);
        _cam.Render();
        // ปิดไฟพรีวิวทันทีหลังเรนเดอร์เสร็จ เพื่อไม่ให้เข้าไปกินโควต้า URP Forward+ Light ของกล้องหลัก!
        if (_keyLight != null) _keyLight.enabled = false;
        if (_rimLight != null) _rimLight.enabled = false;
    }

    private void LateUpdate()
    {
        if (!_active || _cam == null) return;

        // ซิงก์ Renderer เป็นระยะเผื่อผู้เล่นเพิ่งสวมใส่/สลับอาวุธหรือชักดาบ
        if (Time.unscaledTime >= _nextLayerSyncAt)
        {
            _nextLayerSyncAt = Time.unscaledTime + 0.45f;
            SyncPlayerVisualLayers();
        }

        if (!_orbitDirty && Time.unscaledTime < _nextPreviewRenderAt)
            return;

        _orbitDirty = false;
        _nextPreviewRenderAt = Time.unscaledTime + PreviewRenderInterval;

        UpdateCameraFraming();
        RenderPreviewNow();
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
        _cam.nearClipPlane = 0.20f;
        _cam.farClipPlane = 18f;
        _cam.depth = -50f;
        _cam.allowHDR = false;
        _cam.allowMSAA = false;
        _cam.useOcclusionCulling = false;
        _cam.enabled = false;

        var urpCam = camGo.GetComponent<UniversalAdditionalCameraData>();
        if (urpCam == null) urpCam = camGo.AddComponent<UniversalAdditionalCameraData>();
        urpCam.renderPostProcessing = false;
        urpCam.renderShadows = false;
        urpCam.requiresColorOption = CameraOverrideOption.Off;
        urpCam.requiresDepthOption = CameraOverrideOption.Off;

        if (!_renderHooked)
        {
            _renderHooked = true;
            RenderPipelineManager.beginCameraRendering += OnBeginPreviewCameraRender;
            RenderPipelineManager.endCameraRendering += OnEndPreviewCameraRender;
        }

        // ไฟหลักโทนอุ่นหน้าตัวละคร (เฉพาะ Layer พรีวิว 31)
        var keyGo = new GameObject("PreviewKeyLight");
        keyGo.layer = PreviewLayer;
        keyGo.transform.SetParent(camGo.transform, false);
        keyGo.transform.localPosition = new Vector3(0.85f, 0.95f, 0.45f);
        _keyLight = keyGo.AddComponent<Light>();
        _keyLight.type = LightType.Point;
        _keyLight.color = new Color(1.0f, 0.93f, 0.80f, 1f);
        _keyLight.intensity = 4.2f;
        _keyLight.range = 12f;
        _keyLight.cullingMask = 1 << PreviewLayer;
        _keyLight.shadows = LightShadows.None;
        _keyLight.enabled = false;

        // ไฟริมไลต์สีทองอุ่นด้านข้างช่วยตัดขอบเกราะและดาบให้คมชัด
        var rimGo = new GameObject("PreviewRimLight");
        rimGo.layer = PreviewLayer;
        rimGo.transform.SetParent(camGo.transform, false);
        rimGo.transform.localPosition = new Vector3(-1.15f, 0.65f, 1.4f);
        _rimLight = rimGo.AddComponent<Light>();
        _rimLight.type = LightType.Point;
        _rimLight.color = new Color(0.95f, 0.78f, 0.45f, 1f);
        _rimLight.intensity = 2.8f;
        _rimLight.range = 12f;
        _rimLight.cullingMask = 1 << PreviewLayer;
        _rimLight.shadows = LightShadows.None;
        _rimLight.enabled = false;
    }

    private void OnBeginPreviewCameraRender(ScriptableRenderContext ctx, Camera cam)
    {
        if (cam != _cam) return;
        _fogWasEnabledBeforeRender = RenderSettings.fog;
        if (_fogWasEnabledBeforeRender) RenderSettings.fog = false;
    }

    private void OnEndPreviewCameraRender(ScriptableRenderContext ctx, Camera cam)
    {
        if (cam != _cam) return;
        if (_fogWasEnabledBeforeRender) RenderSettings.fog = true;
    }

    private Transform ResolvePlayerVisualRoot()
    {
        var combat = PlayerCombat.Local;
        if (combat != null) return combat.transform;
        var capsule = PlayerCapsule.Local;
        if (capsule != null)
            return capsule.CharacterVisual != null ? capsule.CharacterVisual : capsule.transform;
        return null;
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
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
            if (r.GetComponent<TMPro.TMP_Text>() != null || r.GetComponentInParent<Canvas>() != null) continue;

            GameObject go = r.gameObject;
            if (go.GetComponent<CharacterController>() != null) continue;
            if (go.name == "WeaponHitbox" || go.name == "WeaponHitboxVisual") continue;

            if (r is SkinnedMeshRenderer smr && !smr.updateWhenOffscreen)
            {
                if (!_savedOffscreenFlags.ContainsKey(smr))
                    _savedOffscreenFlags[smr] = false;
                smr.updateWhenOffscreen = true;
            }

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
        if (_savedLayers.Count > 0)
        {
            foreach (var kv in _savedLayers)
            {
                if (kv.Key != null)
                    kv.Key.layer = kv.Value;
            }
            _savedLayers.Clear();
        }
        if (_savedOffscreenFlags.Count > 0)
        {
            foreach (var kv in _savedOffscreenFlags)
            {
                if (kv.Key != null)
                    kv.Key.updateWhenOffscreen = kv.Value;
            }
            _savedOffscreenFlags.Clear();
        }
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
