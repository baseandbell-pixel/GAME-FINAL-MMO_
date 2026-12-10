using System;
using System.Collections;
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
    private bool _isCapturingPortraits;
    private Coroutine _portraitCaptureRoutine;

    public event Action PortraitsReady;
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
    private readonly Dictionary<int, Texture2D> _profileSlotSnapshots = new Dictionary<int, Texture2D>();

    private bool _hasExplicitAureliaLoadout;
    private string _lastAureliaWeaponId = string.Empty;
    private string _lastAureliaShieldId = string.Empty;
    private string _lastAureliaArmorId = string.Empty;
    private string _lastAureliaPantsId = string.Empty;
    private int _lastAureliaEnh;
    private bool _hasExplicitAureliaAppearance;
    private int _lastAureliaAppearanceCode;
    public event Action<bool> FaceZoomChanged;
    private Coroutine _recaptureRoutine;
    private bool _faceZoomEnabled;
    private float _targetZoom01;
    private float _currentZoom01;
    private bool _cameraPoseInitialized;
    private Vector3 _curCamPos;
    private Vector3 _curLookAt;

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
            // แกว่งตัวโชว์ด้านหน้าเบาๆ (±14° ตอนเต็มตัว, ±5° ตอนซูมใบหน้าเพื่อดูรายละเอียดหน้าตาชัดๆ)
            _idleTime += dt;
            float swayAmp = Mathf.Lerp(14f, 4f, _currentZoom01);
            _currentYaw = DefaultFrontYaw + Mathf.Sin(_idleTime * 0.68f) * swayAmp;
        }
        _modelAnchor.localRotation = Quaternion.Euler(0f, _currentYaw, 0f);

        // ไล่ระดับการซูมกล้อง Full Body <-> Zoom Face แบบนุ่มนวลไหลลื่น (Smooth Exponential Damping)
        if (!_isCapturingPortraits && _previewCamera != null)
        {
            float zoomT = 1f - Mathf.Exp(-9.5f * dt);
            _currentZoom01 = Mathf.Lerp(_currentZoom01, _targetZoom01, zoomT);
            UpdateStudioCameraTransform(_activeHero, instant: false, dt: dt);
        }
    }

    private void LateUpdate()
    {
        // เรนเดอร์แบบ Manual Render() เฉพาะเมื่อเปิดหน้า Hero Showcase เพื่อเลี่ยงปัญหา URP Forward+ ฉีกโมเดลบน RenderTexture (แบบเดียวกับ Portrait Snapshot ที่คมสมบูรณ์)
        if (!_liveRenderActive || _isCapturingPortraits || _studioRoot == null || !_studioRoot.activeInHierarchy || _previewCamera == null || _renderTexture == null)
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

        // รอให้ Unity Animator + SkinnedMeshRenderer คำนวณท่า OneHand_Up_Idle หันหน้าเสร็จจริง 1 เฟรมก่อนถ่าย Portrait (ไม่ติด T-Pose หันหลัง 100%!)
        if (_portraitCaptureRoutine != null) StopCoroutine(_portraitCaptureRoutine);
        _portraitCaptureRoutine = StartCoroutine(CapturePortraitsAfterSkinningRoutine());
    }

    private IEnumerator CapturePortraitsAfterSkinningRoutine()
    {
        _isCapturingPortraits = true;
        try
        {
            // 1. ถ่ายภาพ Elara ก่อน (ล็อกเวทีไม่ให้ ShowHero ภายนอกแทรกมาสลับเป็น Aurelia ระหว่างรอเฟรม!)
            if (_previewModels.ContainsKey(CharacterIdentityId.Elara))
            {
                ShowHeroInternal(CharacterIdentityId.Elara, resetYaw: true);
                yield return null;
                yield return new WaitForEndOfFrame();
                if (_studioRoot == null || _previewCamera == null) yield break;
                Texture2D elaraTex = RenderPortraitTexture(CharacterIdentityId.Elara);
                if (elaraTex != null) ReplaceTextureInDict(_portraitSnapshots, CharacterIdentityId.Elara, elaraTex);
            }

            // 2. ถ่ายภาพ Aurelia แยกรายช่องโปรไฟล์ (Slot 0..2) ให้รูป Portrait แต่ละช่องตรงกับชุด/อาวุธจริงที่ช่องนั้นสวมอยู่ 100%!
            if (_previewModels.ContainsKey(CharacterIdentityId.Aurelia))
            {
                for (int slot = 0; slot < CharacterProfileManager.MaxProfileSlots; slot++)
                {
                    var summary = CharacterProfileManager.GetSlotSummary(slot);
                    if (!summary.IsCreated || summary.CharacterId != CharacterIdentityId.Aurelia) continue;

                    ApplyAureliaAppearanceInternal(summary.AppearanceCode);
                    ApplyAureliaLoadoutInternal(
                        summary.EquippedWeaponId,
                        summary.EquippedShieldId,
                        summary.EquippedArmorId,
                        summary.EquippedPantsId,
                        summary.EquippedWeaponEnhancement);
                    ShowHeroInternal(CharacterIdentityId.Aurelia, resetYaw: true);
                    yield return null;
                    yield return new WaitForEndOfFrame();
                    if (_studioRoot == null || _previewCamera == null) yield break;

                    Texture2D slotTex = RenderPortraitTexture(CharacterIdentityId.Aurelia);
                    if (slotTex != null) ReplaceTextureInDict(_profileSlotSnapshots, slot, slotTex);
                }

                // 3. ถ่ายภาพ Aurelia Preview กลาง (ใช้ชุดและหน้าตาจริงของโปรไฟล์ปัจจุบัน หรือตัวเปล่ามือเปล่าถ้ายังไม่มี)
                ApplyAureliaAppearanceInternal(CharacterProfileManager.GetActiveHeroAppearanceCode(CharacterIdentityId.Aurelia));
                if (CharacterProfileManager.TryGetActiveHeroEquippedLoadout(
                        CharacterIdentityId.Aurelia,
                        out string aw, out string ashd, out string aa, out string ap, out int aenh))
                {
                    ApplyAureliaLoadoutInternal(aw, ashd, aa, ap, aenh);
                }
                else
                {
                    ApplyAureliaLoadoutInternal(string.Empty, string.Empty, string.Empty, string.Empty, 0);
                }
                ShowHeroInternal(CharacterIdentityId.Aurelia, resetYaw: true);
                yield return null;
                yield return new WaitForEndOfFrame();
                if (_studioRoot == null || _previewCamera == null) yield break;
                Texture2D aureliaTex = RenderPortraitTexture(CharacterIdentityId.Aurelia);
                if (aureliaTex != null) ReplaceTextureInDict(_portraitSnapshots, CharacterIdentityId.Aurelia, aureliaTex);
            }
        }
        finally
        {
            _isCapturingPortraits = false;
            _portraitCaptureRoutine = null;
        }

        // คืนค่าชุด หน้าตา และตัวละครล่าสุดที่ผู้เล่นเลือกดูอยู่ตรงกลาง
        if (_hasExplicitAureliaAppearance)
            ApplyAureliaAppearanceInternal(_lastAureliaAppearanceCode);
        if (_hasExplicitAureliaLoadout)
            ApplyAureliaLoadoutInternal(_lastAureliaWeaponId, _lastAureliaShieldId, _lastAureliaArmorId, _lastAureliaPantsId, _lastAureliaEnh);
        if (_previewModels.ContainsKey(_activeHero))
            ShowHeroInternal(_activeHero, resetYaw: false);

        PortraitsReady?.Invoke();
    }

    public void ApplyAureliaAppearance(int appearanceCode)
    {
        _hasExplicitAureliaAppearance = true;
        _lastAureliaAppearanceCode = appearanceCode;
        if (!_isCapturingPortraits)
            ApplyAureliaAppearanceInternal(appearanceCode);
    }

    private void ApplyAureliaAppearanceInternal(int appearanceCode)
    {
        if (!_previewModels.TryGetValue(CharacterIdentityId.Aurelia, out GameObject clone) || clone == null) return;
        var eqVis = clone.GetComponent<PlayerEquipmentVisuals>();
        if (eqVis == null) return;
        bool prevFemale = eqVis.CurrentAppearance.IsFemale;
        eqVis.SetManagedExternally(true);
        eqVis.ApplyAppearance(appearanceCode, force: false);
        SetLayerRecursively(clone, StudioPreviewLayer);
        // หากเพิ่งสลับเพศ (หญิง <-> ชาย) ให้รีเฟรช Animator ของเพศใหม่ทันทีไม่ให้ค้าง T-Pose และอัปเดตกรอบตัวละคร
        if (prevFemale != eqVis.CurrentAppearance.IsFemale)
        {
            PrimePreviewAnimator(clone, CharacterIdentityId.Aurelia);
            if (clone.activeInHierarchy)
            {
                Bounds b = ComputeVisualBounds(clone);
                _modelBounds[CharacterIdentityId.Aurelia] = b;
            }
        }
    }

    public void SetFaceZoom(bool faceZoom, bool instant = false)
    {
        _faceZoomEnabled = faceZoom;
        _targetZoom01 = faceZoom ? 1f : 0f;
        if (instant)
        {
            _currentZoom01 = _targetZoom01;
            if (!_isCapturingPortraits && _studioRoot != null && _studioRoot.activeSelf)
                UpdateStudioCameraTransform(_activeHero, instant: true, dt: 0f);
        }
    }

    public void AddScrollZoom(float scrollDeltaY)
    {
        if (_activeHero != CharacterIdentityId.Aurelia || _isCapturingPortraits) return;
        _targetZoom01 = Mathf.Clamp01(_targetZoom01 + scrollDeltaY * 0.16f);
        bool nextFace = _targetZoom01 > 0.5f;
        if (nextFace != _faceZoomEnabled)
        {
            _faceZoomEnabled = nextFace;
            FaceZoomChanged?.Invoke(_faceZoomEnabled);
        }
    }

    public void RecaptureSlotPortrait(int slotIndex)
    {
        if (_studioRoot == null || _previewCamera == null || _isCapturingPortraits) return;
        if (_recaptureRoutine != null) StopCoroutine(_recaptureRoutine);
        _recaptureRoutine = StartCoroutine(RecaptureSingleSlotRoutine(slotIndex));
    }

    private IEnumerator RecaptureSingleSlotRoutine(int slotIndex)
    {
        var summary = CharacterProfileManager.GetSlotSummary(slotIndex);
        if (!summary.IsCreated || summary.CharacterId != CharacterIdentityId.Aurelia) yield break;
        if (!_previewModels.ContainsKey(CharacterIdentityId.Aurelia)) yield break;

        _isCapturingPortraits = true;
        bool prevZoom = _faceZoomEnabled;
        float prevTargetZoom = _targetZoom01;
        float prevCurrentZoom = _currentZoom01;
        _faceZoomEnabled = false;
        _targetZoom01 = 0f;
        _currentZoom01 = 0f;
        try
        {
            ApplyAureliaAppearanceInternal(summary.AppearanceCode);
            ApplyAureliaLoadoutInternal(summary.EquippedWeaponId, summary.EquippedShieldId, summary.EquippedArmorId, summary.EquippedPantsId, summary.EquippedWeaponEnhancement);
            ShowHeroInternal(CharacterIdentityId.Aurelia, resetYaw: false);
            yield return null;
            yield return new WaitForEndOfFrame();
            if (_studioRoot == null || _previewCamera == null) yield break;
            Texture2D tex = RenderPortraitTexture(CharacterIdentityId.Aurelia);
            if (tex != null) ReplaceTextureInDict(_profileSlotSnapshots, slotIndex, tex);
        }
        finally
        {
            _faceZoomEnabled = prevZoom;
            _targetZoom01 = prevTargetZoom;
            _currentZoom01 = prevCurrentZoom;
            _isCapturingPortraits = false;
        }

        if (_hasExplicitAureliaAppearance) ApplyAureliaAppearanceInternal(_lastAureliaAppearanceCode);
        if (_hasExplicitAureliaLoadout) ApplyAureliaLoadoutInternal(_lastAureliaWeaponId, _lastAureliaShieldId, _lastAureliaArmorId, _lastAureliaPantsId, _lastAureliaEnh);
        ShowHeroInternal(_activeHero, resetYaw: false);
        PortraitsReady?.Invoke();
    }

    private static void ReplaceTextureInDict<TKey>(Dictionary<TKey, Texture2D> dict, TKey key, Texture2D newTex)
    {
        if (dict.TryGetValue(key, out Texture2D old) && old != null)
            Destroy(old);
        dict[key] = newTex;
    }

    /// <summary>
    /// อัปเดตชุดเกราะ/กางเกง/อาวุธ/โล่บนโมเดลพรีวิว Aurelia ให้ตรงกับอุปกรณ์จริงของโปรไฟล์ที่ผู้เล่นเลือกดูอยู่
    /// </summary>
    public void ApplyAureliaLoadout(string weaponId, string shieldId, string armorId, string pantsId, int weaponEnh)
    {
        _hasExplicitAureliaLoadout = true;
        _lastAureliaWeaponId = weaponId ?? string.Empty;
        _lastAureliaShieldId = shieldId ?? string.Empty;
        _lastAureliaArmorId = armorId ?? string.Empty;
        _lastAureliaPantsId = pantsId ?? string.Empty;
        _lastAureliaEnh = weaponEnh;
        if (!_isCapturingPortraits)
            ApplyAureliaLoadoutInternal(_lastAureliaWeaponId, _lastAureliaShieldId, _lastAureliaArmorId, _lastAureliaPantsId, _lastAureliaEnh);
    }

    private void ApplyAureliaLoadoutInternal(string weaponId, string shieldId, string armorId, string pantsId, int weaponEnh)
    {
        if (!_previewModels.TryGetValue(CharacterIdentityId.Aurelia, out GameObject clone) || clone == null) return;
        var eqVis = clone.GetComponent<PlayerEquipmentVisuals>();
        if (eqVis == null) return;

        eqVis.SetManagedExternally(true);
        eqVis.ApplyLoadout(weaponId ?? string.Empty, shieldId ?? string.Empty, armorId ?? string.Empty, pantsId ?? string.Empty, weaponEnh, force: false);
        eqVis.SetCombatStance(eqVis.HasEquippedWeapon);
        SetLayerRecursively(clone, StudioPreviewLayer);
    }

    public Texture2D GetProfileSlotSnapshot(int slotIndex, CharacterIdentityId heroId)
    {
        if (heroId == CharacterIdentityId.Aurelia && _profileSlotSnapshots.TryGetValue(slotIndex, out Texture2D slotTex) && slotTex != null)
            return slotTex;
        return GetPortraitSnapshot(heroId);
    }

    public Texture2D GetPortraitSnapshot(CharacterIdentityId id)
    {
        return _portraitSnapshots.TryGetValue(id, out Texture2D tex) ? tex : null;
    }

    public void ShowHero(CharacterIdentityId id, bool resetYaw = true)
    {
        _activeHero = id;
        if (_isCapturingPortraits) return;
        ShowHeroInternal(id, resetYaw);
    }

    private void ShowHeroInternal(CharacterIdentityId id, bool resetYaw)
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
            {
                bool active = kv.Key == id;
                kv.Value.SetActive(active);
                if (active)
                    PrimePreviewAnimator(kv.Value, id);
            }
        }

        FrameCameraForHero(id, instant: resetYaw || !_cameraPoseInitialized || _isCapturingPortraits);
        UpdateRimColorForHero(id);
        if (!_isCapturingPortraits && _previewCamera != null && _renderTexture != null)
        {
            _previewCamera.targetTexture = _renderTexture;
            _renderTexture.DiscardContents(true, true);
            _previewCamera.Render();
        }
    }

    private static void PrimePreviewAnimator(GameObject clone, CharacterIdentityId id)
    {
        if (clone == null) return;
        var eqVis = clone.GetComponent<PlayerEquipmentVisuals>();
        Animator anim = (eqVis != null && eqVis.ActiveAnimator != null)
            ? eqVis.ActiveAnimator
            : clone.GetComponentInChildren<Animator>(false);
        if (anim == null) anim = clone.GetComponentInChildren<Animator>(true);
        if (anim == null || anim.runtimeAnimatorController == null) return;

        bool armedShowcase = id == CharacterIdentityId.Aurelia && eqVis != null && eqVis.HasEquippedWeapon;
        anim.applyRootMotion = false;
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        anim.updateMode = AnimatorUpdateMode.UnscaledTime;
        SafeSetBool(anim, "Grounded", true);
        SafeSetBool(anim, "SkipDraw", true);
        SafeSetBool(anim, "InCombat", armedShowcase);
        SafeSetBool(anim, "Moving", false);
        if (armedShowcase)
            anim.Play("Great Sword Idle", 0, 0.25f);
        else if (id == CharacterIdentityId.Aurelia)
            anim.Play("Unarmed Idle", 0, 0.25f);
        anim.Update(0.05f);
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
        if (_portraitCaptureRoutine != null)
        {
            StopCoroutine(_portraitCaptureRoutine);
            _portraitCaptureRoutine = null;
        }
        if (_recaptureRoutine != null)
        {
            StopCoroutine(_recaptureRoutine);
            _recaptureRoutine = null;
        }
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
        foreach (var kv in _profileSlotSnapshots)
        {
            if (kv.Value != null) Destroy(kv.Value);
        }
        _profileSlotSnapshots.Clear();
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
            foreach (var l in _studioRoot.GetComponentsInChildren<Light>(true))
            {
                if (l == null) continue;
                l.enabled = false;
                l.intensity = 0f;
                l.cullingMask = 0;
            }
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

        // 1) ถอด MonoBehaviour ทุกตัวยกเว้น PlayerEquipmentVisuals (เพื่อให้พรีวิวสวมชุดเกราะ+ดาบ+โล่ Modular จริงได้!)
        for (int pass = 0; pass < 4; pass++)
        {
            var behaviours = clone.GetComponentsInChildren<MonoBehaviour>(true);
            bool removedAny = false;
            for (int i = behaviours.Length - 1; i >= 0; i--)
            {
                var mb = behaviours[i];
                if (mb == null || mb is PlayerEquipmentVisuals) continue;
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

        var eqVis = clone.GetComponent<PlayerEquipmentVisuals>();
        bool hasModularEquipment = eqVis != null && id == CharacterIdentityId.Aurelia;

        // 3) ซ่อน Hitbox เสมอ (ถ้าเป็นตัวเก่าที่ไม่มี Modular Equipment ให้สะพายดาบกลางหลังแทน)
        foreach (var t in clone.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "WeaponHitbox" || t.name == "WeaponHitboxVisual") t.gameObject.SetActive(false);
            else if (!hasModularEquipment)
            {
                if (t.name == "Sword_Hand") t.gameObject.SetActive(false);
                else if (t.name == "Sword_Back") t.gameObject.SetActive(true);
            }
        }

        // ย้ายมาอยู่ใต้แท่นหมุนแล้วค่อยเปิดใช้งานอย่างปลอดภัย
        clone.transform.SetParent(_modelAnchor, false);
        clone.transform.localPosition = Vector3.zero;
        clone.transform.localRotation = Quaternion.identity;
        SetLayerRecursively(clone, StudioPreviewLayer);
        clone.SetActive(true);
        DestroyImmediate(stagingParent);

        // 3.5) สวมชุด/อาวุธ/โล่ของ Aurelia ตามอุปกรณ์จริงของโปรไฟล์ที่ใช้งานอยู่ (ลิงก์ตรงกับในเกมและหน้าแรก 100%)
        if (hasModularEquipment)
        {
            eqVis.SetManagedExternally(true);
            eqVis.ApplyAppearance(CharacterProfileManager.GetActiveHeroAppearanceCode(CharacterIdentityId.Aurelia), force: true);
            if (CharacterProfileManager.TryGetActiveHeroEquippedLoadout(
                    CharacterIdentityId.Aurelia,
                    out string w, out string s, out string a, out string p, out int enh))
            {
                eqVis.ApplyLoadout(w, s, a, p, enh, force: true);
            }
            else
            {
                eqVis.ApplyLoadout(string.Empty, string.Empty, string.Empty, string.Empty, 0, force: true);
            }
            eqVis.SetCombatStance(eqVis.HasEquippedWeapon);
            SetLayerRecursively(clone, StudioPreviewLayer);
        }

        foreach (var smr in clone.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (smr != null) smr.updateWhenOffscreen = true;

        // 4) ตั้งค่า Animator ให้เล่นท่าถือดาบ+โล่ OneHand_Up_Idle อย่างสง่างามด้วย UnscaledTime (ไม่ลอย ไม่ T-Pose)
        PrimePreviewAnimator(clone, id);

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

    private void FrameCameraForHero(CharacterIdentityId id, bool instant = true)
    {
        UpdateStudioCameraTransform(id, instant: instant, dt: 0f);
    }

    private void UpdateStudioCameraTransform(CharacterIdentityId id, bool instant, float dt)
    {
        if (_previewCamera == null || !_modelBounds.TryGetValue(id, out Bounds b)) return;

        float height = Mathf.Max(0.55f, b.size.y);
        float bodyWidth = Mathf.Clamp(Mathf.Max(b.size.x, b.size.z), 0.35f, height * 0.56f);
        float aspect = PreviewWidth / (float)PreviewHeight;
        float halfFovRad = PortraitFov * 0.5f * Mathf.Deg2Rad;

        // 1. ท่าเต็มตัว (Full Body): ขยายขนาดให้ใหญ่เด่นเต็มวงแหวน Astrolabe สวยพอดี ไม่เล็กจิ๋ว!
        float distByHeight = (height * 0.5f) / Mathf.Tan(halfFovRad);
        float distByWidth = (bodyWidth * 0.5f) / (Mathf.Tan(halfFovRad) * aspect);
        float fullDist = Mathf.Max(distByHeight, distByWidth) * (height > 1.3f ? 1.04f : 1.15f);
        Vector3 fullLook = new Vector3(StudioOrigin.x, b.min.y + height * 0.51f, StudioOrigin.z);
        Vector3 fullPos = fullLook + new Vector3(0f, height * 0.03f, fullDist);

        // 2. ท่าซูมใบหน้า (Zoom Face): เล็งตรงกระดูกศีรษะจริงของเพศหญิง/ชาย จัดใบหน้าและทรงผมให้อยู่กึ่งกลางวงแหวนสวยคม!
        float zoom = (_isCapturingPortraits || height <= 1.2f) ? 0f : Mathf.Clamp01(_currentZoom01);
        float headWorldY = b.min.y + height * 0.86f;
        if (_previewModels.TryGetValue(id, out GameObject model) && model != null)
        {
            var eqVis = model.GetComponent<PlayerEquipmentVisuals>();
            Transform headBone = eqVis != null ? eqVis.ActiveHeadBone : null;
            if (headBone != null) headWorldY = headBone.position.y + 0.045f;
        }
        float faceDist = (height * 0.24f) / Mathf.Tan(halfFovRad);
        Vector3 faceLook = new Vector3(StudioOrigin.x, headWorldY - 0.055f, StudioOrigin.z);
        Vector3 facePos = faceLook + new Vector3(0f, 0.01f, faceDist);

        // ไล่ระดับตำแหน่งและจุดมองอย่างนุ่มนวล (Smoothstep Ease)
        float smoothZ = zoom * zoom * (3f - 2f * zoom);
        Vector3 desiredLook = Vector3.Lerp(fullLook, faceLook, smoothZ);
        Vector3 desiredPos = Vector3.Lerp(fullPos, facePos, smoothZ);
        float curDist = Mathf.Lerp(fullDist, faceDist, smoothZ);

        if (instant || !_cameraPoseInitialized)
        {
            _curCamPos = desiredPos;
            _curLookAt = desiredLook;
            _cameraPoseInitialized = true;
        }
        else
        {
            float damp = 1f - Mathf.Exp(-11f * Mathf.Max(0.0001f, dt));
            _curCamPos = Vector3.Lerp(_curCamPos, desiredPos, damp);
            _curLookAt = Vector3.Lerp(_curLookAt, desiredLook, damp);
        }

        _previewCamera.transform.position = _curCamPos;
        _previewCamera.transform.LookAt(_curLookAt);

        // ปรับระยะไฟ Key/Fill/Rim ให้สัมพันธ์กับความสูงตัวละคร (ใบหน้าชัดและสว่างสวยทั้งตอนเต็มตัวและซูมหน้า)
        bool skillBurstActive = _skillFxRemaining > 0f;
        if (_keyLight != null)
        {
            _keyLight.transform.position = _curLookAt + new Vector3(curDist * 0.42f, height * 0.42f, curDist * 0.90f);
            if (!skillBurstActive)
                _keyLight.intensity = height < 1.2f ? 6.2f : Mathf.Lerp(15.5f, 8.5f, smoothZ);
        }
        if (_fillLight != null)
        {
            _fillLight.transform.position = _curLookAt + new Vector3(-curDist * 0.50f, height * 0.22f, curDist * 0.78f);
            _fillLight.intensity = height < 1.2f ? 2.4f : Mathf.Lerp(5.5f, 3.8f, smoothZ);
        }
        if (_rimLight != null)
        {
            _rimLight.transform.position = _curLookAt + new Vector3(-curDist * 0.62f, height * 0.42f, -curDist * 0.72f);
            if (!skillBurstActive)
                _rimLight.intensity = height < 1.2f ? 4.8f : Mathf.Lerp(10.0f, 6.2f, smoothZ);
        }
    }

    private void UpdateRimColorForHero(CharacterIdentityId id)
    {
        if (_rimLight == null) return;
        _rimLight.color = id == CharacterIdentityId.Elara
            ? new Color(0.42f, 0.82f, 1.00f, 1f)
            : new Color(1.00f, 0.62f, 0.28f, 1f);
    }

    private Texture2D RenderPortraitTexture(CharacterIdentityId id)
    {
        if (_previewCamera == null || _renderTexture == null || !_previewModels.ContainsKey(id)) return null;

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

        FrameCameraForHero(id);
        return tex;
    }

    private static Bounds ComputeVisualBounds(GameObject root)
    {
        var rends = root.GetComponentsInChildren<Renderer>(true);
        Bounds total = new Bounds(root.transform.position + Vector3.up * 0.9f, new Vector3(0.6f, 1.8f, 0.5f));
        bool hasAny = false;
        for (int i = 0; i < rends.Length; i++)
        {
            Renderer r = rends[i];
            if (r == null || !r.gameObject.activeInHierarchy) continue;
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
            // ไม่นับขอบเขตของอาวุธ/โล่/ปีกแฟชั่นที่ยื่นออกด้านข้าง เพื่อไม่ให้กล้องถอยไกลจนตัวละครดูเล็ก!
            if (IsAttachmentBoundsIgnored(r.transform)) continue;
            if (!hasAny) { total = r.bounds; hasAny = true; }
            else total.Encapsulate(r.bounds);
        }
        return total;
    }

    private static bool IsAttachmentBoundsIgnored(Transform t)
    {
        while (t != null)
        {
            string n = t.name;
            if (n.StartsWith("EquippedWeapon", StringComparison.OrdinalIgnoreCase)
                || n.StartsWith("EquippedShield", StringComparison.OrdinalIgnoreCase)
                || n.StartsWith("Fashion_", StringComparison.OrdinalIgnoreCase)
                || n.Equals("Sword_Hand", StringComparison.OrdinalIgnoreCase)
                || n.Equals("Sword_Back", StringComparison.OrdinalIgnoreCase)
                || n.Equals("Shield_Hand", StringComparison.OrdinalIgnoreCase)
                || n.Equals("BackFashion_Socket", StringComparison.OrdinalIgnoreCase))
                return true;
            t = t.parent;
        }
        return false;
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
/// ตัวรับการลากเมาส์และลูกกลิ้งเมาส์บนภาพ 3D RawImage เพื่อหมุนดูโมเดลตัวละคร 360° และซูมเข้า-ออกอย่างนุ่มนวล
/// </summary>
public sealed class CharacterPreviewDragHandler : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler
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

    public void OnScroll(PointerEventData eventData)
    {
        if (studio == null) return;
        float dy = eventData.scrollDelta.y;
        if (Mathf.Abs(dy) > 0.01f)
            studio.AddScrollZoom(dy);
    }
}
