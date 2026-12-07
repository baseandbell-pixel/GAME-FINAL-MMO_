using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// ตัวประกอบเอฟเฟค 3D Unity VFX ระดับพรีเมียมสำหรับคันเบ็ดตกปลา:
///   - Tier 0 (Common): ละอองออร่าไหลตามลำตัวเบ็ด + แสงปลายเบ็ด
///   - Tier 1 (Rare): เกลียวหางแสง 2 เส้น + ผลึกคริสตัลหมุน + PointLight + พาร์ติเคิลเสริม
///   - Tier 2 (Epic): วงแหวนศักดิ์สิทธิ์ 3D หมุนวน + มณีคู่ 2 ดวง + เกลียวแสง 3 เส้น + ประกายแตกตัว
///   - Tier 3 (Mythic): วงแหวนดาราจักรคู่ 2 แกน + อัญมณี 3 ดวง + มังกร/แสงดาว 4 เกลียว + พาร์ติเคิล 4 ชั้น + คลื่นกระแทก Shockwave!
/// ปลอดภัย 100% บน URP & Standalone Build (Sprites/Default + UrpMaterialHelper + Zero-GC Emit/Pooling)
/// </summary>
[DisallowMultipleComponent]
public sealed class FishingRodVfxAssembler : MonoBehaviour
{
    private static readonly Dictionary<RodVfxShapeKind, Texture2D> s_shapeTextures = new Dictionary<RodVfxShapeKind, Texture2D>(8);
    private static readonly Dictionary<RodVfxShapeKind, Material> s_shapeMaterials = new Dictionary<RodVfxShapeKind, Material>(8);
    private static Material s_trailMaterial;
    private static Mesh s_sharedRingInner;
    private static Mesh s_sharedRingOuter;
    private static Mesh s_sharedRingThird;
    private static Mesh s_sharedRingShockwave;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_shapeTextures.Clear();
        s_shapeMaterials.Clear();
        s_trailMaterial = null;
        s_sharedRingInner = null;
        s_sharedRingOuter = null;
        s_sharedRingThird = null;
        s_sharedRingShockwave = null;
    }

    private Transform _gripAnchor;
    private Transform _tipAnchor;
    private string _activeVfxId = string.Empty;
    private int _activeFallbackTier = -1;
    private FishingRodVfxSpec _activeSpec;
    private float _cachedRodLen = 1.6f;
    private float _lastAppliedShaftLen = -1f;
    private bool _isLocalOwner = true;
    private bool _culledByDistance;

    private GameObject _vfxRoot;
    private ParticleSystem _shaftPs;
    private ParticleSystem _tipCorePs;
    private ParticleSystem _cascadePs;
    private ParticleSystem _burstPs;

    private Transform _orbitPivot;
    private Transform _haloRingInner;
    private Transform _haloRingOuter;
    private Transform _haloRingThird;
    private readonly List<Transform> _orbiters = new List<Transform>(4);
    private readonly List<Transform> _crystals = new List<Transform>(4);
    private readonly List<TrailRenderer> _trails = new List<TrailRenderer>(4);

    // Zero-GC Expanding Shockwave Ring for Cast & Catch Bursts
    private GameObject _shockwaveGo;
    private Renderer _shockwaveRend;
    private Material _ringMatPrimary;
    private Material _ringMatSecondary;
    private Material _crystalMat;
    private Material _shockwaveMat;
    private float _shockwaveAge = -1f;
    private float _shockwaveDuration = 0.45f;
    private float _shockwaveMaxScale = 1.6f;

    private Light _tipLight;
    private float _baseLightIntensity;
    private float _orbitAngle;

    public void ConfigureAnchors(Transform gripAnchor, Transform tipAnchor)
    {
        _gripAnchor = gripAnchor != null ? gripAnchor : transform;
        _tipAnchor = tipAnchor != null ? tipAnchor : transform;
        var combat = GetComponentInParent<PlayerCombat>();
        _isLocalOwner = combat == null || combat.IsLocallyControlled;
        SyncAnchors();
    }

    public void ApplyEffect(string vfxId, int rodTier)
    {
        FishingRodVfxSpec spec = !string.IsNullOrEmpty(vfxId) ? FishingRodVfxCatalog.Get(vfxId) : null;
        string targetKey = spec != null ? spec.vfxId : $"__default_t{rodTier}";
        if (string.Equals(_activeVfxId, targetKey, StringComparison.Ordinal))
            return;

        _activeVfxId = targetKey;
        _activeFallbackTier = rodTier;
        _activeSpec = spec ?? BuildTierDefaultFallbackSpec(rodTier);
        RebuildVisualHierarchy();
    }

    public void SetVisible(bool visible)
    {
        if (_vfxRoot != null && _vfxRoot.activeSelf != visible)
        {
            _vfxRoot.SetActive(visible);
            if (visible)
            {
                for (int i = 0; i < _trails.Count; i++)
                {
                    if (_trails[i] != null) _trails[i].Clear();
                }
            }
            else
            {
                _shockwaveAge = -1f;
                if (_shockwaveGo != null && _shockwaveGo.activeSelf)
                    _shockwaveGo.SetActive(false);
            }
        }
    }

    public void TriggerCastBurst()
    {
        if (_activeSpec == null || _culledByDistance) return;
        int tier = Mathf.Clamp(_activeSpec.recommendedTier, 0, 4);
        if (_burstPs != null)
            _burstPs.Emit(10 + tier * 7);
        TriggerShockwave(0.42f, 0.78f + tier * 0.36f);
    }

    public void TriggerCatchBurst()
    {
        if (_activeSpec == null || _culledByDistance) return;
        int tier = Mathf.Clamp(_activeSpec.recommendedTier, 0, 4);
        if (_burstPs != null)
            _burstPs.Emit(16 + tier * 9);
        if (_cascadePs != null)
            _cascadePs.Emit(8 + tier * 6);
        TriggerShockwave(0.55f, 1.15f + tier * 0.48f);
    }

    private void TriggerShockwave(float duration, float maxScale)
    {
        if (_shockwaveGo == null || _activeSpec == null || _activeSpec.recommendedTier <= 0) return;
        _shockwaveGo.SetActive(true);
        _shockwaveAge = 0f;
        _shockwaveDuration = duration;
        _shockwaveMaxScale = maxScale;
        _shockwaveGo.transform.localScale = Vector3.one * 0.12f;
    }

    private void LateUpdate()
    {
        if (_vfxRoot == null || _activeSpec == null)
            return;

        // คัลเอฟเฟคคันเบ็ดผู้เล่นคนอื่นที่อยู่ไกล (> 24m) หรืออยู่นอกมุมกล้อง เพื่อรักษา FPS สูงตลอดเวลา!
        if (!_isLocalOwner && _tipAnchor != null)
        {
            bool visibleInRange = MultiplayerPerformanceManager.IsWithinDistanceAndView(_tipAnchor.position, 24f * 24f, 16f);
            if (!visibleInRange)
            {
                if (!_culledByDistance)
                {
                    _culledByDistance = true;
                    if (_vfxRoot.activeSelf) _vfxRoot.SetActive(false);
                }
                return;
            }
            if (_culledByDistance)
            {
                _culledByDistance = false;
                _vfxRoot.SetActive(true);
            }
        }

        if (!_vfxRoot.activeInHierarchy)
            return;

        SyncAnchors();

        float dt = Time.deltaTime;
        float t = Time.time;
        int tier = Mathf.Clamp(_activeSpec.recommendedTier, 0, 4);

        // 1. Rotate Orbital Ribbons & Helical Dragon/Comet Trails
        if (_orbitPivot != null)
        {
            float spd = _activeSpec.motionKind switch
            {
                RodVfxMotionKind.ImperialDragon => 280f,
                RodVfxMotionKind.StormCrackling => 340f,
                RodVfxMotionKind.CelestialHalo => 210f,
                RodVfxMotionKind.HelixOrbit => 225f,
                _ => 105f
            };
            _orbitAngle += dt * spd;
            _orbitPivot.localRotation = Quaternion.Euler(0f, 0f, _orbitAngle);

            float baseRad = 0.085f + tier * 0.032f;
            bool isDragon = _activeSpec.motionKind == RodVfxMotionKind.ImperialDragon;
            float zSpan = isDragon ? Mathf.Min(0.80f, _cachedRodLen * 0.42f) : (0.10f + tier * 0.08f);

            for (int i = 0; i < _orbiters.Count; i++)
            {
                Transform orb = _orbiters[i];
                if (orb == null) continue;
                float phase = _orbitAngle * Mathf.Deg2Rad + i * (Mathf.PI * 2f / Mathf.Max(1, _orbiters.Count));
                float r = baseRad + Mathf.Sin(phase * 2.0f + t * 2.2f) * (0.022f + tier * 0.010f);
                float axial = isDragon
                    ? -Mathf.PingPong(t * 0.65f + i * 0.35f, zSpan)
                    : Mathf.Sin(t * 4.2f + i * 1.57f) * zSpan;
                orb.localPosition = new Vector3(Mathf.Cos(phase) * r, Mathf.Sin(phase) * r, axial);
            }
        }

        // 2. Rotate 3D Sacred Rings & Crystal Satellites around Tip (Tier 2..4)
        if (_haloRingInner != null)
            _haloRingInner.localRotation = Quaternion.Euler(Mathf.Sin(t * 1.9f) * 24f, t * 95f, t * 140f);
        if (_haloRingOuter != null)
            _haloRingOuter.localRotation = Quaternion.Euler(90f + Mathf.Cos(t * 1.5f) * 28f, -t * 115f, -t * 75f);
        if (_haloRingThird != null)
            _haloRingThird.localRotation = Quaternion.Euler(45f + Mathf.Sin(t * 2.3f) * 32f, t * 135f, -t * 165f);

        for (int c = 0; c < _crystals.Count; c++)
        {
            Transform cr = _crystals[c];
            if (cr == null) continue;
            float ang = t * (2.6f + tier * 0.45f) + c * (Mathf.PI * 2f / Mathf.Max(1, _crystals.Count));
            float rad = 0.14f + tier * 0.045f;
            float bob = Mathf.Cos(t * 3.8f + c * 1.2f) * 0.045f;
            cr.localPosition = new Vector3(Mathf.Cos(ang) * rad, Mathf.Sin(ang) * rad, bob);
            cr.localRotation = Quaternion.Euler(t * 90f, t * 140f + c * 60f, 45f);
        }

        // 3. Expanding Shockwave Ring Animation
        if (_shockwaveAge >= 0f && _shockwaveGo != null)
        {
            _shockwaveAge += dt;
            float n = Mathf.Clamp01(_shockwaveAge / Mathf.Max(0.05f, _shockwaveDuration));
            float sc = Mathf.Lerp(0.14f, _shockwaveMaxScale, 1f - Mathf.Pow(1f - n, 2.2f));
            _shockwaveGo.transform.localScale = Vector3.one * sc;
            if (_shockwaveMat != null)
            {
                Color c = Color.Lerp(_activeSpec.primaryColor, _activeSpec.tipGlowColor, n);
                c.a = (1f - n) * 0.85f;
                _shockwaveMat.color = c;
                if (_shockwaveMat.HasProperty("_BaseColor")) _shockwaveMat.SetColor("_BaseColor", c);
            }
            if (_shockwaveAge >= _shockwaveDuration)
            {
                _shockwaveAge = -1f;
                _shockwaveGo.SetActive(false);
            }
        }

        // 4. Tip PointLight Pulse
        if (_tipLight != null)
        {
            float spd = _activeSpec.motionKind == RodVfxMotionKind.StormCrackling ? 22f : 5.2f;
            float pulse = 1f + Mathf.Sin(t * spd) * 0.28f;
            _tipLight.intensity = _baseLightIntensity * pulse;
        }
    }

    private void OnDestroy()
    {
        CleanupDynamicObjectsAndMaterials();
    }

    private void CleanupDynamicObjectsAndMaterials()
    {
        _orbiters.Clear();
        _crystals.Clear();
        _trails.Clear();
        _haloRingInner = null;
        _haloRingOuter = null;
        _haloRingThird = null;
        _shockwaveGo = null;
        _shockwaveRend = null;
        _shockwaveAge = -1f;
        _lastAppliedShaftLen = -1f;

        if (_vfxRoot != null)
        {
            Destroy(_vfxRoot);
            _vfxRoot = null;
        }
        if (_ringMatPrimary != null) { Destroy(_ringMatPrimary); _ringMatPrimary = null; }
        if (_ringMatSecondary != null) { Destroy(_ringMatSecondary); _ringMatSecondary = null; }
        if (_crystalMat != null) { Destroy(_crystalMat); _crystalMat = null; }
        if (_shockwaveMat != null) { Destroy(_shockwaveMat); _shockwaveMat = null; }
    }

    private void SyncAnchors()
    {
        if (_vfxRoot == null || _tipAnchor == null) return;
        _vfxRoot.transform.position = _tipAnchor.position;

        if (_gripAnchor != null && _gripAnchor != _tipAnchor)
        {
            Vector3 dir = _tipAnchor.position - _gripAnchor.position;
            float len = dir.magnitude;
            if (len > 0.05f)
            {
                _cachedRodLen = Mathf.Clamp(len, 0.5f, 3.0f);
                _vfxRoot.transform.rotation = Quaternion.LookRotation(dir / len, transform.up);
                // อัปเดต Shape Length ของ ParticleSystem เฉพาะเมื่อความยาวเบ็ดเปลี่ยนจริง (ลด CPU overhead ทุกเฟรม!)
                if (_shaftPs != null && Mathf.Abs(_cachedRodLen - _lastAppliedShaftLen) > 0.05f)
                {
                    _lastAppliedShaftLen = _cachedRodLen;
                    var shape = _shaftPs.shape;
                    float rodSpan = Mathf.Clamp(_cachedRodLen * 0.78f, 0.40f, 2.3f);
                    shape.length = rodSpan;
                    _shaftPs.transform.localPosition = new Vector3(0f, 0f, -rodSpan * 0.88f);
                }
            }
        }
    }

    private void RebuildVisualHierarchy()
    {
        CleanupDynamicObjectsAndMaterials();

        if (_activeSpec == null || _activeFallbackTier < 0)
            return;

        _vfxRoot = new GameObject($"RodVfx_{_activeSpec.vfxId}");
        _vfxRoot.transform.SetParent(transform, false);
        SyncAnchors();

        Material psMat = GetOrCreateShapeMaterial(_activeSpec.shapeKind);
        Material sparkMat = GetOrCreateShapeMaterial(RodVfxShapeKind.FourPointStar);
        int tier = Mathf.Clamp(_activeSpec.recommendedTier, 0, 4);
        float density = MultiplayerPerformanceManager.GetParticleDensityMultiplier();
        if (!_isLocalOwner) density *= 0.65f;

        // Layer 1: Shaft Ambient Flow (GPU-Optimized: ลด Overdraw แต่สว่างคมชัด!)
        float shaftRate = Mathf.Clamp(_activeSpec.emitRate * 0.42f, 4f, 12f + tier * 2.8f) * density;
        _shaftPs = CreateConfiguredParticleSystem(
            "ShaftAmbientPS", _vfxRoot.transform, psMat,
            duration: 1.4f, loop: true,
            minLifetime: 0.42f, maxLifetime: 0.82f,
            minSpeed: 0.14f, maxSpeed: 0.48f + tier * 0.16f,
            minSize: _activeSpec.tipScale * 0.52f, maxSize: _activeSpec.tipScale * 1.05f,
            c1: _activeSpec.primaryColor, c2: _activeSpec.secondaryColor,
            rateOverTime: shaftRate,
            shapeType: ParticleSystemShapeType.Cone,
            radius: 0.052f + tier * 0.018f,
            angle: 14f + tier * 4f,
            gravity: _activeSpec.shapeKind == RodVfxShapeKind.BlossomPetal ? 0.10f : -0.14f,
            stretchBillboard: _activeSpec.shapeKind == RodVfxShapeKind.SparkStreak,
            maxParticles: 24 + tier * 6);

        // Layer 2: Tip Core Supernova / Aura Glow
        _tipCorePs = CreateConfiguredParticleSystem(
            "TipCoreAuraPS", _vfxRoot.transform, psMat,
            duration: 1.0f, loop: true,
            minLifetime: 0.30f, maxLifetime: 0.62f,
            minSpeed: 0.08f, maxSpeed: 0.30f + tier * 0.14f,
            minSize: _activeSpec.tipScale * 0.85f, maxSize: _activeSpec.tipScale * 1.55f,
            c1: _activeSpec.tipGlowColor, c2: _activeSpec.primaryColor,
            rateOverTime: (5.5f + tier * 3.0f) * density,
            shapeType: ParticleSystemShapeType.Sphere,
            radius: 0.060f + tier * 0.022f,
            angle: 28f,
            gravity: -0.04f,
            stretchBillboard: false,
            maxParticles: 18 + tier * 4);

        // Layer 3 (Tier 2..4): Radial Falling Starlight / Flame Cascade Emitter
        if (tier >= 2)
        {
            _cascadePs = CreateConfiguredParticleSystem(
                "TipCascadeSparkPS", _vfxRoot.transform, sparkMat,
                duration: 1.1f, loop: true,
                minLifetime: 0.45f, maxLifetime: 0.88f,
                minSpeed: 0.42f + tier * 0.18f, maxSpeed: 0.95f + tier * 0.28f,
                minSize: _activeSpec.tipScale * 0.44f, maxSize: _activeSpec.tipScale * 0.96f,
                c1: _activeSpec.secondaryColor, c2: _activeSpec.tipGlowColor,
                rateOverTime: (7.5f + (tier - 1) * 4.2f) * density,
                shapeType: ParticleSystemShapeType.Sphere,
                radius: 0.09f + tier * 0.032f,
                angle: 42f,
                gravity: 0.20f,
                stretchBillboard: tier >= 3 && _activeSpec.motionKind == RodVfxMotionKind.StormCrackling,
                maxParticles: 22 + tier * 6);
        }

        // Layer 4: Cast/Catch Action Burst Emitter
        _burstPs = CreateConfiguredParticleSystem(
            "RodActionBurstPS", _vfxRoot.transform, psMat,
            duration: 0.70f, loop: false,
            minLifetime: 0.38f, maxLifetime: 0.80f,
            minSpeed: 1.40f + tier * 0.45f, maxSpeed: 2.90f + tier * 0.70f,
            minSize: _activeSpec.tipScale * 0.90f, maxSize: _activeSpec.tipScale * 1.95f,
            c1: _activeSpec.primaryColor, c2: _activeSpec.tipGlowColor,
            rateOverTime: 0f,
            shapeType: ParticleSystemShapeType.Sphere,
            radius: 0.09f + tier * 0.032f,
            angle: 38f,
            gravity: 0.22f,
            stretchBillboard: _activeSpec.shapeKind == RodVfxShapeKind.SparkStreak,
            maxParticles: 44);
        _burstPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        // Layer 5: Multi-Helix Gradient Trail Ribbons (Optimized Vertex Distance + Zero Cap Verts!)
        if (_activeSpec.trailCount > 0)
        {
            var pivotGo = new GameObject("RodOrbitTrails");
            pivotGo.transform.SetParent(_vfxRoot.transform, false);
            pivotGo.transform.localPosition = Vector3.zero;
            _orbitPivot = pivotGo.transform;

            Material trailMat = GetOrCreateTrailMaterial();
            int maxTrails = !_isLocalOwner ? 2 : (MultiplayerPerformanceManager.CurrentPreset == PerformanceQualityPreset.Low ? 2 : 4);
            int count = Mathf.Clamp(_activeSpec.trailCount, 1, maxTrails);
            for (int i = 0; i < count; i++)
            {
                var orbGo = new GameObject($"OrbTrail_{i}");
                orbGo.transform.SetParent(_orbitPivot, false);
                _orbiters.Add(orbGo.transform);

                var tr = orbGo.AddComponent<TrailRenderer>();
                tr.sharedMaterial = trailMat;
                tr.time = 0.22f + tier * 0.045f;
                tr.startWidth = 0.024f + tier * 0.008f;
                tr.endWidth = 0.002f;
                tr.minVertexDistance = 0.055f;
                tr.numCapVertices = 0;
                tr.shadowCastingMode = ShadowCastingMode.Off;
                tr.receiveShadows = false;

                Color cA = (i % 2 == 0) ? _activeSpec.primaryColor : _activeSpec.secondaryColor;
                Color cB = _activeSpec.tipGlowColor;
                cA.a = 0.94f;
                cB.a = 0f;
                var grad = new Gradient();
                grad.SetKeys(
                    new[] { new GradientColorKey(cA, 0f), new GradientColorKey(_activeSpec.tipGlowColor, 0.45f), new GradientColorKey(cB, 1f) },
                    new[] { new GradientAlphaKey(0.94f, 0f), new GradientAlphaKey(0.60f, 0.50f), new GradientAlphaKey(0f, 1f) });
                tr.colorGradient = grad;
                _trails.Add(tr);
            }
        }

        // Layer 6: 3D Glowing Orbiting Crystal Satellites (Tier 1: 1, Tier 2: 2, Tier 3: 3, Tier 4 Mystic: 4!)
        int cryCount = Mathf.Clamp(_activeSpec.crystalCount, 0, 4);
        if (cryCount > 0)
        {
            Material transMat = UrpMaterialHelper.GetUnlitTransparentMaterial();
            if (transMat != null)
            {
                _crystalMat = new Material(transMat) { color = _activeSpec.tipGlowColor };
                UrpMaterialHelper.ConfigureUrpTransparent(_crystalMat);
            }
            for (int c = 0; c < cryCount; c++)
            {
                var gem = GameObject.CreatePrimitive(PrimitiveType.Cube);
                gem.name = $"OrbitCrystal_{c}";
                Destroy(gem.GetComponent<Collider>());
                gem.transform.SetParent(_vfxRoot.transform, false);
                float gSz = 0.025f + tier * 0.007f;
                gem.transform.localScale = new Vector3(gSz, gSz * 1.55f, gSz);
                var r = gem.GetComponent<Renderer>();
                if (r != null)
                {
                    if (_crystalMat != null) r.sharedMaterial = _crystalMat;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = false;
                }
                _crystals.Add(gem.transform);
            }
        }

        // Layer 7: Spinning 3D Sacred Rings around Rod Tip (Shared Static Meshes — 0 Mesh Alloc! Tier 4 Mystic = 3 Rings!)
        int ringCount = Mathf.Clamp(_activeSpec.haloRings, 0, 3);
        if (ringCount > 0)
        {
            Material baseTrans = UrpMaterialHelper.GetUnlitTransparentMaterial();
            if (baseTrans != null)
            {
                Color pCol = _activeSpec.primaryColor; pCol.a = 0.88f;
                Color sCol = _activeSpec.secondaryColor; sCol.a = 0.82f;
                _ringMatPrimary = new Material(baseTrans) { color = pCol };
                UrpMaterialHelper.ConfigureUrpTransparent(_ringMatPrimary);
                _ringMatSecondary = new Material(baseTrans) { color = sCol };
                UrpMaterialHelper.ConfigureUrpTransparent(_ringMatSecondary);

                s_sharedRingInner ??= CreateFlatRingMeshAsset("RodVfx_SharedRingInner", 0.14f, 0.21f, 20);
                _haloRingInner = AttachSharedRingObject("HaloRingInner", s_sharedRingInner, _ringMatPrimary);
                _haloRingInner.SetParent(_vfxRoot.transform, false);

                if (ringCount >= 2)
                {
                    s_sharedRingOuter ??= CreateFlatRingMeshAsset("RodVfx_SharedRingOuter", 0.24f, 0.295f, 24);
                    _haloRingOuter = AttachSharedRingObject("HaloRingOuter", s_sharedRingOuter, _ringMatSecondary);
                    _haloRingOuter.SetParent(_vfxRoot.transform, false);
                }

                if (ringCount >= 3)
                {
                    s_sharedRingThird ??= CreateFlatRingMeshAsset("RodVfx_SharedRingThird", 0.33f, 0.385f, 24);
                    _haloRingThird = AttachSharedRingObject("HaloRingThird", s_sharedRingThird, _ringMatPrimary);
                    _haloRingThird.SetParent(_vfxRoot.transform, false);
                }
            }
        }

        // Layer 8: Shockwave Burst Ring Pool (Shared Static Mesh)
        if (tier >= 1)
        {
            Material baseTrans = UrpMaterialHelper.GetUnlitTransparentMaterial();
            if (baseTrans != null)
            {
                _shockwaveMat = new Material(baseTrans) { color = _activeSpec.primaryColor };
                UrpMaterialHelper.ConfigureUrpTransparent(_shockwaveMat);
                s_sharedRingShockwave ??= CreateFlatRingMeshAsset("RodVfx_SharedShockwave", 0.36f, 0.50f, 24);
                Transform swTr = AttachSharedRingObject("CastCatchShockwave", s_sharedRingShockwave, _shockwaveMat);
                swTr.SetParent(_vfxRoot.transform, false);
                _shockwaveGo = swTr.gameObject;
                _shockwaveRend = _shockwaveGo.GetComponent<Renderer>();
                _shockwaveGo.SetActive(false);
            }
        }

        // Layer 9: Dynamic Tip PointLight (เฉพาะ Local Player + Medium/High เพื่อไม่ให้ดึง Forward+ Lighting บนผิวน้ำและท่าเรือ!)
        if (_activeSpec.hasPointLight && _isLocalOwner && MultiplayerPerformanceManager.CurrentPreset != PerformanceQualityPreset.Low)
        {
            var lightGo = new GameObject("TipAuraLight");
            lightGo.transform.SetParent(_vfxRoot.transform, false);
            lightGo.transform.localPosition = Vector3.zero;
            _tipLight = lightGo.AddComponent<Light>();
            _tipLight.type = LightType.Point;
            _tipLight.color = _activeSpec.tipGlowColor;
            _baseLightIntensity = 0.75f + tier * 0.45f;
            _tipLight.intensity = _baseLightIntensity;
            _tipLight.range = 1.6f + tier * 0.40f;
            _tipLight.shadows = LightShadows.None;
        }
    }

    private static Transform AttachSharedRingObject(string objName, Mesh sharedMesh, Material mat)
    {
        var go = new GameObject(objName);
        var mf = go.AddComponent<MeshFilter>();
        var mr = go.AddComponent<MeshRenderer>();
        mf.sharedMesh = sharedMesh;
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        return go.transform;
    }

    private static Mesh CreateFlatRingMeshAsset(string meshName, float innerRadius, float outerRadius, int segments)
    {
        int seg = Mathf.Max(12, segments);
        var verts = new Vector3[seg * 2];
        var tris = new int[seg * 12]; // double-sided

        for (int i = 0; i < seg; i++)
        {
            float a = (i / (float)seg) * Mathf.PI * 2f;
            float ca = Mathf.Cos(a);
            float sa = Mathf.Sin(a);
            verts[i * 2] = new Vector3(ca * innerRadius, sa * innerRadius, 0f);
            verts[i * 2 + 1] = new Vector3(ca * outerRadius, sa * outerRadius, 0f);
        }

        int ti = 0;
        for (int i = 0; i < seg; i++)
        {
            int next = (i + 1) % seg;
            int i0 = i * 2, i1 = i * 2 + 1, n0 = next * 2, n1 = next * 2 + 1;
            tris[ti++] = i0; tris[ti++] = i1; tris[ti++] = n1;
            tris[ti++] = i0; tris[ti++] = n1; tris[ti++] = n0;
            tris[ti++] = i0; tris[ti++] = n1; tris[ti++] = i1;
            tris[ti++] = i0; tris[ti++] = n0; tris[ti++] = n1;
        }

        var mesh = new Mesh { name = meshName };
        mesh.vertices = verts;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static ParticleSystem CreateConfiguredParticleSystem(
        string name,
        Transform parent,
        Material mat,
        float duration,
        bool loop,
        float minLifetime,
        float maxLifetime,
        float minSpeed,
        float maxSpeed,
        float minSize,
        float maxSize,
        Color c1,
        Color c2,
        float rateOverTime,
        ParticleSystemShapeType shapeType,
        float radius,
        float angle,
        float gravity,
        bool stretchBillboard,
        int maxParticles)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = Vector3.zero;

        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.duration = duration;
        main.loop = loop;
        main.startLifetime = new ParticleSystem.MinMaxCurve(minLifetime, maxLifetime);
        main.startSpeed = new ParticleSystem.MinMaxCurve(minSpeed, maxSpeed);
        main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new ParticleSystem.MinMaxGradient(c1, c2);
        main.gravityModifier = gravity;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = maxParticles;

        var em = ps.emission;
        em.rateOverTime = rateOverTime;

        var shape = ps.shape;
        shape.shapeType = shapeType;
        shape.radius = radius;
        shape.angle = angle;

        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.25f),
            new Keyframe(0.20f, 1.0f),
            new Keyframe(0.78f, 0.72f),
            new Keyframe(1f, 0.0f)));

        var colLife = ps.colorOverLifetime;
        colLife.enabled = true;
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.14f), new GradientAlphaKey(0.88f, 0.72f), new GradientAlphaKey(0f, 1f) });
        colLife.color = g;

        var rotLife = ps.rotationOverLifetime;
        rotLife.enabled = true;
        rotLife.z = new ParticleSystem.MinMaxCurve(-2.4f, 2.4f);

        var rend = go.GetComponent<ParticleSystemRenderer>();
        if (rend != null)
        {
            rend.renderMode = stretchBillboard ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            if (stretchBillboard)
            {
                rend.velocityScale = 0.09f;
                rend.lengthScale = 2.8f;
            }
            rend.sharedMaterial = mat;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            rend.receiveShadows = false;
        }

        if (loop) ps.Play();
        return ps;
    }

    private static FishingRodVfxSpec BuildTierDefaultFallbackSpec(int rodTier)
    {
        return rodTier switch
        {
            3 => new FishingRodVfxSpec
            {
                vfxId = "__default_t3", recommendedTier = 3,
                primaryColor = new Color(1.00f, 0.84f, 0.28f, 0.88f),
                secondaryColor = new Color(1.00f, 0.96f, 0.72f, 0.75f),
                tipGlowColor = new Color(1.00f, 0.86f, 0.34f, 1f),
                shapeKind = RodVfxShapeKind.FourPointStar, motionKind = RodVfxMotionKind.GentleFloat,
                trailCount = 1, crystalCount = 0, haloRings = 0, hasPointLight = true, emitRate = 12f, tipScale = 0.090f,
                combatDropMultiplier = 1.0f
            },
            2 => new FishingRodVfxSpec
            {
                vfxId = "__default_t2", recommendedTier = 2,
                primaryColor = new Color(0.20f, 0.96f, 0.90f, 0.85f),
                secondaryColor = new Color(0.72f, 1.00f, 0.96f, 0.72f),
                tipGlowColor = new Color(0.24f, 0.98f, 0.92f, 1f),
                shapeKind = RodVfxShapeKind.SoftOrb, motionKind = RodVfxMotionKind.GentleFloat,
                trailCount = 0, crystalCount = 0, haloRings = 0, hasPointLight = true, emitRate = 9f, tipScale = 0.075f,
                combatDropMultiplier = 1.0f
            },
            1 => new FishingRodVfxSpec
            {
                vfxId = "__default_t1", recommendedTier = 1,
                primaryColor = new Color(0.42f, 0.78f, 1.00f, 0.82f),
                secondaryColor = new Color(0.84f, 0.95f, 1.00f, 0.68f),
                tipGlowColor = new Color(0.48f, 0.82f, 1.00f, 1f),
                shapeKind = RodVfxShapeKind.SoftOrb, motionKind = RodVfxMotionKind.GentleFloat,
                trailCount = 0, crystalCount = 0, haloRings = 0, hasPointLight = false, emitRate = 6f, tipScale = 0.065f,
                combatDropMultiplier = 1.0f
            },
            _ => new FishingRodVfxSpec
            {
                vfxId = "__default_t0", recommendedTier = 0,
                primaryColor = new Color(0.95f, 0.92f, 0.80f, 0.45f),
                secondaryColor = new Color(0.85f, 0.96f, 0.90f, 0.35f),
                tipGlowColor = new Color(0.95f, 0.92f, 0.80f, 0.6f),
                shapeKind = RodVfxShapeKind.SoftOrb, motionKind = RodVfxMotionKind.GentleFloat,
                trailCount = 0, crystalCount = 0, haloRings = 0, hasPointLight = false, emitRate = 2f, tipScale = 0.045f,
                combatDropMultiplier = 1.0f
            }
        };
    }

    private static Material GetOrCreateTrailMaterial()
    {
        if (s_trailMaterial != null) return s_trailMaterial;
        Texture2D tex = GetOrCreateShapeTexture(RodVfxShapeKind.SoftOrb);
        s_trailMaterial = CreateSafeParticleMaterial(tex, "RodVfx_TrailMat");
        return s_trailMaterial;
    }

    private static Material GetOrCreateShapeMaterial(RodVfxShapeKind shapeKind)
    {
        if (s_shapeMaterials.TryGetValue(shapeKind, out Material cached) && cached != null)
            return cached;

        Texture2D tex = GetOrCreateShapeTexture(shapeKind);
        Material mat = CreateSafeParticleMaterial(tex, $"RodVfx_Mat_{shapeKind}");
        s_shapeMaterials[shapeKind] = mat;
        return mat;
    }

    private static Material CreateSafeParticleMaterial(Texture2D tex, string matName)
    {
        Shader sh = Shader.Find("Sprites/Default");
        if (sh == null) sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit");

        Material mat;
        if (sh != null)
        {
            mat = new Material(sh) { name = matName };
            mat.mainTexture = tex;
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            mat.color = Color.white;
            if (sh.name.Contains("Particles/Unlit") || sh.name.EndsWith("/Unlit"))
                UrpMaterialHelper.ConfigureUrpTransparent(mat);
        }
        else
        {
            Material baseTrans = UrpMaterialHelper.GetUnlitTransparentMaterial();
            mat = baseTrans != null ? new Material(baseTrans) : new Material(Shader.Find("Hidden/InternalErrorShader"));
            mat.name = matName;
            mat.mainTexture = tex;
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
        }
        return mat;
    }

    private static Texture2D GetOrCreateShapeTexture(RodVfxShapeKind shapeKind)
    {
        if (s_shapeTextures.TryGetValue(shapeKind, out Texture2D cached) && cached != null)
            return cached;

        const int sz = 64;
        var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false)
        {
            name = $"RodVfx_Tex_{shapeKind}",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        var px = new Color[sz * sz];
        float half = (sz - 1) * 0.5f;

        for (int y = 0; y < sz; y++)
        {
            float ny = (y - half) / half;
            for (int x = 0; x < sz; x++)
            {
                float nx = (x - half) / half;
                float a = EvaluateShapeAlpha(shapeKind, nx, ny);
                px[y * sz + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
            }
        }

        tex.SetPixels(px);
        tex.Apply(false, true);
        s_shapeTextures[shapeKind] = tex;
        return tex;
    }

    private static float EvaluateShapeAlpha(RodVfxShapeKind kind, float nx, float ny)
    {
        float r = Mathf.Sqrt(nx * nx + ny * ny);
        switch (kind)
        {
            case RodVfxShapeKind.FourPointStar:
            {
                float spikeX = Mathf.Exp(-Mathf.Abs(ny) * 8.5f) * Mathf.Clamp01(1f - Mathf.Abs(nx));
                float spikeY = Mathf.Exp(-Mathf.Abs(nx) * 8.5f) * Mathf.Clamp01(1f - Mathf.Abs(ny));
                float core = Mathf.Exp(-r * r * 12f);
                return Mathf.Max(core, Mathf.Max(spikeX, spikeY));
            }
            case RodVfxShapeKind.BlossomPetal:
            {
                float sy = (ny + 0.1f) * 1.05f;
                float widthAtY = Mathf.Clamp01(1f - sy * sy) * (0.48f - 0.18f * ny);
                if (widthAtY <= 0.02f || Mathf.Abs(sy) > 0.95f) return 0f;
                float d = Mathf.Abs(nx) / widthAtY;
                return Mathf.Clamp01(1f - d * d);
            }
            case RodVfxShapeKind.EmberDiamond:
            {
                float man = Mathf.Abs(nx) + Mathf.Abs(ny);
                float edge = Mathf.Clamp01((0.92f - man) * 4.5f);
                float glow = Mathf.Exp(-man * 2.2f);
                return Mathf.Clamp01(edge * 0.7f + glow * 0.45f) * Mathf.Clamp01(1.1f - r);
            }
            case RodVfxShapeKind.HexagonRune:
            {
                float ax = Mathf.Abs(nx);
                float ay = Mathf.Abs(ny);
                float hexDist = Mathf.Max(ax, ax * 0.5f + ay * 0.866025f);
                float ring = Mathf.Exp(-Mathf.Pow((hexDist - 0.66f) / 0.11f, 2f));
                float core = Mathf.Exp(-hexDist * hexDist * 16f) * 0.65f;
                return Mathf.Max(ring, core) * (hexDist < 0.98f ? 1f : 0f);
            }
            case RodVfxShapeKind.SparkStreak:
            {
                float fx = Mathf.Exp(-nx * nx * 24f);
                float fy = Mathf.Clamp01(1f - ny * ny);
                return fx * fy;
            }
            default:
            {
                return Mathf.Pow(Mathf.Clamp01(1f - r), 1.9f);
            }
        }
    }
}
