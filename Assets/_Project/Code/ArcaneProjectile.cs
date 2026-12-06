using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// กระสุนเวทมนตร์ระยะไกลของ Elara (Arcane Bolt) แบบน้ำหนักเบา รองรับ Co-op/MMO 4–10 คน:
///   - รันภาพและแสง Trail บนทุกเครื่อง (ผ่าน RPC) แต่คำนวณดาเมจเฉพาะเครื่อง StateAuthority ของผู้ยิงเท่านั้น (ไม่ทำดาเมจซ้ำ!)
///   - มี Soft-Homing ติดตามเป้าหมายเบาๆ + ตรวจการชนด้วย SphereCast ป้องกันกระสุนทะลุศัตรูตัวเล็กอย่าง Slime/Goblin
///   - รองรับ Event ProjectileSpawned + SuppressBuiltinVisuals สำหรับ YeenVFXAutoIntegrator (Zero FindObjectsByType & Zero 1-Frame Flicker)
/// </summary>
public sealed class ArcaneProjectile : MonoBehaviour
{
    public static readonly List<ArcaneProjectile> All = new List<ArcaneProjectile>(16);
    public static event Action<ArcaneProjectile> ProjectileSpawned;
    public static bool SuppressBuiltinVisuals { get; set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticRegistry()
    {
        All.Clear();
        ProjectileSpawned = null;
        SuppressBuiltinVisuals = false;
    }

    private Vector3 _velocity;
    private float _speed;
    private float _hitRadius;
    private float _maxLifetime;
    private float _elapsed;
    private bool _authoritativeDamage;
    private bool _isEmpoweredFinisher;
    private EnemyNPC _homingTarget;
    private Action<EnemyNPC, Vector3, Vector3> _onHitEnemy;
    private PlayerCombat _pvpOwner;
    private Action<PlayerCombat, Vector3, Vector3> _onHitPvpPlayer;

    private Transform _ringVisual;
    private bool _impacted;
    private bool _expired;

    public PlayerCombat OwnerPlayer => _pvpOwner;
    public bool IsEmpoweredFinisher => _isEmpoweredFinisher;
    public bool HasImpactedOrExpired => _impacted || _expired;
    public bool HasExternalVfxSkin { get; set; }

    private static Material _sCoreCyanMat;
    private static Material _sCoreVioletMat;
    private static Material _sRingMat;
    private static Material _sSparkMat;

    public static ArcaneProjectile Spawn(
        Vector3 origin,
        Vector3 direction,
        float speed,
        float maxRange,
        float hitRadius,
        bool isFinisher,
        bool authoritativeDamage,
        EnemyNPC homingTarget,
        Action<EnemyNPC, Vector3, Vector3> onHitEnemy,
        PlayerCombat pvpOwner = null,
        Action<PlayerCombat, Vector3, Vector3> onHitPvpPlayer = null)
    {
        var go = new GameObject(isFinisher ? "VFX_Elara_ArcaneSurgeBolt" : "VFX_Elara_ArcaneBolt");
        go.transform.position = origin;
        Vector3 dir = direction.sqrMagnitude > 0.001f ? direction.normalized : Vector3.forward;
        go.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);

        var proj = go.AddComponent<ArcaneProjectile>();
        proj.Init(dir, speed, maxRange, hitRadius, isFinisher, authoritativeDamage, homingTarget, onHitEnemy, pvpOwner, onHitPvpPlayer);
        All.Add(proj);
        ProjectileSpawned?.Invoke(proj);
        return proj;
    }

    private void OnDestroy()
    {
        All.Remove(this);
    }

    private void Init(
        Vector3 dir,
        float speed,
        float maxRange,
        float hitRadius,
        bool isFinisher,
        bool authoritativeDamage,
        EnemyNPC homingTarget,
        Action<EnemyNPC, Vector3, Vector3> onHitEnemy,
        PlayerCombat pvpOwner,
        Action<PlayerCombat, Vector3, Vector3> onHitPvpPlayer)
    {
        _speed = Mathf.Max(6f, speed);
        _velocity = dir * _speed;
        _hitRadius = Mathf.Clamp(hitRadius, 0.35f, 1.4f);
        _maxLifetime = Mathf.Clamp(maxRange / _speed, 0.25f, 1.5f);
        _isEmpoweredFinisher = isFinisher;
        _authoritativeDamage = authoritativeDamage;
        _homingTarget = homingTarget;
        _onHitEnemy = onHitEnemy;
        _pvpOwner = pvpOwner;
        _onHitPvpPlayer = onHitPvpPlayer;

        if (!SuppressBuiltinVisuals)
            BuildVisual(isFinisher);
    }

    private void BuildVisual(bool isFinisher)
    {
        EnsureMaterials();

        float coreScale = isFinisher ? 0.34f : 0.24f;
        var core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        core.name = "ArcaneCore";
        core.transform.SetParent(transform, false);
        core.transform.localScale = Vector3.one * coreScale;
        var col = core.GetComponent<Collider>();
        if (col != null) Destroy(col);
        var mr = core.GetComponent<MeshRenderer>();
        if (mr != null)
        {
            mr.sharedMaterial = isFinisher ? _sCoreVioletMat : _sCoreCyanMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        // วงแหวนอาร์เคนหมุนรอบลูกเวทย์
        var halo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        halo.name = "ArcaneHalo";
        halo.transform.SetParent(transform, false);
        halo.transform.localScale = new Vector3(coreScale * 1.95f, coreScale * 0.22f, coreScale * 1.95f);
        var hcol = halo.GetComponent<Collider>();
        if (hcol != null) Destroy(hcol);
        var hmr = halo.GetComponent<MeshRenderer>();
        if (hmr != null)
        {
            hmr.sharedMaterial = _sRingMat;
            hmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            hmr.receiveShadows = false;
        }
        _ringVisual = halo.transform;

        // หางแสง TrailRenderer น้ำหนักเบา
        var trail = gameObject.AddComponent<TrailRenderer>();
        trail.time = isFinisher ? 0.22f : 0.16f;
        trail.startWidth = isFinisher ? 0.26f : 0.17f;
        trail.endWidth = 0.01f;
        trail.minVertexDistance = 0.08f;
        trail.sharedMaterial = isFinisher ? _sCoreVioletMat : _sCoreCyanMat;
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        trail.receiveShadows = false;
        trail.numCapVertices = 2;
    }

    private void Update()
    {
        if (_impacted) return;

        float dt = Time.deltaTime;
        _elapsed += dt;
        if (_elapsed >= _maxLifetime)
        {
            _expired = true;
            if (!HasExternalVfxSkin)
                SpawnBurstVisual(transform.position, _isEmpoweredFinisher ? 0.75f : 0.50f, _isEmpoweredFinisher);
            Destroy(gameObject);
            return;
        }

        // Soft-Homing เบาๆ หาเป้าหมายที่ล็อกไว้เพื่อให้ยิงโดนศัตรูที่เดินเคลื่อนไหวได้ลื่นไหล
        if (_homingTarget != null && _homingTarget.IsSpawned && _homingTarget.IsAlive)
        {
            Vector3 aimPoint = GetEnemyAimPoint(_homingTarget);
            Vector3 desired = (aimPoint - transform.position);
            if (desired.sqrMagnitude > 0.04f)
            {
                Vector3 nextDir = Vector3.RotateTowards(_velocity.normalized, desired.normalized, 4.2f * dt, 0f);
                _velocity = nextDir * _speed;
            }
        }

        Vector3 startPos = transform.position;
        Vector3 step = _velocity * dt;
        float stepDist = step.magnitude;
        Vector3 dir = stepDist > 0.0001f ? (step / stepDist) : transform.forward;

        // ตรวจชนกำแพง/เสา/พื้นดินก่อน เพื่อไม่ให้ลูกศรเวทของ Elara ยิงทะลุกำแพงได้
        if (stepDist > 0.001f && Physics.Raycast(startPos, dir, out RaycastHit wallHit, stepDist, ~0, QueryTriggerInteraction.Ignore))
        {
            if (wallHit.collider != null &&
                wallHit.collider.GetComponentInParent<EnemyNPC>() == null &&
                wallHit.collider.GetComponentInParent<PlayerCombat>() == null)
            {
                _impacted = true;
                if (!HasExternalVfxSkin)
                    SpawnBurstVisual(wallHit.point, 0.55f, _isEmpoweredFinisher);
                Destroy(gameObject);
                return;
            }
        }

        // ตรวจชนศัตรูตามแนวเส้นทางการบิน (Continuous Check กันทะลุ Slime/Goblin)
        EnemyNPC hitNpc = FindHitEnemyAlongSegment(startPos, startPos + step, _hitRadius);
        if (hitNpc != null)
        {
            Vector3 impactPoint = GetEnemyAimPoint(hitNpc);
            TriggerImpact(hitNpc, impactPoint, dir);
            return;
        }

        // PvP: ตรวจชนผู้เล่นฝ่ายตรงข้ามที่เปิดธง PvP เหมือนกันทั้งสองฝั่ง
        if (_pvpOwner != null && _pvpOwner.IsPvpFlagged)
        {
            PlayerCombat hitPlayer = FindHitPvpPlayerAlongSegment(_pvpOwner, startPos, startPos + step, _hitRadius);
            if (hitPlayer != null)
            {
                Vector3 impactPoint = hitPlayer.transform.position + Vector3.up * 1.1f;
                _impacted = true;
                if (!HasExternalVfxSkin)
                    SpawnBurstVisual(impactPoint, _isEmpoweredFinisher ? 1.15f : 0.78f, _isEmpoweredFinisher);
                if (_authoritativeDamage)
                    _onHitPvpPlayer?.Invoke(hitPlayer, impactPoint, dir);
                Destroy(gameObject);
                return;
            }
        }

        transform.position = startPos + step;
        transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
        if (_ringVisual != null)
            _ringVisual.Rotate(0f, 540f * dt, 180f * dt, Space.Self);
    }

    private void TriggerImpact(EnemyNPC hitNpc, Vector3 hitPoint, Vector3 hitDir)
    {
        _impacted = true;
        if (!HasExternalVfxSkin)
            SpawnBurstVisual(hitPoint, _isEmpoweredFinisher ? 1.15f : 0.78f, _isEmpoweredFinisher);

        if (_authoritativeDamage && hitNpc != null)
        {
            _onHitEnemy?.Invoke(hitNpc, hitPoint, hitDir);
        }

        Destroy(gameObject);
    }

    private static EnemyNPC FindHitEnemyAlongSegment(Vector3 segStart, Vector3 segEnd, float hitRadius)
    {
        EnemyNPC closest = null;
        float bestDistSq = float.MaxValue;
        Vector3 seg = segEnd - segStart;
        float segLenSq = seg.sqrMagnitude;

        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            var npc = EnemyNPC.All[i];
            if (npc == null || !npc.IsSpawned || !npc.IsAlive) continue;

            Vector3 center = GetEnemyAimPoint(npc);
            float t = segLenSq > 0.00001f
                ? Mathf.Clamp01(Vector3.Dot(center - segStart, seg) / segLenSq)
                : 0f;
            Vector3 closestOnSeg = segStart + seg * t;

            float distSq;
            if (npc.BodyCollider != null)
            {
                Vector3 closestOnBody = npc.BodyCollider.ClosestPoint(closestOnSeg);
                distSq = (closestOnBody - closestOnSeg).sqrMagnitude;
                float hitGrace = hitRadius + 0.35f;
                if (distSq <= hitGrace * hitGrace && distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    closest = npc;
                }
            }
            else
            {
                float combinedR = hitRadius + 0.55f;
                distSq = (center - closestOnSeg).sqrMagnitude;
                if (distSq <= combinedR * combinedR && distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    closest = npc;
                }
            }
        }
        return closest;
    }

    private static PlayerCombat FindHitPvpPlayerAlongSegment(PlayerCombat owner, Vector3 segStart, Vector3 segEnd, float hitRadius)
    {
        PlayerCombat closest = null;
        float bestDistSq = float.MaxValue;
        Vector3 seg = segEnd - segStart;
        float segLenSq = seg.sqrMagnitude;
        float combinedR = hitRadius + 0.65f;

        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var p = PlayerCombat.All[i];
            if (!PlayerCombat.CanPvpDamage(owner, p)) continue;
            Vector3 center = p.transform.position + Vector3.up * 1.05f;
            float t = segLenSq > 0.00001f
                ? Mathf.Clamp01(Vector3.Dot(center - segStart, seg) / segLenSq)
                : 0f;
            Vector3 closestOnSeg = segStart + seg * t;
            float distSq = (center - closestOnSeg).sqrMagnitude;
            if (distSq <= combinedR * combinedR && distSq < bestDistSq)
            {
                bestDistSq = distSq;
                closest = p;
            }
        }
        return closest;
    }

    public static Vector3 GetEnemyAimPoint(EnemyNPC npc)
    {
        if (npc == null) return Vector3.zero;
        if (npc.BodyCollider != null)
            return npc.BodyCollider.bounds.center;
        return npc.transform.position + Vector3.up * 0.9f;
    }

    public static void SpawnBurstVisual(Vector3 pos, float scale, bool violetAccent)
    {
        EnsureMaterials();
        var go = new GameObject("VFX_Elara_ArcaneBurst");
        go.transform.position = pos;

        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.playOnAwake = false;
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        main.duration = 0.35f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.16f, 0.30f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f * scale, 5.2f * scale);
        main.startSize = new ParticleSystem.MinMaxCurve(0.10f * scale, 0.22f * scale);
        main.startColor = violetAccent
            ? new ParticleSystem.MinMaxGradient(new Color(0.75f, 0.45f, 1f, 1f), new Color(0.45f, 0.92f, 1f, 1f))
            : new ParticleSystem.MinMaxGradient(new Color(0.32f, 0.88f, 1f, 1f), new Color(0.85f, 0.96f, 1f, 1f));
        main.maxParticles = 18;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.stopAction = ParticleSystemStopAction.Destroy;

        var em = ps.emission;
        em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)(violetAccent ? 14 : 9)) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.14f * scale;

        var colLife = ps.colorOverLifetime;
        colLife.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.55f, 0.78f, 1f), 1f) },
            new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0f, 1f) });
        colLife.color = new ParticleSystem.MinMaxGradient(grad);

        var r = go.GetComponent<ParticleSystemRenderer>();
        if (r != null)
        {
            r.sharedMaterial = _sSparkMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        ps.Play();
    }

    private static Material _sMeteorFireMat;
    private static Material _sMeteorGlowMat;

    /// <summary>
    /// คำนวณจุดตกของอุกกาบาตแต่ละก้อนในฝนอุกกาบาต [X] แบบ Deterministic เพื่อให้จุดตกและวงดาเมจตรงกันทุกเครื่อง Co-op:
    ///   - ก้อนสุดท้าย (index == totalCount - 1) พุ่งเข้ากลางวงใหญ่สุดเสมอ!
    ///   - ก้อนก่อนหน้ากระจายเป็นวงรอบเป้าหมายให้ครอบคลุมพื้นที่ AoE เหมือนสายฝนอุกกาบาตจริง
    /// </summary>
    public static Vector3 ComputeMeteorImpactPoint(Vector3 center, float areaRadius, int index, int totalCount, int seed)
    {
        if (totalCount <= 1 || index >= totalCount - 1)
            return center;

        int ringCount = Mathf.Max(1, totalCount - 1);
        float baseAngle = ((seed & 0xFF) / 255f) * Mathf.PI * 2f;
        float stepAngle = (Mathf.PI * 2f) / ringCount;
        // สุ่มเบี่ยงมุมและรัศมีแบบ Deterministic จาก seed + index เพื่อดูเป็นธรรมชาติแต่ซิงก์ตรงทุกเครื่อง
        float hash = Mathf.Abs(Mathf.Sin((seed * 12.9898f + index * 78.233f)) * 43758.5453f);
        float frac = hash - Mathf.Floor(hash);
        float angle = baseAngle + index * stepAngle + (frac - 0.5f) * 0.45f;
        float rFrac = index == 0 ? 0.28f : Mathf.Lerp(0.50f, 0.84f, frac);
        float r = Mathf.Max(0.8f, areaRadius * rFrac);

        Vector3 pt = center + new Vector3(Mathf.Cos(angle) * r, 0f, Mathf.Sin(angle) * r);
        pt.y = SandboxWorldSpawner.SampleGroundY(pt, center.y);
        return pt;
    }

    public static void SpawnFallingCometVisual(Vector3 impactPoint, float fallDuration, bool empowered)
    {
        SpawnFallingMeteorVisual(impactPoint, fallDuration, delaySeconds: 0f, empowered, isFinalMeteor: true, meteorIndex: 0, lightweightRemote: false);
    }

    /// <summary>
    /// สร้างสายฝนอุกกาบาตตกลงมาจากท้องฟ้าเป็นแนวเฉียง 4–6 ก้อนพร้อมแกนไฟร้อนแรง เปลือกแสง หางอุกกาบาต และแรงระเบิดเมื่อตกกระทบพื้น
    /// </summary>
    public static void SpawnMeteorShowerVisual(
        Vector3 center,
        float areaRadius,
        int meteorCount,
        float fallDuration,
        float staggerSeconds,
        bool empowered,
        int seed,
        bool lightweightRemote = false)
    {
        EnsureMaterials();
        int count = Mathf.Clamp(meteorCount, 1, 8);
        for (int i = 0; i < count; i++)
        {
            bool isFinal = (i == count - 1);
            Vector3 dropPoint = ComputeMeteorImpactPoint(center, areaRadius, i, count, seed);
            float delay = i * Mathf.Max(0.06f, staggerSeconds);
            float dur = isFinal ? fallDuration * 1.05f : fallDuration * (0.92f + (i % 3) * 0.05f);
            SpawnFallingMeteorVisual(dropPoint, dur, delay, empowered, isFinal, i, lightweightRemote);
        }
    }

    public static void SpawnFallingMeteorVisual(
        Vector3 impactPoint,
        float fallDuration,
        float delaySeconds,
        bool empowered,
        bool isFinalMeteor,
        int meteorIndex,
        bool lightweightRemote)
    {
        EnsureMaterials();
        var go = new GameObject($"VFX_Elara_Meteor_{meteorIndex}");
        var runner = go.AddComponent<ArcaneCometFallRunner>();
        Material coreMat = empowered ? _sCoreVioletMat : _sMeteorFireMat;
        Material glowMat = empowered ? _sMeteorGlowMat : _sMeteorGlowMat;
        Material trailMat = empowered ? _sCoreVioletMat : _sMeteorGlowMat;
        runner.Init(impactPoint, fallDuration, delaySeconds, empowered, isFinalMeteor, meteorIndex, coreMat, glowMat, trailMat, _sSparkMat, lightweightRemote);
    }

    private static void EnsureMaterials()
    {
        if (_sCoreCyanMat == null)
            _sCoreCyanMat = BuildAdditiveMat(new Color(0.32f, 0.88f, 1.00f, 0.92f));
        if (_sCoreVioletMat == null)
            _sCoreVioletMat = BuildAdditiveMat(new Color(0.86f, 0.42f, 1.00f, 0.96f));
        if (_sMeteorFireMat == null)
            _sMeteorFireMat = BuildAdditiveMat(new Color(1.00f, 0.56f, 0.14f, 0.98f));
        if (_sMeteorGlowMat == null)
            _sMeteorGlowMat = BuildAdditiveMat(new Color(1.00f, 0.34f, 0.08f, 0.72f));
        if (_sRingMat == null)
            _sRingMat = BuildAdditiveMat(new Color(0.68f, 0.92f, 1.00f, 0.62f));
        if (_sSparkMat == null)
            _sSparkMat = BuildSoftRadialSparkMat();
    }

    private static Material BuildAdditiveMat(Color color)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit")
                        ?? Shader.Find("Sprites/Default");
        var mat = new Material(shader);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 2f);
        if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
        if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.renderQueue = 3100;
        return mat;
    }

    private static Material BuildSoftRadialSparkMat()
    {
        var tex = new Texture2D(32, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 32; x++)
            {
                float dx = (x + 0.5f) / 16f - 1f;
                float dy = (y + 0.5f) / 16f - 1f;
                float d = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                float a = d * d * d;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply(false, true);

        Material mat = BuildAdditiveMat(Color.white);
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
        if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
        return mat;
    }
}

/// <summary>
/// แอนิเมชันฝนอุกกาบาตพุ่งเฉียงจากท้องฟ้าลงกระแทกพื้นเป็นสายฝน (4–6 ก้อน) สำหรับสกิล [X] ของ Elara
/// </summary>
public sealed class ArcaneCometFallRunner : MonoBehaviour
{
    private Vector3 _startPos;
    private Vector3 _endPos;
    private float _duration;
    private float _delayRemaining;
    private float _elapsed;
    private bool _empowered;
    private bool _isFinalMeteor;
    private bool _startedFall;
    private GameObject _visualRoot;
    private TrailRenderer _trail;

    public void Init(
        Vector3 impactPoint,
        float fallDuration,
        float delaySeconds,
        bool empowered,
        bool isFinalMeteor,
        int meteorIndex,
        Material coreMat,
        Material glowMat,
        Material trailMat,
        Material sparkMat,
        bool lightweightRemote)
    {
        _endPos = impactPoint + Vector3.up * 0.12f;
        // แนวเฉียงสายฝนอุกกาบาตเดียวกันทุกก้อน (ต่างกันเล็กน้อยให้ดูเป็นธรรมชาติ) พุ่งลงมาจากฟากฟ้า 14–17 เมตร!
        float jitterX = ((meteorIndex % 3) - 1) * 0.95f;
        float jitterZ = (((meteorIndex + 1) % 3) - 1) * 0.85f;
        float height = isFinalMeteor ? 17.5f : (13.8f + (meteorIndex % 3) * 1.1f);
        _startPos = impactPoint + new Vector3(-5.2f + jitterX, height, -3.6f + jitterZ);
        _duration = Mathf.Max(0.20f, fallDuration);
        _delayRemaining = Mathf.Max(0f, delaySeconds);
        _empowered = empowered;
        _isFinalMeteor = isFinalMeteor;
        transform.position = _startPos;

        _visualRoot = new GameObject("MeteorVisual");
        _visualRoot.transform.SetParent(transform, false);

        float scale = isFinalMeteor
            ? (empowered ? 1.18f : 0.92f)
            : (empowered ? 0.80f : 0.64f);

        // แกนอุกกาบาตทรงไม่สมมาตรเล็กน้อย (ดูเหมือนก้อนหินอุกกาบาตลุกไหม้ ไม่ใช่ลูกบอลเรียบๆ)
        var orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        orb.name = "MeteorCore";
        orb.transform.SetParent(_visualRoot.transform, false);
        orb.transform.localScale = new Vector3(scale * 1.08f, scale * 0.88f, scale * 1.15f);
        var col = orb.GetComponent<Collider>();
        if (col != null) Destroy(col);
        var mr = orb.GetComponent<MeshRenderer>();
        if (mr != null)
        {
            mr.sharedMaterial = coreMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        // เปลือกไฟ/พลังงานล้อมรอบก้อนอุกกาบาต
        var halo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        halo.name = "MeteorFlameHalo";
        halo.transform.SetParent(_visualRoot.transform, false);
        halo.transform.localScale = Vector3.one * (scale * 1.48f);
        var hCol = halo.GetComponent<Collider>();
        if (hCol != null) Destroy(hCol);
        var hMr = halo.GetComponent<MeshRenderer>();
        if (hMr != null)
        {
            hMr.sharedMaterial = glowMat;
            hMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            hMr.receiveShadows = false;
        }

        _trail = _visualRoot.AddComponent<TrailRenderer>();
        _trail.time = isFinalMeteor ? 0.34f : 0.24f;
        _trail.startWidth = scale * 1.15f;
        _trail.endWidth = 0.04f;
        _trail.sharedMaterial = trailMat;
        _trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _trail.receiveShadows = false;
        _trail.emitting = false;

        if (!lightweightRemote && sparkMat != null)
        {
            var ps = _visualRoot.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.14f, 0.28f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 2.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f * scale, 0.28f * scale);
            main.startColor = empowered
                ? new ParticleSystem.MinMaxGradient(new Color(1.0f, 0.62f, 0.20f, 1f), new Color(0.84f, 0.42f, 1.0f, 1f))
                : new ParticleSystem.MinMaxGradient(new Color(1.0f, 0.78f, 0.26f, 1f), new Color(1.0f, 0.32f, 0.08f, 1f));
            main.maxParticles = isFinalMeteor ? 28 : 16;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission;
            em.rateOverTime = isFinalMeteor ? 52f : 32f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.25f * scale;
            var pr = _visualRoot.GetComponent<ParticleSystemRenderer>();
            if (pr != null)
            {
                pr.sharedMaterial = sparkMat;
                pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                pr.receiveShadows = false;
            }
        }

        if (_delayRemaining > 0.001f)
            _visualRoot.SetActive(false);
        else
            StartFall();
    }

    private void StartFall()
    {
        _startedFall = true;
        if (_visualRoot != null)
        {
            _visualRoot.SetActive(true);
            var ps = _visualRoot.GetComponent<ParticleSystem>();
            if (ps != null) ps.Play();
        }
        if (_trail != null)
        {
            _trail.Clear();
            _trail.emitting = true;
        }
    }

    private void Update()
    {
        if (!_startedFall)
        {
            _delayRemaining -= Time.deltaTime;
            if (_delayRemaining <= 0f)
                StartFall();
            return;
        }

        _elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(_elapsed / _duration);
        float easeIn = t * t; // เร่งความเร็วเหมือนอุกกาบาตพุ่งฝ่าชั้นบรรยากาศกระแทกพื้น
        transform.position = Vector3.Lerp(_startPos, _endPos, easeIn);
        transform.Rotate(240f * Time.deltaTime, 520f * Time.deltaTime, 180f * Time.deltaTime, Space.Self);

        if (_elapsed >= _duration)
        {
            float burstScale = _isFinalMeteor ? (_empowered ? 2.4f : 1.85f) : (_empowered ? 1.55f : 1.25f);
            ArcaneProjectile.SpawnBurstVisual(_endPos, burstScale, _empowered);
            Destroy(gameObject);
        }
    }
}
