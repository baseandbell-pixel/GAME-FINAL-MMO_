using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// สตูดิโอเรนเดอร์โมเดลปลา 3D จริงสำหรับสมุดสะสมปลา (Fishpedia):
///   - ถ้าปลานั้นยังไม่เคยตกได้ (discovered == false) จะเปลี่ยนวัสดุโมเดลเป็น "เงาสีดำสนิท" (Silhouette)
///   - ถ้าเคยตกได้แล้ว (discovered == true) จะแสดงโมเดล 3D สีสันจริงครบถ้วน พร้อมหมุนโชว์ 360 องศาในหน้าบันทึกรายละเอียด
///   - ใช้ PreviewLayer แยก (Layer 30) + Render() แบบ Manual เพื่อความเข้ากันได้ 100% กับ URP และประหยัด FPS (0 overhead เมื่อปิดสมุด)
/// </summary>
[DisallowMultipleComponent]
public sealed class FishpediaPreviewStudio : MonoBehaviour
{
    public const int FishPreviewLayer = 30;
    private const float StudioOffsetX = 4800f;

    public static FishpediaPreviewStudio Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    public static FishpediaPreviewStudio EnsureExists()
    {
        if (Instance != null) return Instance;
        var go = new GameObject("FishpediaPreviewStudio");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<FishpediaPreviewStudio>();
        return Instance;
    }

    public RenderTexture LiveTexture => _liveRt;

    private Camera _cam;
    private Light _keyLight;
    private Light _rimLight;
    private Transform _stageAnchor;
    private RenderTexture _liveRt;
    private RenderTexture _thumbRt;
    private GameObject _activeFishInstance;
    private string _activeFishId = "";
    private bool _activeDiscovered;
    private bool _liveActive;
    private bool _fogWasEnabled;
    private float _spinYaw = 28f;

    private Material _silhouetteMat;
    private readonly Dictionary<string, Texture2D> _thumbCache = new Dictionary<string, Texture2D>(32);

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        transform.position = new Vector3(StudioOffsetX, 220f, 0f);
        SetupStudio();
        RenderPipelineManager.beginCameraRendering += OnBeginCamRender;
        RenderPipelineManager.endCameraRendering += OnEndCamRender;
    }

    private void OnDestroy()
    {
        RenderPipelineManager.beginCameraRendering -= OnBeginCamRender;
        RenderPipelineManager.endCameraRendering -= OnEndCamRender;
        ClearActiveLiveModel();
        ClearThumbCache();
        if (_liveRt != null) { _liveRt.Release(); Destroy(_liveRt); }
        if (_thumbRt != null) { _thumbRt.Release(); Destroy(_thumbRt); }
        if (_silhouetteMat != null) Destroy(_silhouetteMat);
        if (Instance == this) Instance = null;
    }

    public void SetLivePreview(string fishId, bool discovered)
    {
        _liveActive = true;
        if (_activeFishId == fishId && _activeDiscovered == discovered && _activeFishInstance != null)
            return;

        _activeFishId = fishId ?? "";
        _activeDiscovered = discovered;
        ClearActiveLiveModel();

        _activeFishInstance = SpawnNormalizedFish(_activeFishId, _activeDiscovered);
    }

    public void StopLivePreview()
    {
        _liveActive = false;
        ClearActiveLiveModel();
        _activeFishId = "";
    }

    public void InvalidateThumbnail(string fishId)
    {
        if (string.IsNullOrEmpty(fishId)) return;
        string k0 = fishId + "_0";
        string k1 = fishId + "_1";
        if (_thumbCache.TryGetValue(k0, out var t0) && t0 != null) Destroy(t0);
        if (_thumbCache.TryGetValue(k1, out var t1) && t1 != null) Destroy(t1);
        _thumbCache.Remove(k0);
        _thumbCache.Remove(k1);
    }

    public Texture2D GetOrRenderThumbnail(string fishId, bool discovered)
    {
        if (string.IsNullOrEmpty(fishId)) return Texture2D.blackTexture;
        string key = fishId + (discovered ? "_1" : "_0");
        if (_thumbCache.TryGetValue(key, out Texture2D cached) && cached != null)
            return cached;

        // ซ่อนตัวโชว์หลักชั่วคราวขณะถ่ายรูปไอคอนลง ThumbCache
        bool prevModelVisible = _activeFishInstance != null && _activeFishInstance.activeSelf;
        if (_activeFishInstance != null) _activeFishInstance.SetActive(false);

        GameObject tempFish = SpawnNormalizedFish(fishId, discovered);
        if (tempFish != null)
            tempFish.transform.localRotation = Quaternion.Euler(6f, 40f, 0f);

        if (_keyLight != null) _keyLight.enabled = discovered;
        if (_rimLight != null) _rimLight.enabled = discovered;

        _cam.targetTexture = _thumbRt;
        RenderTexture prevActive = RenderTexture.active;
        RenderTexture.active = _thumbRt;
        GL.Clear(true, true, Color.clear);
        _cam.Render();

        var tex = new Texture2D(_thumbRt.width, _thumbRt.height, TextureFormat.RGBA32, false);
        tex.ReadPixels(new Rect(0, 0, _thumbRt.width, _thumbRt.height), 0, 0);
        tex.Apply(false, true);
        RenderTexture.active = prevActive;

        if (_keyLight != null) _keyLight.enabled = false;
        if (_rimLight != null) _rimLight.enabled = false;
        // ใช้ DestroyImmediate เพื่อลบโมเดลปลาชั่วคราวทิ้งทันทีก่อนเรนเดอร์ช่องถัดไปในลูปเดียวกัน (กันปลาซ้อนกันในรูป!)
        if (tempFish != null)
        {
            tempFish.SetActive(false);
            DestroyImmediate(tempFish);
        }
        if (_activeFishInstance != null) _activeFishInstance.SetActive(prevModelVisible);

        _thumbCache[key] = tex;
        return tex;
    }

    private void Update()
    {
        if (!_liveActive || _activeFishInstance == null) return;
        _spinYaw += Time.unscaledDeltaTime * 34f;
        _activeFishInstance.transform.localRotation = Quaternion.Euler(5f, _spinYaw, 0f);
    }

    private void LateUpdate()
    {
        if (!_liveActive || _cam == null || _liveRt == null || _activeFishInstance == null)
            return;

        if (_keyLight != null) _keyLight.enabled = _activeDiscovered;
        if (_rimLight != null) _rimLight.enabled = _activeDiscovered;

        _cam.targetTexture = _liveRt;
        RenderTexture prevA = RenderTexture.active;
        RenderTexture.active = _liveRt;
        GL.Clear(true, true, Color.clear);
        RenderTexture.active = prevA;
        _cam.Render();

        if (_keyLight != null) _keyLight.enabled = false;
        if (_rimLight != null) _rimLight.enabled = false;
    }

    private void SetupStudio()
    {
        var anchorGo = new GameObject("FishStageAnchor");
        anchorGo.layer = FishPreviewLayer;
        anchorGo.transform.SetParent(transform, false);
        anchorGo.transform.localPosition = new Vector3(0f, 0f, 2.3f);
        _stageAnchor = anchorGo.transform;

        var camGo = new GameObject("FishStudioCam");
        camGo.layer = FishPreviewLayer;
        camGo.transform.SetParent(transform, false);
        camGo.transform.localPosition = new Vector3(0f, 0.08f, 0f);
        camGo.transform.LookAt(_stageAnchor.position, Vector3.up);

        _cam = camGo.AddComponent<Camera>();
        _cam.enabled = false;
        _cam.clearFlags = CameraClearFlags.SolidColor;
        _cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        _cam.cullingMask = 1 << FishPreviewLayer;
        _cam.nearClipPlane = 0.05f;
        _cam.farClipPlane = 20f;
        _cam.fieldOfView = 34f;
        _cam.allowHDR = false;
        _cam.allowMSAA = false;

        var urp = camGo.AddComponent<UniversalAdditionalCameraData>();
        urp.renderPostProcessing = false;
        urp.renderShadows = false;
        urp.requiresColorOption = CameraOverrideOption.Off;
        urp.requiresDepthOption = CameraOverrideOption.Off;

        _keyLight = AddStudioLight("FishKeyLight", camGo.transform, new Vector3(1.4f, 1.8f, 0.8f), new Color(1f, 0.96f, 0.88f, 1f), 4.6f);
        _rimLight = AddStudioLight("FishRimLight", camGo.transform, new Vector3(-1.5f, 0.6f, 2.0f), new Color(0.55f, 0.88f, 1f, 1f), 3.4f);

        _liveRt = new RenderTexture(320, 220, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1, name = "FishpediaLiveRT" };
        _liveRt.Create();

        _thumbRt = new RenderTexture(128, 96, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1, name = "FishpediaThumbRT" };
        _thumbRt.Create();

        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Sprites/Default");
        _silhouetteMat = new Material(unlit) { color = new Color(0.03f, 0.03f, 0.04f, 1f) };
    }

    private static Light AddStudioLight(string name, Transform parent, Vector3 pos, Color col, float intensity)
    {
        var go = new GameObject(name);
        go.layer = FishPreviewLayer;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = col;
        l.intensity = intensity;
        l.range = 15f;
        l.cullingMask = 1 << FishPreviewLayer;
        l.shadows = LightShadows.None;
        l.enabled = false;
        return l;
    }

    private GameObject SpawnNormalizedFish(string fishId, bool discovered)
    {
        // ห่อโมเดลไว้ใน Pivot กลาง (_stageAnchor = 0,0,0) เพื่อให้ปลาทุกตัว (รวมถึงโมเดลที่ Origin เยื้องไกลอย่าง Alien fish) หมุนอยู่กลางกรอบเสมอ!
        GameObject pivotWrapper = new GameObject($"FishSpinPivot_{fishId}");
        pivotWrapper.layer = FishPreviewLayer;
        pivotWrapper.transform.SetParent(_stageAnchor, false);
        pivotWrapper.transform.localPosition = Vector3.zero;
        pivotWrapper.transform.localRotation = Quaternion.identity;
        pivotWrapper.transform.localScale = Vector3.one;

        GameObject prefab = FishingAssetCatalog.ResolveFishPrefab(fishId);
        GameObject inst;
        if (prefab != null)
        {
            inst = Instantiate(prefab, pivotWrapper.transform);
        }
        else
        {
            inst = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            inst.transform.SetParent(pivotWrapper.transform, false);
            inst.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        }

        foreach (Collider c in inst.GetComponentsInChildren<Collider>(true)) Destroy(c);
        foreach (Rigidbody rb in inst.GetComponentsInChildren<Rigidbody>(true)) Destroy(rb);
        foreach (Animator anim in inst.GetComponentsInChildren<Animator>(true)) anim.enabled = false;

        SetLayerRecursive(inst, FishPreviewLayer);

        // จัดศูนย์กลางและสเกลโมเดลปลาให้อยู่พอดีกรอบกล้องและศูนย์กลางทับกับ pivotWrapper เป๊ะ 100%
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = Quaternion.identity;
        inst.transform.localScale = Vector3.one;

        Bounds b = new Bounds(inst.transform.position, Vector3.zero);
        bool anyR = false;
        foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null) continue;
            r.shadowCastingMode = ShadowCastingMode.Off;
            if (!discovered)
            {
                int count = Mathf.Max(1, r.sharedMaterials.Length);
                Material[] blackMats = new Material[count];
                for (int m = 0; m < count; m++) blackMats[m] = _silhouetteMat;
                r.sharedMaterials = blackMats;
            }
            if (!anyR) { b = r.bounds; anyR = true; }
            else b.Encapsulate(r.bounds);
        }

        if (anyR)
        {
            float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (maxDim > 0.0001f)
            {
                float sc = Mathf.Clamp(1.18f / maxDim, 0.01f, 80f);
                inst.transform.localScale = Vector3.one * sc;
            }

            // คำนวณศูนย์กลางใหม่หลังปรับขนาดเพื่อย้ายเนื้อโมเดลมาทับจุดหมุน pivotWrapper.position
            Bounds nb = new Bounds(pivotWrapper.transform.position, Vector3.zero);
            bool any2 = false;
            foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                if (!any2) { nb = r.bounds; any2 = true; }
                else nb.Encapsulate(r.bounds);
            }
            if (any2)
                inst.transform.position += (pivotWrapper.transform.position - nb.center);
        }

        return pivotWrapper;
    }

    private void ClearActiveLiveModel()
    {
        if (_activeFishInstance != null)
        {
            Destroy(_activeFishInstance);
            _activeFishInstance = null;
        }
    }

    private void ClearThumbCache()
    {
        foreach (var kv in _thumbCache)
        {
            if (kv.Value != null) Destroy(kv.Value);
        }
        _thumbCache.Clear();
    }

    private static void SetLayerRecursive(GameObject go, int layer)
    {
        go.layer = layer;
        foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
            t.gameObject.layer = layer;
    }

    private void OnBeginCamRender(ScriptableRenderContext ctx, Camera cam)
    {
        if (cam != _cam) return;
        _fogWasEnabled = RenderSettings.fog;
        if (_fogWasEnabled) RenderSettings.fog = false;
    }

    private void OnEndCamRender(ScriptableRenderContext ctx, Camera cam)
    {
        if (cam != _cam) return;
        if (_fogWasEnabled) RenderSettings.fog = true;
    }
}
