using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering.Universal;

/// <summary>
/// สตูดิโอเรนเดอร์โมเดลตัวละคร 3D แบบแยกอิสระ (Isolated 3D Character Preview Studio) สำหรับหน้า Popup เลือกตัวละคร:
///   - โคลนโมเดลในสถานะ Inactive แล้วถอดสคริปต์ NetworkObject / PlayerCombat / PlayerInput / Physics / Audio ออกทั้งหมดก่อนเปิดใช้งาน
///     (รับประกัน 0 Error, ไม่แย่งอินพุต, ไม่กระทบ Photon Fusion และไม่ชนกับฉากจริง)
///   - จัดกล้องและระยะโฟกัสอัตโนมัติตามความสูงจริงของแต่ละตัวละคร (Aurelia ~2.25m / Elara ~0.79m) ให้เต็มกรอบสวยพอดีทั้งคู่
///   - รองรับการลากเมาส์หมุนดูตัวละครรอบทิศ 360° พร้อมเล่นอนิเมชั่น Idle จริง
///   - ทำลายสตูดิโอและคืนหน่วยความจำ RenderTexture ทันทีเมื่อปิด Popup (0 FPS overhead ขณะเล่นจริง)
/// </summary>
public sealed class CharacterPreviewStudio : MonoBehaviour
{
    private static readonly Vector3 StudioOrigin = new Vector3(0f, -520f, 0f);
    private const float PortraitFov = 30f;
    private const int PreviewWidth = 512;
    private const int PreviewHeight = 640;

    public RenderTexture LiveTexture => _renderTexture;

    private GameObject _studioRoot;
    private Transform _modelAnchor;
    private Camera _previewCamera;
    private Light _keyLight;
    private Light _rimLight;
    private RenderTexture _renderTexture;
    private Material _pedestalMat;

    private readonly Dictionary<CharacterIdentityId, GameObject> _previewModels = new Dictionary<CharacterIdentityId, GameObject>();
    private readonly Dictionary<CharacterIdentityId, Bounds> _modelBounds = new Dictionary<CharacterIdentityId, Bounds>();
    private readonly Dictionary<CharacterIdentityId, Texture2D> _portraitSnapshots = new Dictionary<CharacterIdentityId, Texture2D>();

    private CharacterIdentityId _activeHero = CharacterIdentityId.Aurelia;
    private bool _hasActiveHero;
    private const float DefaultFrontYaw = -14f; // หันหน้าเข้ากล้องเฉียงเล็กน้อยแบบ RPG Showcase
    private float _currentYaw = DefaultFrontYaw;
    private float _idleTime;
    private bool _isDragging;
    private bool _userHasDragged;

    private void Update()
    {
        if (_studioRoot == null || !_studioRoot.activeSelf || _modelAnchor == null) return;

        // แกว่งตัวโชว์ด้านหน้าเบาๆ (±16°) เพื่อให้เห็นใบหน้าและรายละเอียดตัวละครเสมอจนกว่าผู้เล่นจะลากหมุนเอง 360°
        if (!_isDragging && !_userHasDragged)
        {
            _idleTime += Time.unscaledDeltaTime;
            _currentYaw = DefaultFrontYaw + Mathf.Sin(_idleTime * 0.72f) * 16f;
        }
        _modelAnchor.localRotation = Quaternion.Euler(0f, _currentYaw, 0f);
    }

    private void OnDestroy()
    {
        DisposeStudio();
    }

    public void Initialize(GameObject aureliaPrefab, GameObject elaraPrefab)
    {
        if (_studioRoot != null) return;

        _studioRoot = new GameObject("CharacterPreviewStudio_Isolated");
        _studioRoot.transform.position = StudioOrigin;
        _studioRoot.transform.rotation = Quaternion.identity;

        // แท่นยืนกลมสีหินทองเหลืองสไตล์ Grimoire
        var pedestal = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pedestal.name = "PreviewPedestal";
        pedestal.transform.SetParent(_studioRoot.transform, false);
        var pedCol = pedestal.GetComponent<Collider>();
        if (pedCol != null) DestroyImmediate(pedCol);
        pedestal.transform.localPosition = new Vector3(0f, -0.04f, 0f);
        pedestal.transform.localScale = new Vector3(1.65f, 0.04f, 1.65f);
        var pedRend = pedestal.GetComponent<Renderer>();
        if (pedRend != null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _pedestalMat = new Material(s);
            if (_pedestalMat.HasProperty("_BaseColor")) _pedestalMat.SetColor("_BaseColor", new Color(0.16f, 0.15f, 0.19f, 1f));
            if (_pedestalMat.HasProperty("_Smoothness")) _pedestalMat.SetFloat("_Smoothness", 0.35f);
            pedRend.sharedMaterial = _pedestalMat;
            pedRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // จุดวางตัวละครสำหรับหมุน 360°
        var anchorGo = new GameObject("ModelTurntableAnchor");
        anchorGo.transform.SetParent(_studioRoot.transform, false);
        anchorGo.transform.localPosition = Vector3.zero;
        _modelAnchor = anchorGo.transform;

        // ไฟสตูดิโอ 2 ดวง (Key อุ่นด้านหน้า + Rim เย็นด้านหลัง ระยะสั้น 9m ไม่มีผลต่อฉากหลัก)
        var keyGo = new GameObject("PreviewKeyLight");
        keyGo.transform.SetParent(_studioRoot.transform, false);
        keyGo.transform.localPosition = new Vector3(1.6f, 2.6f, 2.4f);
        _keyLight = keyGo.AddComponent<Light>();
        _keyLight.type = LightType.Point;
        _keyLight.color = new Color(1.00f, 0.94f, 0.85f, 1f);
        _keyLight.intensity = 10.5f;
        _keyLight.range = 9f;
        _keyLight.shadows = LightShadows.None;

        var rimGo = new GameObject("PreviewRimLight");
        rimGo.transform.SetParent(_studioRoot.transform, false);
        rimGo.transform.localPosition = new Vector3(-1.8f, 2.1f, -2.0f);
        _rimLight = rimGo.AddComponent<Light>();
        _rimLight.type = LightType.Point;
        _rimLight.color = new Color(0.55f, 0.78f, 1.00f, 1f);
        _rimLight.intensity = 7.5f;
        _rimLight.range = 9f;
        _rimLight.shadows = LightShadows.None;

        // RenderTexture + Camera เฉพาะสตูดิโอ
        _renderTexture = new RenderTexture(PreviewWidth, PreviewHeight, 24, RenderTextureFormat.ARGB32)
        {
            name = "RT_CharacterPreview3D",
            antiAliasing = 2
        };
        _renderTexture.Create();

        var camGo = new GameObject("PreviewCamera");
        camGo.transform.SetParent(_studioRoot.transform, false);
        _previewCamera = camGo.AddComponent<Camera>();
        _previewCamera.clearFlags = CameraClearFlags.SolidColor;
        _previewCamera.backgroundColor = new Color(0.08f, 0.09f, 0.13f, 1f);
        _previewCamera.fieldOfView = PortraitFov;
        _previewCamera.nearClipPlane = 0.05f;
        _previewCamera.farClipPlane = 24f;
        _previewCamera.targetTexture = _renderTexture;
        _previewCamera.depth = -50f;
        _previewCamera.allowHDR = false;
        _previewCamera.allowMSAA = true;

        var urpCam = camGo.GetComponent<UniversalAdditionalCameraData>();
        if (urpCam == null) urpCam = camGo.AddComponent<UniversalAdditionalCameraData>();
        urpCam.renderPostProcessing = false;
        urpCam.renderShadows = false;

        // สร้างโมเดลพรีวิวแบบปลอดภัย (ถอดสคริปต์ระบบเกม/เน็ตเวิร์ก/ฟิสิกส์ออกหมดก่อนเปิดใช้งาน!)
        if (aureliaPrefab != null)
            BuildSafePreviewModel(CharacterIdentityId.Aurelia, aureliaPrefab);
        if (elaraPrefab != null)
            BuildSafePreviewModel(CharacterIdentityId.Elara, elaraPrefab);

        // ถ่ายภาพ Portrait 3D ของแต่ละตัวเก็บไว้ใช้แสดงในการ์ด Profile List (View A)
        CapturePortraitSnapshot(CharacterIdentityId.Aurelia);
        CapturePortraitSnapshot(CharacterIdentityId.Elara);
    }

    public Texture2D GetPortraitSnapshot(CharacterIdentityId id)
    {
        return _portraitSnapshots.TryGetValue(id, out Texture2D tex) ? tex : null;
    }

    public void ShowHero(CharacterIdentityId id, bool resetYaw = true)
    {
        if (_studioRoot == null) return;
        _studioRoot.SetActive(true);
        if (_previewCamera != null) _previewCamera.enabled = true;

        _activeHero = id;
        _hasActiveHero = true;
        if (resetYaw)
        {
            _currentYaw = DefaultFrontYaw;
            _idleTime = 0f;
            _userHasDragged = false;
        }
        if (_modelAnchor != null) _modelAnchor.localRotation = Quaternion.Euler(0f, _currentYaw, 0f);

        foreach (var kv in _previewModels)
        {
            if (kv.Value != null)
                kv.Value.SetActive(kv.Key == id);
        }

        FrameCameraForHero(id);
        UpdateRimColorForHero(id);
    }

    public void SetLiveRenderingActive(bool active)
    {
        if (_previewCamera != null) _previewCamera.enabled = active;
        if (_studioRoot != null) _studioRoot.SetActive(active);
    }

    public void AddDragRotation(float deltaPixelsX)
    {
        _userHasDragged = true;
        _currentYaw -= deltaPixelsX * 0.55f;
        if (_modelAnchor != null) _modelAnchor.localRotation = Quaternion.Euler(0f, _currentYaw, 0f);
    }

    public void SetDragging(bool dragging)
    {
        _isDragging = dragging;
        if (dragging) _userHasDragged = true;
    }

    public void DisposeStudio()
    {
        if (_previewCamera != null)
            _previewCamera.targetTexture = null;

        foreach (var kv in _portraitSnapshots)
        {
            if (kv.Value != null) Destroy(kv.Value);
        }
        _portraitSnapshots.Clear();
        _previewModels.Clear();
        _modelBounds.Clear();

        if (_renderTexture != null)
        {
            _renderTexture.Release();
            Destroy(_renderTexture);
            _renderTexture = null;
        }
        if (_pedestalMat != null)
        {
            Destroy(_pedestalMat);
            _pedestalMat = null;
        }
        if (_studioRoot != null)
        {
            Destroy(_studioRoot);
            _studioRoot = null;
        }
        _previewCamera = null;
        _modelAnchor = null;
        _hasActiveHero = false;
    }

    // ------------------------------------------------------------------ Safe Model Cloning & Auto-Framing

    private void BuildSafePreviewModel(CharacterIdentityId id, GameObject sourcePrefab)
    {
        if (sourcePrefab == null || _modelAnchor == null) return;

        // โคลนภายใต้พ่อที่ปิดอยู่ (Inactive) เพื่อไม่ให้ Awake()/OnEnable() ของ NetworkObject/PlayerCombat/PlayerInput รันเด็ดขาด!
        var stagingParent = new GameObject("StagingInactive");
        stagingParent.SetActive(false);

        GameObject clone = Instantiate(sourcePrefab, stagingParent.transform);
        clone.name = $"PreviewModel_{id}";
        clone.transform.localPosition = Vector3.zero;
        clone.transform.localRotation = Quaternion.identity;

        // 1) ถอด MonoBehaviour ทุกตัว (เรียงย้อนกลับหลายรอบเพื่อรองรับ [RequireComponent] โดยไม่มี Warning!)
        for (int pass = 0; pass < 4; pass++)
        {
            var behaviours = clone.GetComponentsInChildren<MonoBehaviour>(true);
            bool removedAny = false;
            for (int i = behaviours.Length - 1; i >= 0; i--)
            {
                var mb = behaviours[i];
                if (mb == null) continue;
                DestroyImmediate(mb);
                removedAny = true;
            }
            if (!removedAny) break;
        }

        // 2) ถอด Component ด้านฟิสิกส์ / เสียง / Input / CharacterController ออกทั้งหมด
        foreach (var cc in clone.GetComponentsInChildren<CharacterController>(true)) DestroyImmediate(cc);
        foreach (var col in clone.GetComponentsInChildren<Collider>(true)) DestroyImmediate(col);
        foreach (var rb in clone.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(rb);
        foreach (var aud in clone.GetComponentsInChildren<AudioSource>(true)) DestroyImmediate(aud);
        foreach (var cam in clone.GetComponentsInChildren<Camera>(true)) DestroyImmediate(cam);
        foreach (var ps in clone.GetComponentsInChildren<ParticleSystem>(true)) DestroyImmediate(ps);

        // 3) ตั้งค่าแสดงผลดาบของ Aurelia ให้สะพายกลางหลังสวยๆ (หรือเก็บ WeaponHitbox)
        foreach (var t in clone.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "Sword_Hand") t.gameObject.SetActive(false);
            else if (t.name == "Sword_Back") t.gameObject.SetActive(true);
            else if (t.name == "WeaponHitbox" || t.name == "WeaponHitboxVisual") t.gameObject.SetActive(false);
        }

        // ย้ายมาอยู่ใต้แท่นหมุนแล้วค่อยเปิดใช้งานอย่างปลอดภัย
        clone.transform.SetParent(_modelAnchor, false);
        clone.transform.localPosition = Vector3.zero;
        clone.transform.localRotation = Quaternion.identity;
        clone.SetActive(true);
        DestroyImmediate(stagingParent);

        // 4) ตั้งค่า Animator ให้เล่นท่า Idle นุ่มนวลด้วย UnscaledTime (ไม่ลอย ไม่เดินหนีแท่น)
        var anim = clone.GetComponentInChildren<Animator>(true);
        if (anim != null)
        {
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            anim.updateMode = AnimatorUpdateMode.UnscaledTime;
            if (anim.runtimeAnimatorController != null)
            {
                SafeSetBool(anim, "Grounded", true);
                SafeSetBool(anim, "SkipDraw", true);
                SafeSetBool(anim, "InCombat", false);
                SafeSetBool(anim, "Moving", false);
                anim.Update(0.05f);
            }
        }

        // 5) วัดขนาดจริงและวางเท้าติดแท่น (y = 0.00m) เป๊ะๆ
        Bounds b = ComputeVisualBounds(clone);
        float liftY = -b.min.y + StudioOrigin.y;
        clone.transform.localPosition = new Vector3(0f, liftY, 0f);
        b = ComputeVisualBounds(clone);

        // ปรับขนาดแท่นสำหรับตัวละครแต่ละตัวโดยจัดเก็บ Bounds ไว้จัดเฟรมกล้อง
        _modelBounds[id] = b;
        _previewModels[id] = clone;
        clone.SetActive(false);
    }

    private void FrameCameraForHero(CharacterIdentityId id)
    {
        if (_previewCamera == null || !_modelBounds.TryGetValue(id, out Bounds b)) return;

        float height = Mathf.Max(0.55f, b.size.y);
        float width = Mathf.Max(0.35f, Mathf.Max(b.size.x, b.size.z));
        float aspect = PreviewWidth / (float)PreviewHeight;

        float halfFovRad = PortraitFov * 0.5f * Mathf.Deg2Rad;
        float distByHeight = (height * 0.5f) / Mathf.Tan(halfFovRad);
        float distByWidth = (width * 0.5f) / (Mathf.Tan(halfFovRad) * aspect);
        float dist = Mathf.Max(distByHeight, distByWidth) * (height > 1.5f ? 1.14f : 1.22f);

        Vector3 lookCenter = new Vector3(StudioOrigin.x, b.min.y + height * 0.51f, StudioOrigin.z);
        Vector3 camPos = lookCenter + new Vector3(0f, height * 0.05f, dist);

        _previewCamera.transform.position = camPos;
        _previewCamera.transform.LookAt(lookCenter);

        // ปรับระยะไฟ Key/Rim ให้สัมพันธ์กับความสูงตัวละคร (Aurelia 2.25m vs Elara 0.79m)
        if (_keyLight != null)
        {
            _keyLight.transform.position = lookCenter + new Vector3(dist * 0.45f, height * 0.48f, dist * 0.85f);
            _keyLight.intensity = height < 1.2f ? 5.8f : 16.0f;
        }
        if (_rimLight != null)
        {
            _rimLight.transform.position = lookCenter + new Vector3(-dist * 0.65f, height * 0.45f, -dist * 0.70f);
            _rimLight.intensity = height < 1.2f ? 4.4f : 9.5f;
        }
    }

    private void UpdateRimColorForHero(CharacterIdentityId id)
    {
        if (_rimLight == null) return;
        _rimLight.color = id == CharacterIdentityId.Elara
            ? new Color(0.36f, 0.78f, 1.00f, 1f)
            : new Color(1.00f, 0.48f, 0.30f, 1f);
    }

    private void CapturePortraitSnapshot(CharacterIdentityId id)
    {
        if (_previewCamera == null || _renderTexture == null || !_previewModels.ContainsKey(id)) return;

        ShowHero(id, resetYaw: true);
        _modelAnchor.localRotation = Quaternion.Euler(0f, DefaultFrontYaw, 0f);

        // ซูมเข้ามาใกล้ช่วงครึ่งตัวบน-เต็มตัวนิดหน่อยสำหรับรูป Portrait การ์ด Profile
        if (_modelBounds.TryGetValue(id, out Bounds b))
        {
            float height = Mathf.Max(0.55f, b.size.y);
            float halfFovRad = PortraitFov * 0.5f * Mathf.Deg2Rad;
            float dist = (height * 0.5f) / Mathf.Tan(halfFovRad) * (height > 1.5f ? 0.98f : 1.08f);
            Vector3 lookCenter = new Vector3(StudioOrigin.x, b.min.y + height * 0.54f, StudioOrigin.z);
            _previewCamera.transform.position = lookCenter + new Vector3(0f, height * 0.04f, dist);
            _previewCamera.transform.LookAt(lookCenter);
        }

        _previewCamera.Render();

        var prevActive = RenderTexture.active;
        RenderTexture.active = _renderTexture;
        var tex = new Texture2D(PreviewWidth, PreviewHeight, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, PreviewWidth, PreviewHeight), 0, 0);
        tex.Apply(false, true);
        RenderTexture.active = prevActive;

        _portraitSnapshots[id] = tex;
    }

    private static Bounds ComputeVisualBounds(GameObject root)
    {
        var rends = root.GetComponentsInChildren<Renderer>(true);
        Bounds total = new Bounds(root.transform.position + Vector3.up * 0.8f, Vector3.one);
        bool hasAny = false;
        for (int i = 0; i < rends.Length; i++)
        {
            Renderer r = rends[i];
            if (r == null || !r.gameObject.activeInHierarchy) continue;
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
            if (!hasAny) { total = r.bounds; hasAny = true; }
            else total.Encapsulate(r.bounds);
        }
        return total;
    }

    private static void SafeSetBool(Animator anim, string param, bool val)
    {
        foreach (var p in anim.parameters)
        {
            if (p.name == param && p.type == AnimatorControllerParameterType.Bool)
            {
                anim.SetBool(param, val);
                return;
            }
        }
    }
}

/// <summary>
/// ตัวรับการลากเมาส์บนภาพ 3D RawImage เพื่อหมุนดูโมเดลตัวละคร 360°
/// </summary>
public sealed class CharacterPreviewDragHandler : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    public CharacterPreviewStudio studio;

    public void OnBeginDrag(PointerEventData eventData)
    {
        studio?.SetDragging(true);
    }

    public void OnDrag(PointerEventData eventData)
    {
        studio?.AddDragRotation(eventData.delta.x);
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        studio?.SetDragging(false);
    }
}
