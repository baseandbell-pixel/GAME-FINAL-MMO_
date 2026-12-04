using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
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
    private static readonly Vector3 StudioOrigin = new Vector3(5000f, -5000f, 5000f);
    private const int StudioPreviewLayer = 31;
    private const float PortraitFov = 28f;
    private const int PreviewWidth = 768;
    private const int PreviewHeight = 1024;
    private const int SnapshotSize = 384;
    private bool _fogWasEnabledBeforeRender;
    private bool _renderHooked;
    private bool _liveRenderActive;

    public RenderTexture LiveTexture => _renderTexture;

    private GameObject _studioRoot;
    private GameObject _pedestalObj;
    private Transform _modelAnchor;
    private Camera _previewCamera;
    private Light _keyLight;
    private Light _rimLight;
    private Light _fillLight;
    private RenderTexture _renderTexture;
    private Material _pedestalMat;

    private readonly Dictionary<CharacterIdentityId, GameObject> _previewModels = new Dictionary<CharacterIdentityId, GameObject>();
    private readonly Dictionary<CharacterIdentityId, Bounds> _modelBounds = new Dictionary<CharacterIdentityId, Bounds>();
    private readonly Dictionary<CharacterIdentityId, Texture2D> _portraitSnapshots = new Dictionary<CharacterIdentityId, Texture2D>();

    private CharacterIdentityId _activeHero = CharacterIdentityId.Aurelia;
    private const float DefaultFrontYaw = -12f; // หันหน้าเข้ากล้องเฉียงเล็กน้อยแบบ AAA RPG Showcase
    private float _currentYaw = DefaultFrontYaw;
    private float _idleTime;
    private bool _isDragging;
    private bool _userHasDragged;

    // B5: Live Skill Preview Flourish (rim/key burst + heroic spin + animator trigger)
    private float _skillFxRemaining;
    private float _skillFxDuration = 0.95f;
    private float _skillFxSpinSpeed;
    private Color _skillFxColor = new Color(1f, 0.72f, 0.34f, 1f);

    private void Update()
    {
        if (_studioRoot == null || !_studioRoot.activeSelf || _modelAnchor == null) return;

        float dt = Time.unscaledDeltaTime;
        if (_skillFxRemaining > 0f)
        {
            _skillFxRemaining = Mathf.Max(0f, _skillFxRemaining - dt);
            float norm = _skillFxDuration > 0.01f ? (_skillFxRemaining / _skillFxDuration) : 0f;
            float env = Mathf.Sin(norm * Mathf.PI);

            if (!_isDragging)
                _currentYaw += _skillFxSpinSpeed * env * dt;

            if (_rimLight != null)
            {
                _rimLight.color = Color.Lerp(GetHeroSignatureRimColor(_activeHero), _skillFxColor, env);
                _rimLight.intensity = 11.5f + 16f * env;
            }
            if (_keyLight != null)
                _keyLight.intensity = 8.4f + 4.8f * env;

            if (_skillFxRemaining <= 0f)
            {
                UpdateRimColorForHero(_activeHero);
                if (_keyLight != null) _keyLight.intensity = 8.4f;
                if (_rimLight != null) _rimLight.intensity = 11.5f;
            }
        }
        else if (!_isDragging && !_userHasDragged)
        {
            // แกว่งตัวโชว์ด้านหน้าเบาๆ (±16°) เพื่อให้เห็นใบหน้าและรายละเอียดตัวละครเสมอจนกว่าผู้เล่นจะลากหมุนเอง 360°
            _idleTime += dt;
            _currentYaw = DefaultFrontYaw + Mathf.Sin(_idleTime * 0.72f) * 16f;
        }
        _modelAnchor.localRotation = Quaternion.Euler(0f, _currentYaw, 0f);
    }

    private void LateUpdate()
    {
        // เรนเดอร์แบบ Manual Render() เฉพาะเมื่อเปิดหน้า Hero Showcase เพื่อเลี่ยงปัญหา URP Forward+ ฉีกโมเดลบน RenderTexture (แบบเดียวกับ Portrait Snapshot ที่คมสมบูรณ์)
        if (!_liveRenderActive || _studioRoot == null || !_studioRoot.activeInHierarchy || _previewCamera == null || _renderTexture == null)
            return;

        if (_previewCamera.enabled) _previewCamera.enabled = false;
        _previewCamera.targetTexture = _renderTexture;
        _renderTexture.DiscardContents(true, true);
        _previewCamera.Render();
    }

    public void TriggerSkillPreview(CharacterIdentityId hero, int skillSlotIdx)
    {
        if (_studioRoot == null || !_studioRoot.activeSelf) return;
        _activeHero = hero;
        bool isElara = hero == CharacterIdentityId.Elara;

        if (skillSlotIdx == 0)
        {
            _skillFxDuration = 0.85f;
            _skillFxSpinSpeed = 95f;
            _skillFxColor = isElara ? new Color(0.68f, 0.56f, 1.00f, 1f) : new Color(1.00f, 0.88f, 0.44f, 1f);
        }
        else if (skillSlotIdx == 1)
        {
            _skillFxDuration = 0.95f;
            _skillFxSpinSpeed = 420f;
            _skillFxColor = isElara ? new Color(0.32f, 0.88f, 1.00f, 1f) : new Color(1.00f, 0.34f, 0.18f, 1f);
        }
        else
        {
            _skillFxDuration = 1.05f;
            _skillFxSpinSpeed = -260f;
            _skillFxColor = isElara ? new Color(0.86f, 0.38f, 1.00f, 1f) : new Color(1.00f, 0.62f, 0.16f, 1f);
        }
        _skillFxRemaining = _skillFxDuration;

        if (_previewModels.TryGetValue(hero, out GameObject model) && model != null)
        {
            var anim = model.GetComponentInChildren<Animator>(true);
            if (anim != null && anim.runtimeAnimatorController != null)
            {
                string[] preferred = skillSlotIdx == 0
                    ? new[] { "Block", "Draw", "Skill", "Attack", "Attack1" }
                    : (skillSlotIdx == 1
                        ? new[] { "Skill1", "Attack1", "Attack", "Spin", "Cast" }
                        : new[] { "Skill2", "HeavyAttack", "Attack2", "Attack", "Cast" });
                TryFireAnyAnimatorTrigger(anim, preferred);
            }
        }
    }

    private static Color GetHeroSignatureRimColor(CharacterIdentityId id)
    {
        return id == CharacterIdentityId.Elara
            ? new Color(0.72f, 0.56f, 1.00f, 1f)
            : new Color(1.00f, 0.72f, 0.34f, 1f);
    }

    private static void TryFireAnyAnimatorTrigger(Animator anim, string[] candidates)
    {
        if (anim == null || candidates == null) return;
        var parms = anim.parameters;
        for (int c = 0; c < candidates.Length; c++)
        {
            for (int p = 0; p < parms.Length; p++)
            {
                if (parms[p].type == AnimatorControllerParameterType.Trigger &&
                    string.Equals(parms[p].name, candidates[c], System.StringComparison.OrdinalIgnoreCase))
                {
                    anim.SetTrigger(parms[p].name);
                    return;
                }
            }
        }
    }

    private void OnDestroy()
    {
        DisposeStudio();
    }

    public void Initialize(GameObject aureliaPrefab, GameObject elaraPrefab)
    {
        if (_studioRoot != null) return;

        _studioRoot = new GameObject("CharacterPreviewStudio_Isolated");
        _studioRoot.layer = StudioPreviewLayer;
        _studioRoot.transform.position = StudioOrigin;
        _studioRoot.transform.rotation = Quaternion.identity;

        // แท่นยืนกลมสีหินทองเหลือง (ปิดไว้ในโหมดโชว์พื้นใสเพื่อให้ฮีโร่ยืนลอยเด่นเหนือวงแหวนเวททองคำแบบ Dark Fantasy)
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
            Shader s = Shader.Find("Universal Render Pipeline/Lit");
            if (s == null) s = Shader.Find("Standard");
            _pedestalMat = new Material(s);
            if (_pedestalMat.HasProperty("_BaseColor")) _pedestalMat.SetColor("_BaseColor", new Color(0.14f, 0.11f, 0.08f, 1f));
            if (_pedestalMat.HasProperty("_Smoothness")) _pedestalMat.SetFloat("_Smoothness", 0.35f);
            pedRend.sharedMaterial = _pedestalMat;
            pedRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        pedestal.layer = StudioPreviewLayer;
        pedestal.SetActive(false);
        _pedestalObj = pedestal;

        // จุดวางตัวละครสำหรับหมุน 360°
        var anchorGo = new GameObject("ModelTurntableAnchor");
        anchorGo.layer = StudioPreviewLayer;
        anchorGo.transform.SetParent(_studioRoot.transform, false);
        anchorGo.transform.localPosition = Vector3.zero;
        _modelAnchor = anchorGo.transform;

        // ไฟสตูดิโอ 3 ดวงสไตล์ Cinematic Dark Fantasy (แยกเฉพาะ Layer 31 ไม่รบกวนฉากหลัก)
        var keyGo = new GameObject("PreviewKeyLight");
        keyGo.layer = StudioPreviewLayer;
        keyGo.transform.SetParent(_studioRoot.transform, false);
        keyGo.transform.localPosition = new Vector3(2.0f, 2.9f, 2.0f);
        _keyLight = keyGo.AddComponent<Light>();
        _keyLight.type = LightType.Point;
        _keyLight.color = new Color(1.00f, 0.86f, 0.66f, 1f);
        _keyLight.intensity = 8.4f;
        _keyLight.range = 14f;
        _keyLight.cullingMask = 1 << StudioPreviewLayer;
        _keyLight.shadows = LightShadows.None;

        var fillGo = new GameObject("PreviewFillLight");
        fillGo.layer = StudioPreviewLayer;
        fillGo.transform.SetParent(_studioRoot.transform, false);
        fillGo.transform.localPosition = new Vector3(-1.8f, 1.3f, 1.9f);
        _fillLight = fillGo.AddComponent<Light>();
        _fillLight.type = LightType.Point;
        _fillLight.color = new Color(0.64f, 0.68f, 0.84f, 1f);
        _fillLight.intensity = 2.6f;
        _fillLight.range = 14f;
        _fillLight.cullingMask = 1 << StudioPreviewLayer;
        _fillLight.shadows = LightShadows.None;

        var rimGo = new GameObject("PreviewRimLight");
        rimGo.layer = StudioPreviewLayer;
        rimGo.transform.SetParent(_studioRoot.transform, false);
        rimGo.transform.localPosition = new Vector3(-1.7f, 2.4f, -2.1f);
        _rimLight = rimGo.AddComponent<Light>();
        _rimLight.type = LightType.Point;
        _rimLight.color = new Color(1.00f, 0.72f, 0.34f, 1f);
        _rimLight.intensity = 11.5f;
        _rimLight.range = 14f;
        _rimLight.cullingMask = 1 << StudioPreviewLayer;
        _rimLight.shadows = LightShadows.None;

        // RenderTexture พื้นใส (antiAliasing=1, allowMSAA=false เพื่อป้องกัน URP ฉีกโมเดลเป็นเส้นสามเหลี่ยม!)
        _renderTexture = new RenderTexture(PreviewWidth, PreviewHeight, 24, RenderTextureFormat.ARGB32)
        {
            name = "RT_CharacterPreview3D",
            antiAliasing = 1
        };
        _renderTexture.Create();

        var camGo = new GameObject("PreviewCamera");
        camGo.layer = StudioPreviewLayer;
        camGo.transform.SetParent(_studioRoot.transform, false);
        _previewCamera = camGo.AddComponent<Camera>();
        _previewCamera.clearFlags = CameraClearFlags.SolidColor;
        _previewCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
        _previewCamera.cullingMask = 1 << StudioPreviewLayer;
        _previewCamera.fieldOfView = PortraitFov;
        _previewCamera.nearClipPlane = 0.20f;
        _previewCamera.farClipPlane = 28f;
        _previewCamera.targetTexture = _renderTexture;
        _previewCamera.depth = -50f;
        _previewCamera.allowHDR = false;
        _previewCamera.allowMSAA = false;
        _previewCamera.useOcclusionCulling = false;
        _previewCamera.enabled = false;

        var urpCam = camGo.GetComponent<UniversalAdditionalCameraData>();
        if (urpCam == null) urpCam = camGo.AddComponent<UniversalAdditionalCameraData>();
        urpCam.renderPostProcessing = false;
        urpCam.renderShadows = false;
        urpCam.requiresColorOption = CameraOverrideOption.Off;
        urpCam.requiresDepthOption = CameraOverrideOption.Off;

        if (!_renderHooked)
        {
            _renderHooked = true;
            RenderPipelineManager.beginCameraRendering += OnBeginStudioCameraRender;
            RenderPipelineManager.endCameraRendering += OnEndStudioCameraRender;
        }

        // สร้างโมเดลพรีวิวแบบปลอดภัย (ถอดสคริปต์ระบบเกม/เน็ตเวิร์ก/ฟิสิกส์ออกหมดก่อนเปิดใช้งาน!)
        if (aureliaPrefab != null)
            BuildSafePreviewModel(CharacterIdentityId.Aurelia, aureliaPrefab);
        if (elaraPrefab != null)
            BuildSafePreviewModel(CharacterIdentityId.Elara, elaraPrefab);

        // ถ่ายภาพ Portrait 3D แบบสี่เหลี่ยมจัตุรัสครึ่งตัวบนของแต่ละฮีโร่เก็บไว้ใช้บนการ์ดซ้าย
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
        _liveRenderActive = true;
        if (_previewCamera != null)
        {
            _previewCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _previewCamera.enabled = false;
        }
        if (_pedestalObj != null) _pedestalObj.SetActive(false);

        _activeHero = id;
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
        if (_previewCamera != null && _renderTexture != null)
        {
            _previewCamera.targetTexture = _renderTexture;
            _renderTexture.DiscardContents(true, true);
            _previewCamera.Render();
        }
    }

    public void SetLiveRenderingActive(bool active)
    {
        _liveRenderActive = active;
        if (_previewCamera != null) _previewCamera.enabled = false;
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
        if (_renderHooked)
        {
            _renderHooked = false;
            RenderPipelineManager.beginCameraRendering -= OnBeginStudioCameraRender;
            RenderPipelineManager.endCameraRendering -= OnEndStudioCameraRender;
        }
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
        _pedestalObj = null;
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
        SetLayerRecursively(clone, StudioPreviewLayer);
        foreach (var smr in clone.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (smr != null) smr.updateWhenOffscreen = true;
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

        // 5) วัดขนาดจริงเทียบกับพิกัดแท่น (แก้บั๊กลบ StudioOrigin.y ซ้ำจน Elara จมหายใต้กล้อง!)
        Bounds b = ComputeVisualBounds(clone);
        float anchorY = _modelAnchor != null ? _modelAnchor.position.y : StudioOrigin.y;
        float liftY = Mathf.Clamp(anchorY - b.min.y, -0.5f, 1.5f);
        clone.transform.localPosition = new Vector3(0f, liftY, 0f);
        b = ComputeVisualBounds(clone);

        // ปรับขนาดแท่นสำหรับตัวละครแต่ละตัวโดยจัดเก็บ Bounds ไว้จัดเฟรมกล้อง
        _modelBounds[id] = b;
        _previewModels[id] = clone;
        clone.SetActive(false);
    }

    private void OnBeginStudioCameraRender(ScriptableRenderContext ctx, Camera cam)
    {
        if (cam != _previewCamera) return;
        _fogWasEnabledBeforeRender = RenderSettings.fog;
        if (_fogWasEnabledBeforeRender) RenderSettings.fog = false;
    }

    private void OnEndStudioCameraRender(ScriptableRenderContext ctx, Camera cam)
    {
        if (cam != _previewCamera) return;
        if (_fogWasEnabledBeforeRender) RenderSettings.fog = true;
    }

    private static void SetLayerRecursively(GameObject go, int layer)
    {
        if (go == null) return;
        go.layer = layer;
        for (int i = 0; i < go.transform.childCount; i++)
            SetLayerRecursively(go.transform.GetChild(i).gameObject, layer);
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

        // ปรับระยะไฟ Key/Fill/Rim ให้สัมพันธ์กับความสูงตัวละคร (Aurelia 2.25m vs Elara 0.79m)
        if (_keyLight != null)
        {
            _keyLight.transform.position = lookCenter + new Vector3(dist * 0.45f, height * 0.48f, dist * 0.85f);
            _keyLight.intensity = height < 1.2f ? 6.2f : 16.5f;
        }
        if (_fillLight != null)
        {
            _fillLight.transform.position = lookCenter + new Vector3(-dist * 0.55f, height * 0.25f, dist * 0.70f);
            _fillLight.intensity = height < 1.2f ? 2.4f : 5.8f;
        }
        if (_rimLight != null)
        {
            _rimLight.transform.position = lookCenter + new Vector3(-dist * 0.65f, height * 0.45f, -dist * 0.70f);
            _rimLight.intensity = height < 1.2f ? 4.8f : 10.5f;
        }
    }

    private void UpdateRimColorForHero(CharacterIdentityId id)
    {
        if (_rimLight == null) return;
        _rimLight.color = id == CharacterIdentityId.Elara
            ? new Color(0.42f, 0.82f, 1.00f, 1f)
            : new Color(1.00f, 0.62f, 0.28f, 1f);
    }

    private void CapturePortraitSnapshot(CharacterIdentityId id)
    {
        if (_previewCamera == null || _renderTexture == null || !_previewModels.ContainsKey(id)) return;

        ShowHero(id, resetYaw: true);
        _modelAnchor.localRotation = Quaternion.Euler(0f, DefaultFrontYaw, 0f);

        // ใช้ RenderTexture สี่เหลี่ยมจัตุรัสชั่วคราว (antiAliasing = 1 ไม่ฉีกโมเดล)
        var snapRt = new RenderTexture(SnapshotSize, SnapshotSize, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
        snapRt.Create();

        Color prevBg = _previewCamera.backgroundColor;
        var prevTarget = _previewCamera.targetTexture;
        _previewCamera.targetTexture = snapRt;
        _previewCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);

        if (_modelBounds.TryGetValue(id, out Bounds b))
        {
            float height = Mathf.Max(0.55f, b.size.y);
            float halfFovRad = PortraitFov * 0.5f * Mathf.Deg2Rad;
            // ปรับจุดโฟกัสให้เหมาะกับสัดส่วนของแต่ละตัว (Elara มีหมวกแม่มดสูง จึงเล็งต่ำลงเล็กน้อยให้ใบหน้าอยู่กลางบนไม่โดนแถบ Level บัง)
            bool compactHero = height < 1.2f;
            float dist = (height * (compactHero ? 0.36f : 0.27f)) / Mathf.Tan(halfFovRad);
            float focusRatio = compactHero ? 0.58f : 0.76f;
            Vector3 lookCenter = new Vector3(StudioOrigin.x, b.min.y + height * focusRatio, StudioOrigin.z);
            _previewCamera.transform.position = lookCenter + new Vector3(0f, height * 0.02f, dist);
            _previewCamera.transform.LookAt(lookCenter);
        }

        _previewCamera.Render();

        var prevActive = RenderTexture.active;
        RenderTexture.active = snapRt;
        var tex = new Texture2D(SnapshotSize, SnapshotSize, TextureFormat.RGBA32, false);
        tex.ReadPixels(new Rect(0, 0, SnapshotSize, SnapshotSize), 0, 0);
        tex.Apply(false, true);
        RenderTexture.active = prevActive;

        _previewCamera.targetTexture = prevTarget;
        _previewCamera.backgroundColor = prevBg;
        snapRt.Release();
        Destroy(snapRt);

        _portraitSnapshots[id] = tex;
        FrameCameraForHero(id);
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
