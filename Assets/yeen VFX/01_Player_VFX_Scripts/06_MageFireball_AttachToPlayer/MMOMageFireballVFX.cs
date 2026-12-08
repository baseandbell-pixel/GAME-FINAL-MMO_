using System;
using UnityEngine;
using UnityEngine.Rendering;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// ระบบเอฟเฟกต์ "ยิงลูกไฟจอมเวทครบวงจรระดับ AAA (Arcane Mage Fireball & Explosion VFX)"
/// สำหรับ Unity 6 (URP - Universal Render Pipeline)
/// ครอบคลุมครบทั้ง 4 เลเยอร์ (3 Prefabs ประสานกัน):
/// - Layer 1 (Prefab 1 - VFX_Fireball_CastCircle): วงเวทย์อัคคีสีส้มทองหมุนวนหน้าฝ่ามือตอนร่าย (0.00s - 0.45s)
/// - Layer 2 & 3 (Prefab 2 - VFX_Fireball_Projectile): แกนลูกไฟพลาสมา + เปลวไฟหมุนวน + หางไฟ TrailRenderer + สะเก็ดถ่านไฟลอยตามเส้นทาง
/// - Layer 4 (Prefab 3 - VFX_Fireball_Explosion): แสงแฟลชระเบิด + ก้อนเพลิงบานออก + สะเก็ดไฟ 32 เส้น + คลื่นความร้อน + สั่นกล้องเบาๆ
/// - ใช้ Physics.SphereCastAll ป้องกันลูกไฟความเร็วสูงพุ่งทะลุศัตรู และปลด TrailRenderer อัตโนมัติตอนระเบิดให้หางไฟจางเนียนไม่ขาดแหว่ง
/// - รองรับปุ่มทดสอบ [R] ทั้ง New Input System & Legacy Input พร้อมหน้าต่าง OnGUI มุมซ้ายล่าง
/// </summary>
[AddComponentMenu("yeen VFX/14. [Player] ยิงลูกไฟจอมเวท 4 เลเยอร์ (Mage Fireball VFX)")]
[DisallowMultipleComponent]
[DefaultExecutionOrder(200)]
public class MMOMageFireballVFX : MonoBehaviour
{
    [Header("=== 1. พรีแฟบเอฟเฟกต์ลูกไฟ 3 ชิ้น (3-Prefab Fireball Architecture) ===")]
    [Tooltip("Prefab 1 (Layer 1): วงเวทย์อัคคีหน้าฝ่ามือตอนร่าย (VFX_Fireball_CastCircle.prefab)")]
    public GameObject castCirclePrefab;

    [Tooltip("Prefab 2 (Layer 2 & 3): ตัวลูกไฟพลาสมาพร้อมหางไฟและสะเก็ดถ่าน (VFX_Fireball_Projectile.prefab)")]
    public GameObject projectilePrefab;

    [Tooltip("Prefab 3 (Layer 4): แรงระเบิดเพลิงและคลื่นความร้อนตอนชนเป้าหมาย (VFX_Fireball_Explosion.prefab)")]
    public GameObject explosionPrefab;

    [Header("=== 2. จุดปล่อยพลังและพารามิเตอร์การบิน (Cast Origin & Flight Settings) ===")]
    [Tooltip("จุดปล่อยพลังหน้ามือจอมเวท (Pivot_FireballCastOrigin) — หากเว้นว่างจะคำนวณจากด้านหน้าตัวละครอัตโนมัติ")]
    public Transform castOriginPivot;

    [Tooltip("ระยะเยื้องสำรองหากไม่ได้กำหนด castOriginPivot (Local Offset)")]
    public Vector3 fallbackCastLocalOffset = new Vector3(0.32f, 1.32f, 0.95f);

    [Tooltip("ความเร็วในการพุ่งของลูกไฟ (เมตร/วินาที)")]
    [Min(1f)]
    public float projectileSpeed = 22f;

    [Tooltip("ระยะการบินสูงสุดก่อนลูกไฟระเบิดสลายตัวเอง (เมตร)")]
    [Min(3f)]
    public float maxFlightDistance = 35f;

    [Tooltip("รัศมีทรงกลมของ Physics.SphereCastAll สำหรับตรวจจับการชนเป้าหมาย")]
    [Range(0.1f, 1.2f)]
    public float hitDetectionRadius = 0.36f;

    [Tooltip("Layer ที่ลูกไฟสามารถชนและระเบิดได้")]
    public LayerMask hitLayerMask = ~0;

    [Tooltip("อนุญาตให้ลูกไฟชน Trigger Collider ด้วยหรือไม่")]
    public bool hitTriggerColliders = false;

    [Tooltip("เล็งทิศทางลูกไฟตามกล้องหลัก (Camera.main) แทนทิศหันหน้าของตัวละคร")]
    public bool aimAlongMainCamera = false;

    [Tooltip("คูลดาวน์ขั้นต่ำระหว่างการร่ายแต่ละลูก (วินาที)")]
    [Range(0.10f, 5.0f)]
    public float castCooldown = 1.25f;

    [Tooltip("สัดส่วนขนาดลูกไฟให้พอดีกับตัวจอมเวท (0.45 = พอดีตัว Elara)")]
    [Range(0.15f, 2.0f)]
    public float fireballVisualScale = 0.45f;

    [Header("=== 3. แรงสั่นกล้องตอนระเบิด (Micro Camera Shake) ===")]
    [Tooltip("สั่นกล้องเบาๆ เมื่อลูกไฟชนเป้าหมายและระเบิด")]
    public bool enableCameraShake = true;

    [Tooltip("ระยะเวลาสั่นกล้อง (วินาที)")]
    [Range(0.05f, 0.5f)]
    public float shakeDuration = 0.18f;

    [Tooltip("ความแรงของการสั่นกล้อง")]
    [Range(0.01f, 0.4f)]
    public float shakeMagnitude = 0.13f;

    [Header("=== 4. ปุ่มทดสอบ [R] และหน้าต่าง OnGUI มุมซ้ายล่าง (Testing & Debug HUD) ===")]
    [Tooltip("เปิดใช้งานปุ่มทดสอบ [R] เพื่อยิงลูกไฟทันทีในโหมด Play")]
    public bool enableTestHotkey = true;

    [Tooltip("ปุ่มคีย์บอร์ดสำหรับทดสอบยิงลูกไฟ (ค่าเริ่มต้น = R)")]
    public KeyCode testCastKey = KeyCode.R;

    [Tooltip("แสดงหน้าต่างสถานะมุมซ้ายล่างของหน้าจอ")]
    public bool showDebugHUD = true;

    /// <summary>
    /// Event สำหรับให้สคริปต์ระบบดาเมจของเกมมาเชื่อมต่อเพื่อคำนวณความเสียหายตอนลูกไฟชนเป้าหมาย
    /// พารามิเตอร์: (hitWorldPosition, hitNormal, hitGameObject)
    /// </summary>
    public event Action<Vector3, Vector3, GameObject> OnFireballImpact;

    // Runtime state tracking
    public float RemainingCooldown => Mathf.Max(0f, castCooldown - (Time.time - lastCastTime));
    public bool IsOnCooldown => RemainingCooldown > 0.001f;

    /// <summary>
    /// ตั้งค่าสำหรับใช้งานจริงเป็นท่าโจมตีปกติของจอมเวท (เรียกจาก YeenVFXAutoIntegrator อัตโนมัติ ไม่ชนปุ่ม/HUD ของเพื่อน)
    /// </summary>
    public void ConfigureForLiveMageNormalAttack(bool isLocalOwner, float cooldownSeconds = 1.25f)
    {
        castCooldown = Mathf.Max(0.10f, cooldownSeconds);
        aimAlongMainCamera = isLocalOwner;
        enableCameraShake = isLocalOwner;
        enableTestHotkey = false;
        showDebugHUD = false;
    }

    private float lastCastTime = -99f;
    private int totalFireballsCast = 0;
    private int totalExplosions = 0;
    private string lastHitTargetName = "-";
    private float lastCastFlashTime = -99f;

    // Delta-tracked MicroCameraShake (ทำงานใน LateUpdate ไม่ชนกับ PlayerFollowCamera)
    private float shakeTimeRemaining = 0f;
    private float shakeTotalDuration = 0.18f;
    private float shakeActiveMagnitude = 0.13f;
    private Vector3 lastShakeWorldOffset = Vector3.zero;
    private Vector3 lastPostShakeCameraPos = Vector3.zero;
    private Camera lastShakenCamera;

    // Runtime Self-Healing Fallback Assets (ทำงานได้ 100% แม้ยังไม่ได้กดสร้าง Prefabs จากเมนู Generator)
    private static Mesh fallbackQuadMesh;
    private static Texture2D fallbackCastCircleTex;
    private static Texture2D fallbackPlasmaTex;
    private static Texture2D fallbackCoreGlowTex;
    private static Texture2D fallbackShockwaveTex;
    private static Material fallbackCastCircleMat;
    private static Material fallbackCoreMat;
    private static Material fallbackFlameMat;
    private static Material fallbackTrailMat;
    private static Material fallbackEmberMat;
    private static Material fallbackSparkMat;
    private static Material fallbackShockwaveMat;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticsOnPlay()
    {
        fallbackQuadMesh = null;
        fallbackCastCircleTex = null;
        fallbackPlasmaTex = null;
        fallbackCoreGlowTex = null;
        fallbackShockwaveTex = null;
        fallbackCastCircleMat = null;
        fallbackCoreMat = null;
        fallbackFlameMat = null;
        fallbackTrailMat = null;
        fallbackEmberMat = null;
        fallbackSparkMat = null;
        fallbackShockwaveMat = null;
    }

    private void Awake()
    {
        if (castOriginPivot == null)
        {
            Transform existing = transform.Find("Pivot_FireballCastOrigin");
            if (existing != null)
            {
                castOriginPivot = existing;
            }
        }
    }

    private void OnDisable()
    {
        RestorePendingCameraShake();
    }

    private void OnDestroy()
    {
        RestorePendingCameraShake();
    }

    private void Update()
    {
        if (enableTestHotkey && IsTestKeyPressedThisFrame())
        {
            CastFireball();
        }
    }

    private void LateUpdate()
    {
        UpdateCameraShakeLate(Time.unscaledDeltaTime);
    }

    // =========================================================================
    // PUBLIC API: เรียกจากสคริปต์สกิลหรือ Animation Event ของท่าร่ายเวทย์ได้ทันที
    // =========================================================================

    /// <summary>
    /// ร่ายวงเวทย์อัคคีหน้าฝ่ามือและยิงลูกไฟจอมเวทออกไปด้านหน้าทันที
    /// (เลือกฟังก์ชันนี้ได้โดยตรงจากหน้าต่าง Animation Event ของ Unity)
    /// </summary>
    [ContextMenu("ทดสอบยิงลูกไฟจอมเวท (Cast Fireball R)")]
    public void CastFireball()
    {
        Vector3 origin = GetCastOriginWorldPosition();
        Vector3 direction = ResolveCastDirection();
        CastFireball(origin, direction);
    }

    /// <summary>
    /// Overload สำหรับระบุตำแหน่งปล่อยและทิศทางเป้าหมายเองจากสคริปต์สกิลหรือระบบ Lock-On
    /// </summary>
    public GameObject CastFireball(Vector3 castOrigin, Vector3 castDirection)
    {
        if (Time.time - lastCastTime < castCooldown)
        {
            return null;
        }
        lastCastTime = Time.time;

        Vector3 dir = castDirection.sqrMagnitude > 0.0001f ? castDirection.normalized : transform.forward;
        Quaternion rot = Quaternion.LookRotation(dir, Vector3.up);

        // 1. Layer 1: เสกวงเวทย์อัคคีหน้าฝ่ามือตอนร่าย (VFX_Fireball_CastCircle, 0.00s - 0.45s)
        SpawnCastCircle(castOrigin, rot);

        // 2. Layer 2 & 3: เสกลูกไฟพลาสมาพร้อมหางไฟและสะเก็ดถ่านไฟ (VFX_Fireball_Projectile)
        GameObject projObj = projectilePrefab != null
            ? Instantiate(projectilePrefab, castOrigin, rot)
            : BuildRuntimeFireballProjectileFallback(castOrigin, rot);

        ApplyVisualScaleRecursive(projObj, fireballVisualScale);

        ParticleSystem[] projSystems = projObj.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < projSystems.Length; i++)
        {
            projSystems[i].Clear(true);
            projSystems[i].Play(true);
        }

        // 3. ผูก FireballProjectileRunner ควบคุมการพุ่ง ตรวจจับ SphereCastAll และสั่งระเบิด
        FireballProjectileRunner runner = projObj.GetComponent<FireballProjectileRunner>();
        if (runner == null)
        {
            runner = projObj.AddComponent<FireballProjectileRunner>();
        }

        runner.Initialize(
            ownerRoot: transform.root,
            caster: this,
            direction: dir,
            speed: projectileSpeed,
            maxDistance: maxFlightDistance,
            sphereRadius: hitDetectionRadius,
            layerMask: hitLayerMask,
            hitTriggers: hitTriggerColliders);

        totalFireballsCast++;
        lastCastFlashTime = Time.time;
        return projObj;
    }

    private void SpawnCastCircle(Vector3 position, Quaternion rotation)
    {
        GameObject circleObj = castCirclePrefab != null
            ? Instantiate(castCirclePrefab, position, rotation)
            : BuildRuntimeCastCircleFallback(position, rotation);

        ApplyVisualScaleRecursive(circleObj, fireballVisualScale);

        ParticleSystem[] systems = circleObj.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            systems[i].Clear(true);
            systems[i].Play(true);
        }

        Destroy(circleObj, 0.85f);
    }

    internal void HandleProjectileDetonated(Vector3 hitPos, Vector3 hitNormal, GameObject hitTarget)
    {
        // Layer 4: เสกเอฟเฟกต์ระเบิดเพลิงและคลื่นความร้อนตรงจุดปะทะ (VFX_Fireball_Explosion)
        Vector3 normalDir = hitNormal.sqrMagnitude > 0.001f ? hitNormal.normalized : Vector3.up;
        Quaternion explosionRot = Quaternion.LookRotation(normalDir, Vector3.up);

        GameObject expObj = explosionPrefab != null
            ? Instantiate(explosionPrefab, hitPos, explosionRot)
            : BuildRuntimeExplosionFallback(hitPos, explosionRot);

        ApplyVisualScaleRecursive(expObj, fireballVisualScale);

        ParticleSystem[] systems = expObj.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            systems[i].Clear(true);
            systems[i].Play(true);
        }

        Destroy(expObj, 2.2f);

        if (enableCameraShake)
        {
            TriggerMicroCameraShake(shakeDuration, shakeMagnitude);
        }

        totalExplosions++;
        lastHitTargetName = hitTarget != null ? hitTarget.name : "Max Range Air Burst";
        lastCastFlashTime = Time.time;

        OnFireballImpact?.Invoke(hitPos, normalDir, hitTarget);
    }

    // =========================================================================
    // STATIC VISUAL HELPERS (ใช้สวมทับ ArcaneProjectile ของจอมเวทโดยไม่แก้โค้ดเพื่อน)
    // =========================================================================

    public static void SpawnCastCircleVisual(Vector3 position, Quaternion rotation, float visualScale)
    {
        GameObject circleObj = BuildRuntimeCastCircleFallback(position, rotation);
        ApplyVisualScaleRecursive(circleObj, visualScale);
        ParticleSystem[] systems = circleObj.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            systems[i].Clear(true);
            systems[i].Play(true);
        }
        Destroy(circleObj, 0.85f);
    }

    public static GameObject AttachProjectileVisualTo(Transform hostProjectile, float visualScale)
    {
        if (hostProjectile == null) return null;
        GameObject visObj = BuildRuntimeFireballProjectileFallback(hostProjectile.position, hostProjectile.rotation);
        visObj.name = "YeenVFX_MageFireballSkin";
        visObj.transform.SetParent(hostProjectile, true);
        visObj.transform.localPosition = Vector3.zero;
        visObj.transform.localRotation = Quaternion.identity;

        ApplyVisualScaleRecursive(visObj, visualScale);

        ParticleSystem[] systems = visObj.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            systems[i].Clear(true);
            systems[i].Play(true);
        }
        return visObj;
    }

    public static void SpawnExplosionVisual(Vector3 hitPos, Vector3 hitNormal, float visualScale)
    {
        Vector3 normalDir = hitNormal.sqrMagnitude > 0.001f ? hitNormal.normalized : Vector3.up;
        Quaternion explosionRot = Quaternion.LookRotation(normalDir, Vector3.up);
        GameObject expObj = BuildRuntimeExplosionFallback(hitPos, explosionRot);
        ApplyVisualScaleRecursive(expObj, visualScale);
        ParticleSystem[] systems = expObj.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            systems[i].Clear(true);
            systems[i].Play(true);
        }
        Destroy(expObj, 2.2f);
    }

    private static void ApplyVisualScaleRecursive(GameObject root, float scale)
    {
        if (root == null) return;
        float s = Mathf.Clamp(scale, 0.15f, 2.5f);
        root.transform.localScale = Vector3.one * s;

        ParticleSystem[] systems = root.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            var main = systems[i].main;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        }

        TrailRenderer[] trails = root.GetComponentsInChildren<TrailRenderer>(true);
        for (int i = 0; i < trails.Length; i++)
        {
            trails[i].widthMultiplier *= s;
        }
    }

    public Vector3 GetCastOriginWorldPosition()
    {
        if (castOriginPivot != null)
        {
            return castOriginPivot.position;
        }

        float feetY = 0f;
        Transform visual = transform.Find("CharacterVisual");
        if (visual != null)
        {
            feetY = visual.localPosition.y;
        }

        Vector3 adjustedLocalOffset = new Vector3(
            fallbackCastLocalOffset.x,
            feetY + fallbackCastLocalOffset.y,
            fallbackCastLocalOffset.z);

        return transform.TransformPoint(adjustedLocalOffset);
    }

    private Vector3 ResolveCastDirection()
    {
        if (aimAlongMainCamera && Camera.main != null)
        {
            Vector3 camFwd = Camera.main.transform.forward;
            if (camFwd.sqrMagnitude > 0.001f) return camFwd.normalized;
        }

        if (castOriginPivot != null && castOriginPivot.forward.sqrMagnitude > 0.001f)
        {
            return castOriginPivot.forward.normalized;
        }

        return transform.forward;
    }

    // =========================================================================
    // MICRO CAMERA SHAKE (Delta-tracked ใน LateUpdate ไม่ตีกับ PlayerFollowCamera)
    // =========================================================================

    public void TriggerMicroCameraShake(float duration, float magnitude)
    {
        shakeTotalDuration = Mathf.Max(0.05f, duration);
        shakeTimeRemaining = shakeTotalDuration;
        shakeActiveMagnitude = Mathf.Max(0.01f, magnitude);
    }

    private void UpdateCameraShakeLate(float dt)
    {
        if (shakeTimeRemaining <= 0f)
        {
            RestorePendingCameraShake();
            return;
        }

        Camera cam = Camera.main;
        if (cam == null)
        {
            shakeTimeRemaining = 0f;
            lastShakeWorldOffset = Vector3.zero;
            return;
        }

        if (lastShakenCamera != null && lastShakenCamera != cam)
        {
            RestorePendingCameraShake();
        }

        if (lastShakenCamera == cam && lastShakeWorldOffset.sqrMagnitude > 0f)
        {
            if ((cam.transform.position - lastPostShakeCameraPos).sqrMagnitude < 0.0001f)
            {
                cam.transform.position -= lastShakeWorldOffset;
            }
        }

        shakeTimeRemaining = Mathf.Max(0f, shakeTimeRemaining - dt);
        float damper = shakeTotalDuration > 0f ? (shakeTimeRemaining / shakeTotalDuration) : 0f;
        Vector3 newOffset = UnityEngine.Random.insideUnitSphere * (shakeActiveMagnitude * damper * damper);

        cam.transform.position += newOffset;
        lastShakeWorldOffset = newOffset;
        lastPostShakeCameraPos = cam.transform.position;
        lastShakenCamera = cam;
    }

    private void RestorePendingCameraShake()
    {
        if (lastShakenCamera != null && lastShakeWorldOffset.sqrMagnitude > 0f)
        {
            if ((lastShakenCamera.transform.position - lastPostShakeCameraPos).sqrMagnitude < 0.0001f)
            {
                lastShakenCamera.transform.position -= lastShakeWorldOffset;
            }
        }
        lastShakeWorldOffset = Vector3.zero;
        lastShakenCamera = null;
    }

    // =========================================================================
    // INPUT DETECTION (New Input System + Legacy Input)
    // =========================================================================

    private bool IsTestKeyPressedThisFrame()
    {
        bool pressed = false;

#if ENABLE_INPUT_SYSTEM
        try
        {
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (testCastKey == KeyCode.R && kb.rKey.wasPressedThisFrame)
                {
                    pressed = true;
                }
                else if (Enum.TryParse(testCastKey.ToString(), true, out Key mappedKey) && mappedKey != Key.None)
                {
                    var ctrl = kb[mappedKey];
                    if (ctrl != null && ctrl.wasPressedThisFrame)
                    {
                        pressed = true;
                    }
                }
            }
        }
        catch (Exception)
        {
        }
#endif

        if (!pressed)
        {
            try
            {
                if (Input.GetKeyDown(testCastKey))
                {
                    pressed = true;
                }
            }
            catch (InvalidOperationException)
            {
            }
        }

        return pressed;
    }

    // =========================================================================
    // OnGUI HUD มุมซ้ายล่างของจอ
    // =========================================================================

#if UNITY_EDITOR
    private void OnGUI()
    {
        if (!showDebugHUD) return;

        const float boxW = 420f;
        const float boxH = 138f;
        Rect panel = new Rect(16f, Screen.height - boxH - 16f, boxW, boxH);

        Color prevBg = GUI.backgroundColor;
        GUI.backgroundColor = new Color(0.16f, 0.06f, 0.03f, 0.88f);
        GUI.Box(panel, string.Empty);
        GUI.backgroundColor = prevBg;

        GUIStyle titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, richText = true };
        GUIStyle bodyStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, richText = true };

        bool allPrefabsBound = castCirclePrefab != null && projectilePrefab != null && explosionPrefab != null;
        string prefabBadge = allPrefabsBound
            ? "<color=#5EF2A8>ผูก Prefab ครบ 3 ชิ้นแล้ว</color>"
            : "<color=#FFD166>โหมดสำรองอัตโนมัติ (Runtime 4-Layer Fallback)</color>";

        string castPulse = (Time.time - lastCastFlashTime < 0.7f) ? " <color=#FFE066>[FIREBALL!]</color>" : string.Empty;

        GUI.Label(new Rect(panel.x + 12f, panel.y + 8f, boxW - 24f, 22f),
            $"<color=#FF8833><b>[Arcane Mage Fireball VFX]</b></color> 4 เลเยอร์ครบวงจร{castPulse}", titleStyle);

        GUI.Label(new Rect(panel.x + 12f, panel.y + 32f, boxW - 24f, 20f),
            $"Prefabs: {prefabBadge}", bodyStyle);

        GUI.Label(new Rect(panel.x + 12f, panel.y + 54f, boxW - 24f, 20f),
            $"ความเร็ว: <b>{projectileSpeed:0} m/s</b>  |  ระยะสูงสุด: <b>{maxFlightDistance:0} m</b>  |  ยิงแล้ว: <b>{totalFireballsCast}</b>", bodyStyle);

        GUI.Label(new Rect(panel.x + 12f, panel.y + 76f, boxW - 24f, 20f),
            $"ระเบิดรวม: <b>{totalExplosions}</b>  |  เป้าหมายล่าสุด: <color=#FFB86C><b>{lastHitTargetName}</b></color>", bodyStyle);

        GUI.Label(new Rect(panel.x + 12f, panel.y + 104f, boxW - 24f, 22f),
            $"<color=#FFE066>กดปุ่ม [{testCastKey}] เพื่อร่ายวงเวทย์และยิงลูกไฟทดสอบทันที</color>", bodyStyle);
    }
#endif

    // =========================================================================
    // คลาสย่อยควบคุมการเคลื่อนที่และการชนของลูกไฟ (FireballProjectileRunner)
    // =========================================================================

    public class FireballProjectileRunner : MonoBehaviour
    {
        private Transform owner;
        private MMOMageFireballVFX casterRef;
        private Vector3 moveDir;
        private float projectileSpeed = 22f;
        private float maxFlightDistance = 35f;
        private float hitRadius = 0.36f;
        private LayerMask collisionMask = ~0;
        private QueryTriggerInteraction triggerInteraction = QueryTriggerInteraction.Ignore;

        private float distanceTraveled = 0f;
        private bool detonated = false;

        public void Initialize(
            Transform ownerRoot,
            MMOMageFireballVFX caster,
            Vector3 direction,
            float speed,
            float maxDistance,
            float sphereRadius,
            LayerMask layerMask,
            bool hitTriggers)
        {
            owner = ownerRoot;
            casterRef = caster;
            moveDir = direction.sqrMagnitude > 0.0001f ? direction.normalized : transform.forward;
            projectileSpeed = Mathf.Max(1f, speed);
            maxFlightDistance = Mathf.Max(1f, maxDistance);
            hitRadius = Mathf.Max(0.05f, sphereRadius);
            collisionMask = layerMask;
            triggerInteraction = hitTriggers ? QueryTriggerInteraction.Collide : QueryTriggerInteraction.Ignore;
            distanceTraveled = 0f;
            detonated = false;
        }

        private static readonly RaycastHit[] s_sphereCastBuffer = new RaycastHit[16];

        private void Update()
        {
            if (detonated) return;

            float step = projectileSpeed * Time.deltaTime;
            if (step <= 0.00001f) return;

            Vector3 currentPos = transform.position;

            // ใช้ Physics.SphereCastNonAlloc แทน SphereCastAll เพื่อลด GC allocation ทุกเฟรมขณะลูกไฟบิน
            int hitCount = Physics.SphereCastNonAlloc(
                currentPos,
                hitRadius,
                moveDir,
                s_sphereCastBuffer,
                step,
                collisionMask,
                triggerInteraction);

            if (hitCount > 0)
            {
                bool foundValidHit = false;
                RaycastHit closestHit = default;
                float bestDist = float.MaxValue;

                for (int i = 0; i < hitCount; i++)
                {
                    if (s_sphereCastBuffer[i].collider == null) continue;

                    // ป้องกันไม่ให้ชนตัวผู้ร่ายเอง
                    if (owner != null && s_sphereCastBuffer[i].transform.root == owner) continue;

                    if (s_sphereCastBuffer[i].distance < bestDist)
                    {
                        bestDist = s_sphereCastBuffer[i].distance;
                        closestHit = s_sphereCastBuffer[i];
                        foundValidHit = true;
                    }
                }

                if (foundValidHit)
                {
                    Vector3 impactPos = closestHit.point != Vector3.zero
                        ? closestHit.point
                        : currentPos + moveDir * closestHit.distance;
                    Vector3 impactNormal = closestHit.normal.sqrMagnitude > 0.001f ? closestHit.normal : -moveDir;
                    transform.position = impactPos;
                    Detonate(impactPos, impactNormal, closestHit.collider.gameObject);
                    return;
                }
            }

            // เคลื่อนที่ลูกไฟไปข้างหน้า
            transform.position = currentPos + moveDir * step;
            distanceTraveled += step;

            if (distanceTraveled >= maxFlightDistance)
            {
                Detonate(transform.position, -moveDir, null);
            }
        }

        public void Detonate(Vector3 hitPos, Vector3 hitNormal, GameObject hitTarget)
        {
            if (detonated) return;
            detonated = true;

            // ปลด TrailRenderer ออกจากตัวลูกไฟเพื่อให้หางไฟค่อยๆ จางหายอย่างเป็นธรรมชาติไม่ขาดแหว่ง
            TrailRenderer[] trails = GetComponentsInChildren<TrailRenderer>(true);
            for (int i = 0; i < trails.Length; i++)
            {
                TrailRenderer tr = trails[i];
                if (tr == null) continue;
                tr.transform.SetParent(null, true);
                tr.emitting = false;
                tr.autodestruct = true;
                Destroy(tr.gameObject, Mathf.Max(0.4f, tr.time + 0.35f));
            }

            // ปลดสะเก็ดถ่านไฟ World Space (L3B) ให้ถ่านที่ลอยอยู่จางหายเองตามอายุขัย
            ParticleSystem[] particles = GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < particles.Length; i++)
            {
                ParticleSystem ps = particles[i];
                if (ps == null) continue;
                if (ps.main.simulationSpace == ParticleSystemSimulationSpace.World)
                {
                    ps.transform.SetParent(null, true);
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    Destroy(ps.gameObject, 1.5f);
                }
            }

            if (casterRef != null)
            {
                casterRef.HandleProjectileDetonated(hitPos, hitNormal, hitTarget);
            }

            Destroy(gameObject);
        }
    }

    // =========================================================================
    // RUNTIME SELF-HEALING 4-LAYER FALLBACKS (ทำงานได้ 100% แม้ยังไม่ได้ลาก Prefabs)
    // =========================================================================

    private static GameObject BuildRuntimeCastCircleFallback(Vector3 position, Quaternion rotation)
    {
        EnsureFallbackAssets();

        GameObject root = new GameObject("VFX_Fireball_CastCircle_Runtime");
        root.transform.SetPositionAndRotation(position, rotation);

        ParticleSystem ps = CreateChildPS(root.transform, "L1_Anticipation_ArcaneFireCircle");
        var main = ps.main;
        main.duration = 0.45f;
        main.loop = false;
        main.playOnAwake = true;
        main.startLifetime = 0.45f;
        main.startSpeed = 0f;
        main.startSize = 1.65f;
        main.startColor = Color.white;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.maxParticles = 4;

        var em = ps.emission;
        em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0.00f, 1) });
        var sh = ps.shape;
        sh.enabled = false;

        var rol = ps.rotationOverLifetime;
        rol.enabled = true;
        rol.separateAxes = true;
        rol.x = new ParticleSystem.MinMaxCurve(0f);
        rol.y = new ParticleSystem.MinMaxCurve(0f);
        rol.z = new ParticleSystem.MinMaxCurve(240f * Mathf.Deg2Rad);

        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0.00f, 0.25f, 5.2f, 5.2f),
            new Keyframe(0.28f, 1.05f, 0.3f, 0.3f),
            new Keyframe(0.80f, 1.12f, 0.0f, 0.0f),
            new Keyframe(1.00f, 0.00f, -4.0f, -4.0f)));

        var col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1.00f, 0.88f, 0.42f), 0.00f),
                new GradientColorKey(new Color(1.00f, 0.48f, 0.08f), 0.48f),
                new GradientColorKey(new Color(0.92f, 0.16f, 0.02f), 1.00f)
            },
            new[]
            {
                new GradientAlphaKey(0.00f, 0.00f),
                new GradientAlphaKey(1.00f, 0.14f),
                new GradientAlphaKey(0.92f, 0.65f),
                new GradientAlphaKey(0.00f, 1.00f)
            });
        col.color = new ParticleSystem.MinMaxGradient(g);

        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Mesh;
        r.mesh = fallbackQuadMesh;
        r.alignment = ParticleSystemRenderSpace.Local;
        r.sharedMaterial = fallbackCastCircleMat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.sortingOrder = 11;

        return root;
    }

    private static GameObject BuildRuntimeFireballProjectileFallback(Vector3 position, Quaternion rotation)
    {
        EnsureFallbackAssets();

        GameObject root = new GameObject("VFX_Fireball_Projectile_Runtime");
        root.transform.SetPositionAndRotation(position, rotation);

        // L2A: Core
        ParticleSystem core = CreateChildPS(root.transform, "L2A_Main_FireballCore");
        var mc = core.main;
        mc.duration = 1.0f;
        mc.loop = true;
        mc.playOnAwake = true;
        mc.startLifetime = 0.28f;
        mc.startSpeed = 0f;
        mc.startSize = 0.72f;
        mc.startColor = Color.white;
        mc.simulationSpace = ParticleSystemSimulationSpace.Local;
        mc.scalingMode = ParticleSystemScalingMode.Hierarchy;
        mc.maxParticles = 12;

        var ec = core.emission;
        ec.rateOverTime = 24f;
        var shc = core.shape;
        shc.enabled = false;

        var colc = core.colorOverLifetime;
        colc.enabled = true;
        Gradient gc = new Gradient();
        gc.SetKeys(
            new[] { new GradientColorKey(new Color(1.00f, 0.99f, 0.82f), 0f), new GradientColorKey(new Color(1.00f, 0.78f, 0.25f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.85f, 0.6f), new GradientAlphaKey(0f, 1f) });
        colc.color = new ParticleSystem.MinMaxGradient(gc);

        var rc = core.GetComponent<ParticleSystemRenderer>();
        rc.renderMode = ParticleSystemRenderMode.Billboard;
        rc.sharedMaterial = fallbackCoreMat;
        rc.shadowCastingMode = ShadowCastingMode.Off;
        rc.receiveShadows = false;
        rc.sortingOrder = 14;

        // L2B: Swirling Flames
        ParticleSystem flames = CreateChildPS(root.transform, "L2B_Main_SwirlingFlames");
        var mf = flames.main;
        mf.duration = 1.0f;
        mf.loop = true;
        mf.playOnAwake = true;
        mf.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.30f);
        mf.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.9f);
        mf.startSize = new ParticleSystem.MinMaxCurve(0.58f, 0.92f);
        mf.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        mf.startColor = Color.white;
        mf.simulationSpace = ParticleSystemSimulationSpace.Local;
        mf.scalingMode = ParticleSystemScalingMode.Hierarchy;
        mf.maxParticles = 40;

        var ef = flames.emission;
        ef.rateOverTime = 45f;
        var shf = flames.shape;
        shf.enabled = true;
        shf.shapeType = ParticleSystemShapeType.Sphere;
        shf.radius = 0.16f;

        var rolf = flames.rotationOverLifetime;
        rolf.enabled = true;
        rolf.z = new ParticleSystem.MinMaxCurve(260f * Mathf.Deg2Rad);

        var colf = flames.colorOverLifetime;
        colf.enabled = true;
        Gradient gf = new Gradient();
        gf.SetKeys(
            new[] { new GradientColorKey(new Color(1.00f, 0.85f, 0.32f), 0f), new GradientColorKey(new Color(1.00f, 0.32f, 0.04f), 0.5f), new GradientColorKey(new Color(0.85f, 0.06f, 0.01f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.95f, 0.2f), new GradientAlphaKey(0f, 1f) });
        colf.color = new ParticleSystem.MinMaxGradient(gf);

        var rf = flames.GetComponent<ParticleSystemRenderer>();
        rf.renderMode = ParticleSystemRenderMode.Billboard;
        rf.sharedMaterial = fallbackFlameMat;
        rf.shadowCastingMode = ShadowCastingMode.Off;
        rf.receiveShadows = false;
        rf.sortingOrder = 13;

        // L3A: Fiery Ribbon Trail
        GameObject trailObj = new GameObject("L3A_Secondary_FireRibbonTrail");
        trailObj.transform.SetParent(root.transform, false);
        TrailRenderer tr = trailObj.AddComponent<TrailRenderer>();
        tr.time = 0.24f;
        tr.minVertexDistance = 0.04f;
        tr.numCornerVertices = 4;
        tr.numCapVertices = 4;
        tr.alignment = LineAlignment.View;
        tr.textureMode = LineTextureMode.Stretch;
        tr.widthCurve = new AnimationCurve(
            new Keyframe(0.00f, 0.62f),
            new Keyframe(0.45f, 0.28f),
            new Keyframe(1.00f, 0.00f));
        Gradient gt = new Gradient();
        gt.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1.00f, 0.96f, 0.72f), 0.00f),
                new GradientColorKey(new Color(1.00f, 0.58f, 0.10f), 0.38f),
                new GradientColorKey(new Color(0.96f, 0.16f, 0.02f), 0.78f),
                new GradientColorKey(new Color(0.60f, 0.04f, 0.01f), 1.00f)
            },
            new[]
            {
                new GradientAlphaKey(1.00f, 0.00f),
                new GradientAlphaKey(0.85f, 0.45f),
                new GradientAlphaKey(0.35f, 0.80f),
                new GradientAlphaKey(0.00f, 1.00f)
            });
        tr.colorGradient = gt;
        tr.sharedMaterial = fallbackTrailMat;
        tr.shadowCastingMode = ShadowCastingMode.Off;
        tr.receiveShadows = false;
        tr.sortingOrder = 12;

        // L3B: Trailing Embers
        ParticleSystem embers = CreateChildPS(root.transform, "L3B_Secondary_TrailingEmbers");
        var me = embers.main;
        me.duration = 1.0f;
        me.loop = true;
        me.playOnAwake = true;
        me.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.68f);
        me.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.8f);
        me.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.14f);
        me.startColor = Color.white;
        me.simulationSpace = ParticleSystemSimulationSpace.World;
        me.scalingMode = ParticleSystemScalingMode.Hierarchy;
        me.maxParticles = 80;

        var ee = embers.emission;
        ee.rateOverTime = 55f;
        var she = embers.shape;
        she.enabled = true;
        she.shapeType = ParticleSystemShapeType.Sphere;
        she.radius = 0.24f;

        var noise = embers.noise;
        noise.enabled = true;
        noise.strength = 0.6f;
        noise.frequency = 2.2f;

        var cole = embers.colorOverLifetime;
        cole.enabled = true;
        Gradient ge = new Gradient();
        ge.SetKeys(
            new[] { new GradientColorKey(new Color(1.00f, 0.90f, 0.45f), 0f), new GradientColorKey(new Color(1.00f, 0.34f, 0.04f), 0.5f), new GradientColorKey(new Color(0.80f, 0.06f, 0.01f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.55f), new GradientAlphaKey(0f, 1f) });
        cole.color = new ParticleSystem.MinMaxGradient(ge);

        var re = embers.GetComponent<ParticleSystemRenderer>();
        re.renderMode = ParticleSystemRenderMode.Billboard;
        re.sharedMaterial = fallbackEmberMat;
        re.shadowCastingMode = ShadowCastingMode.Off;
        re.receiveShadows = false;
        re.sortingOrder = 15;

        return root;
    }

    private static GameObject BuildRuntimeExplosionFallback(Vector3 position, Quaternion rotation)
    {
        EnsureFallbackAssets();

        GameObject root = new GameObject("VFX_Fireball_Explosion_Runtime");
        root.transform.SetPositionAndRotation(position, rotation);

        // L4A: Core Flash
        ParticleSystem flash = CreateChildPS(root.transform, "L4A_Impact_CoreFlash");
        var ma = flash.main;
        ma.duration = 0.20f;
        ma.loop = false;
        ma.playOnAwake = true;
        ma.startLifetime = 0.16f;
        ma.startSpeed = 0f;
        ma.startSize = 3.2f;
        ma.startColor = Color.white;
        ma.simulationSpace = ParticleSystemSimulationSpace.Local;
        ma.scalingMode = ParticleSystemScalingMode.Hierarchy;
        var ea = flash.emission;
        ea.rateOverTime = 0f;
        ea.SetBursts(new[] { new ParticleSystem.Burst(0.00f, 1) });
        var sha = flash.shape;
        sha.enabled = false;
        var sola = flash.sizeOverLifetime;
        sola.enabled = true;
        sola.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0.00f, 0.20f, 7.5f, 7.5f),
            new Keyframe(0.28f, 1.05f, 0.4f, 0.4f),
            new Keyframe(1.00f, 0.00f, -2.0f, -2.0f)));
        var ra = flash.GetComponent<ParticleSystemRenderer>();
        ra.renderMode = ParticleSystemRenderMode.Billboard;
        ra.sharedMaterial = fallbackCoreMat;
        ra.sortingOrder = 16;

        // L4B: Fire Burst (World, Burst 14)
        ParticleSystem burst = CreateChildPS(root.transform, "L4B_Impact_FireBurst");
        var mb = burst.main;
        mb.duration = 0.65f;
        mb.loop = false;
        mb.playOnAwake = true;
        mb.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.58f);
        mb.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 7.2f);
        mb.startSize = new ParticleSystem.MinMaxCurve(1.1f, 2.2f);
        mb.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        mb.startColor = Color.white;
        mb.simulationSpace = ParticleSystemSimulationSpace.World;
        mb.scalingMode = ParticleSystemScalingMode.Hierarchy;
        var eb = burst.emission;
        eb.rateOverTime = 0f;
        eb.SetBursts(new[] { new ParticleSystem.Burst(0.00f, 14) });
        var shb = burst.shape;
        shb.enabled = true;
        shb.shapeType = ParticleSystemShapeType.Sphere;
        shb.radius = 0.35f;
        var colb = burst.colorOverLifetime;
        colb.enabled = true;
        Gradient gb = new Gradient();
        gb.SetKeys(
            new[] { new GradientColorKey(new Color(1.00f, 0.90f, 0.42f), 0f), new GradientColorKey(new Color(1.00f, 0.35f, 0.05f), 0.45f), new GradientColorKey(new Color(0.65f, 0.05f, 0.01f), 1f) },
            new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.85f, 0.4f), new GradientAlphaKey(0f, 1f) });
        colb.color = new ParticleSystem.MinMaxGradient(gb);
        var rb = burst.GetComponent<ParticleSystemRenderer>();
        rb.renderMode = ParticleSystemRenderMode.Billboard;
        rb.sharedMaterial = fallbackFlameMat;
        rb.sortingOrder = 15;

        // L4C: Explosion Sparks (Stretched Billboard, Gravity 1.2, Burst 32)
        ParticleSystem sparks = CreateChildPS(root.transform, "L4C_Impact_ExplosionSparks");
        var ms = sparks.main;
        ms.duration = 0.75f;
        ms.loop = false;
        ms.playOnAwake = true;
        ms.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.65f);
        ms.startSpeed = new ParticleSystem.MinMaxCurve(7.5f, 16.5f);
        ms.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.16f);
        ms.startColor = Color.white;
        ms.gravityModifier = 1.2f;
        ms.simulationSpace = ParticleSystemSimulationSpace.World;
        ms.scalingMode = ParticleSystemScalingMode.Hierarchy;
        var es = sparks.emission;
        es.rateOverTime = 0f;
        es.SetBursts(new[] { new ParticleSystem.Burst(0.00f, 32) });
        var shs = sparks.shape;
        shs.enabled = true;
        shs.shapeType = ParticleSystemShapeType.Sphere;
        shs.radius = 0.25f;
        var cols = sparks.colorOverLifetime;
        cols.enabled = true;
        Gradient gs = new Gradient();
        gs.SetKeys(
            new[] { new GradientColorKey(new Color(1.00f, 0.96f, 0.65f), 0f), new GradientColorKey(new Color(1.00f, 0.46f, 0.06f), 0.45f), new GradientColorKey(new Color(0.90f, 0.12f, 0.01f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.88f, 0.5f), new GradientAlphaKey(0f, 1f) });
        cols.color = new ParticleSystem.MinMaxGradient(gs);
        var rs = sparks.GetComponent<ParticleSystemRenderer>();
        rs.renderMode = ParticleSystemRenderMode.Stretch;
        rs.velocityScale = 0.055f;
        rs.lengthScale = 3.8f;
        rs.sharedMaterial = fallbackSparkMat;
        rs.sortingOrder = 17;

        // L4D: Heat Shockwave (Mesh Quad Local, Start Size = 3.8)
        ParticleSystem wave = CreateChildPS(root.transform, "L4D_Residual_HeatShockwave");
        var mw = wave.main;
        mw.duration = 0.42f;
        mw.loop = false;
        mw.playOnAwake = true;
        mw.startDelay = 0.02f;
        mw.startLifetime = 0.34f;
        mw.startSpeed = 0f;
        mw.startSize = 3.8f;
        mw.startColor = Color.white;
        mw.simulationSpace = ParticleSystemSimulationSpace.Local;
        mw.scalingMode = ParticleSystemScalingMode.Hierarchy;
        var ew = wave.emission;
        ew.rateOverTime = 0f;
        ew.SetBursts(new[] { new ParticleSystem.Burst(0.00f, 1) });
        var shw = wave.shape;
        shw.enabled = false;
        var solw = wave.sizeOverLifetime;
        solw.enabled = true;
        solw.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0.00f, 0.14f, 4.2f, 4.2f),
            new Keyframe(0.38f, 0.90f, 0.9f, 0.9f),
            new Keyframe(1.00f, 1.24f, 0.1f, 0.1f)));
        var colw = wave.colorOverLifetime;
        colw.enabled = true;
        Gradient gw = new Gradient();
        gw.SetKeys(
            new[] { new GradientColorKey(new Color(1.00f, 0.72f, 0.28f), 0f), new GradientColorKey(new Color(1.00f, 0.22f, 0.04f), 0.45f), new GradientColorKey(new Color(0.75f, 0.04f, 0.01f), 1f) },
            new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.78f, 0.35f), new GradientAlphaKey(0f, 1f) });
        colw.color = new ParticleSystem.MinMaxGradient(gw);
        var rw = wave.GetComponent<ParticleSystemRenderer>();
        rw.renderMode = ParticleSystemRenderMode.Mesh;
        rw.mesh = fallbackQuadMesh;
        rw.alignment = ParticleSystemRenderSpace.Local;
        rw.sharedMaterial = fallbackShockwaveMat;
        rw.sortingOrder = 14;

        return root;
    }

    private static ParticleSystem CreateChildPS(Transform parent, string childName)
    {
        GameObject go = new GameObject(childName);
        go.transform.SetParent(parent, false);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        return ps;
    }

    private static void EnsureFallbackAssets()
    {
        if (fallbackQuadMesh == null)
        {
            fallbackQuadMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            if (fallbackQuadMesh == null)
            {
                fallbackQuadMesh = CreateProceduralQuad();
            }
        }
        if (fallbackCastCircleTex == null) fallbackCastCircleTex = BuildArcaneCircleTexRuntime(256);
        if (fallbackPlasmaTex == null) fallbackPlasmaTex = BuildPlasmaTexRuntime(256);
        if (fallbackCoreGlowTex == null) fallbackCoreGlowTex = BuildCoreGlowTexRuntime(128);
        if (fallbackShockwaveTex == null) fallbackShockwaveTex = BuildShockwaveTexRuntime(256);

        if (fallbackCastCircleMat == null) fallbackCastCircleMat = CreateURPAdditiveMaterial("Mat_Runtime_FireCastCircle", fallbackCastCircleTex, 4.0f);
        if (fallbackCoreMat == null) fallbackCoreMat = CreateURPAdditiveMaterial("Mat_Runtime_FireCore", fallbackCoreGlowTex, 4.8f);
        if (fallbackFlameMat == null) fallbackFlameMat = CreateURPAdditiveMaterial("Mat_Runtime_FirePlasma", fallbackPlasmaTex, 3.6f);
        if (fallbackTrailMat == null) fallbackTrailMat = CreateURPAdditiveMaterial("Mat_Runtime_FireTrail", fallbackCoreGlowTex, 3.6f);
        if (fallbackEmberMat == null) fallbackEmberMat = CreateURPAdditiveMaterial("Mat_Runtime_FireEmber", fallbackCoreGlowTex, 4.0f);
        if (fallbackSparkMat == null) fallbackSparkMat = CreateURPAdditiveMaterial("Mat_Runtime_FireSpark", fallbackCoreGlowTex, 4.5f);
        if (fallbackShockwaveMat == null) fallbackShockwaveMat = CreateURPAdditiveMaterial("Mat_Runtime_FireWave", fallbackShockwaveTex, 3.8f);
    }

    private static Mesh CreateProceduralQuad()
    {
        Mesh m = new Mesh { name = "Runtime_FireballQuad" };
        m.vertices = new[]
        {
            new Vector3(-0.5f, -0.5f, 0f),
            new Vector3( 0.5f, -0.5f, 0f),
            new Vector3(-0.5f,  0.5f, 0f),
            new Vector3( 0.5f,  0.5f, 0f)
        };
        m.uv = new[]
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(0f, 1f),
            new Vector2(1f, 1f)
        };
        m.triangles = new[] { 0, 2, 1, 2, 3, 1 };
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    private static Texture2D BuildArcaneCircleTexRuntime(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] px = new Color[size * size];
        float inv = 1f / (size - 1);
        for (int y = 0; y < size; y++)
        {
            float ny = y * inv * 2f - 1f;
            for (int x = 0; x < size; x++)
            {
                float nx = x * inv * 2f - 1f;
                float r = Mathf.Sqrt(nx * nx + ny * ny);
                if (r >= 0.99f) { px[y * size + x] = Color.clear; continue; }
                float ang = Mathf.Atan2(ny, nx);
                float outer = Mathf.Exp(-Mathf.Pow((r - 0.90f) / 0.022f, 2f));
                float inner = Mathf.Exp(-Mathf.Pow((r - 0.72f) / 0.018f, 2f));
                float runeBand = Mathf.Exp(-Mathf.Pow((r - 0.81f) / 0.045f, 2f)) * (Mathf.Sin(ang * 24f) > 0.1f ? 0.8f : 0.15f);
                float hex = Mathf.Max(TriangleEdge(nx, ny, 0.72f, 0f), TriangleEdge(nx, ny, 0.72f, Mathf.PI));
                float core = Mathf.Exp(-r * r * 14f) * 0.85f;
                float v = Mathf.Clamp01(outer + inner + runeBand + hex + core) * (1f - SmoothStep(0.93f, 0.99f, r));
                px[y * size + x] = new Color(v, v, v, v);
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    private static float TriangleEdge(float x, float y, float radius, float rotOffset)
    {
        float best = 0f;
        for (int i = 0; i < 3; i++)
        {
            float a0 = rotOffset + i * (Mathf.PI * 2f / 3f);
            float a1 = rotOffset + ((i + 1) % 3) * (Mathf.PI * 2f / 3f);
            Vector2 p0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * radius;
            Vector2 p1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * radius;
            float d = DistancePointToSegment(new Vector2(x, y), p0, p1);
            best = Mathf.Max(best, Mathf.Exp(-(d * d) / (0.020f * 0.020f)));
        }
        return best;
    }

    private static float DistancePointToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
        return Vector2.Distance(p, a + ab * t);
    }

    private static Texture2D BuildPlasmaTexRuntime(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] px = new Color[size * size];
        float inv = 1f / (size - 1);
        for (int y = 0; y < size; y++)
        {
            float ny = y * inv * 2f - 1f;
            for (int x = 0; x < size; x++)
            {
                float nx = x * inv * 2f - 1f;
                float r = Mathf.Sqrt(nx * nx + ny * ny);
                float n1 = Mathf.PerlinNoise(nx * 2.8f + 5.1f, ny * 2.8f + 2.7f);
                float n2 = Mathf.PerlinNoise(nx * 6.2f + 11.3f, ny * 6.2f + 8.4f) * 0.5f;
                float fbm = (n1 + n2) / 1.5f;
                float radial = 1f - SmoothStep(0.18f, 0.90f, r - (fbm - 0.5f) * 0.34f);
                float border = 1f - SmoothStep(0.80f, 0.97f, r);
                float v = Mathf.Clamp01(radial * border * (0.45f + fbm * 0.75f));
                px[y * size + x] = new Color(v, v, v, v);
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    private static Texture2D BuildCoreGlowTexRuntime(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] px = new Color[size * size];
        float inv = 1f / (size - 1);
        for (int y = 0; y < size; y++)
        {
            float ny = y * inv * 2f - 1f;
            for (int x = 0; x < size; x++)
            {
                float nx = x * inv * 2f - 1f;
                float invR = Mathf.Clamp01(1f - Mathf.Sqrt(nx * nx + ny * ny));
                float v = Mathf.Clamp01(Mathf.Pow(invR, 1.85f) * 0.72f + Mathf.Pow(invR, 4.8f) * 0.52f);
                px[y * size + x] = new Color(v, v, v, v);
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    private static Texture2D BuildShockwaveTexRuntime(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] px = new Color[size * size];
        float inv = 1f / (size - 1);
        for (int y = 0; y < size; y++)
        {
            float ny = y * inv * 2f - 1f;
            for (int x = 0; x < size; x++)
            {
                float nx = x * inv * 2f - 1f;
                float r = Mathf.Sqrt(nx * nx + ny * ny);
                if (r >= 0.98f) { px[y * size + x] = Color.clear; continue; }
                float outer = 1f - SmoothStep(0.84f, 0.95f, r);
                float inner = SmoothStep(0.54f, 0.81f, r);
                float rim = Mathf.Exp(-Mathf.Pow((r - 0.83f) / 0.040f, 2f));
                float v = Mathf.Clamp01((inner * outer * 0.65f + rim * 0.98f) * outer);
                px[y * size + x] = new Color(v, v, v, v);
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    private static Material CreateURPAdditiveMaterial(string name, Texture2D mainTex, float hdrIntensity)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Particles/Standard Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");

        Color hdrCol = new Color(hdrIntensity, hdrIntensity, hdrIntensity, 1f);
        Material mat = new Material(shader) { name = name };
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", mainTex);
        if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", mainTex);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", hdrCol);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", hdrCol);
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 2f);
        if (mat.HasProperty("_ColorMode")) mat.SetFloat("_ColorMode", 0f);
        if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.One);
        if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
        if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", (float)CullMode.Off);

        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.DisableKeyword("_ALPHATEST_ON");
        mat.renderQueue = (int)RenderQueue.Transparent;
        return mat;
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Mathf.Clamp01((x - edge0) / Mathf.Max(0.0001f, edge1 - edge0));
        return t * t * (3f - 2f * t);
    }
}
