using System.Collections;
using Fusion;
using UnityEngine;

/// <summary>
/// ส่วนย่อยของ EnemyNPC สำหรับระบบสัญญาณเตือน Parry Flash (Attack Telegraph 0.36s + Starburst Glint)
/// แยกด้วย partial class เพื่อคง Prefab/Scene GUID เดิม 100%
/// </summary>
public partial class EnemyNPC
{
    private Coroutine _normalMobAttackRoutine;
    private static Material s_parryGlintGoldMat;
    private static Material s_parryGlintRedMat;

    private bool IsRangedCasterMob =>
        IsSpawned && Object != null && Object.IsValid && !IsBoss && (
            gameObject.name.IndexOf("Shaman", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            gameObject.name.IndexOf("Mage", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            gameObject.name.IndexOf("Witch", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            gameObject.name.IndexOf("Warlock", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            gameObject.name.IndexOf("Caster", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            gameObject.name.IndexOf("Frost", System.StringComparison.OrdinalIgnoreCase) >= 0);

    private void StartRangedCasterAttack(PlayerCombat target)
    {
        if (_normalMobAttackRoutine != null) StopCoroutine(_normalMobAttackRoutine);
        _normalMobAttackRoutine = StartCoroutine(ExecuteRangedCasterRoutine(target));
    }

    private IEnumerator ExecuteRangedCasterRoutine(PlayerCombat target)
    {
        const float windup = 0.48f;
        _isTelegraphing = true;
        _nextAttackTime = Time.time + windup + AttackCooldown * 1.15f;
        RPC_NormalMobParryTelegraph(windup);

        yield return new WaitForSeconds(windup);

        _isTelegraphing = false;
        _normalMobAttackRoutine = null;

        if (!IsAlive || !IsSpawned || !Object.HasStateAuthority || State == NpcState.Staggered) yield break;
        if (target == null || !target.IsSpawned || target.IsDead || SafeZone.IsPlayerInAnySafeZone(target)) yield break;

        Vector3 aimDir = target.transform.position - transform.position;
        aimDir.y = 0f;
        aimDir = aimDir.sqrMagnitude > 0.001f ? aimDir.normalized : transform.forward;
        FaceDirection(aimDir, 1f);
        RPC_SpawnEnemyCasterBolt(transform.position + Vector3.up * 1.2f, aimDir, Mathf.Max(1, AttackDamage));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_SpawnEnemyCasterBolt(Vector3 origin, Vector3 aimDir, int damage)
    {
        BossDarkProjectile.Spawn(this, origin, aimDir, damage);
    }

    private void StartNormalMobTelegraphAttack(PlayerCombat target)
    {
        if (_normalMobAttackRoutine != null) StopCoroutine(_normalMobAttackRoutine);
        _normalMobAttackRoutine = StartCoroutine(ExecuteNormalMobTelegraphRoutine(target));
    }

    private IEnumerator ExecuteNormalMobTelegraphRoutine(PlayerCombat target)
    {
        const float windup = 0.36f;
        _isTelegraphing = true;
        _nextAttackTime = Time.time + windup + AttackCooldown;
        RPC_NormalMobParryTelegraph(windup);

        yield return new WaitForSeconds(windup);

        _isTelegraphing = false;
        _normalMobAttackRoutine = null;

        if (!IsAlive || !IsSpawned || !Object.HasStateAuthority || State == NpcState.Staggered) yield break;
        if (target == null || !target.IsSpawned || target.IsDead || SafeZone.IsPlayerInAnySafeZone(target)) yield break;

        float dist = PlanarDistance(transform.position, target.transform.position);
        if (dist <= AttackRange + 1.25f)
        {
            target.RPC_ReceiveNpcDamage(Object.Id, AttackDamage);
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_NormalMobParryTelegraph(float windupSeconds)
    {
        if (!IsAlive || !gameObject.activeInHierarchy) return;
        if (animator != null && _hasAttackParam) animator.SetTrigger(AttackTrigger);
        Vector3 glintPos = transform.position + Vector3.up * Mathf.Clamp(BodyCollider != null ? BodyCollider.bounds.size.y * 0.72f : 1.35f, 0.9f, 2.8f) + transform.forward * 0.55f;
        if (MultiplayerPerformanceManager.ShouldSpawnWorldVfx(glintPos, false, isBoss: IsBoss))
            SpawnParryGlintBurst(glintPos, Mathf.Clamp(windupSeconds, 0.22f, 0.50f), isHeavy: false);
    }

    /// <summary>
    /// สร้างแสงวาบประกายกากบาทสีทอง-แดง (Parry Glint Starburst) สไตล์ Where Winds Meet / Sekiro
    /// ให้ผู้เล่นอ่านจังหวะการฟาดของมอนสเตอร์และกด [F] Perfect Parry ได้อย่างแม่นยำ (Zero Shader Strip on URP)
    /// </summary>
    public static void SpawnParryGlintBurst(Vector3 worldPos, float duration, bool isHeavy)
    {
        if (s_parryGlintGoldMat == null)
            s_parryGlintGoldMat = BuildParryGlintMat(new Color(1.0f, 0.88f, 0.30f, 0.96f));
        if (s_parryGlintRedMat == null)
            s_parryGlintRedMat = BuildParryGlintMat(new Color(1.0f, 0.26f, 0.14f, 0.92f));

        var root = new GameObject("VFX_ParryTelegraphGlint");
        root.transform.position = worldPos;
        var runner = root.AddComponent<ParryGlintStarburstRunner>();
        runner.Init(duration, isHeavy, s_parryGlintGoldMat, s_parryGlintRedMat);
    }

    private static Material BuildParryGlintMat(Color col)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Unlit")
                    ?? Shader.Find("Sprites/Default");
        var mat = new Material(sh);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", col);
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 2f);
        if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
        if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.renderQueue = 3200;
        return mat;
    }
}

/// <summary>
/// ประกายดาว 4 แฉกสีทอง-แดง (Parry Glint Starburst) เตือนจังหวะก่อนมอนสเตอร์ฟาด 0.34–0.36 วินาที
/// ช่วยให้ผู้เล่นฝึกและกดปัดป้อง [F] Perfect Parry ได้อย่างชัดเจนทั้งมอนปกติและมินิบอส
/// </summary>
public sealed class ParryGlintStarburstRunner : MonoBehaviour
{
    private float _duration;
    private float _elapsed;
    private float _maxScale;
    private Transform _armH;
    private Transform _armV;
    private Transform _core;

    public void Init(float duration, bool isHeavy, Material goldMat, Material redMat)
    {
        _duration = Mathf.Max(0.18f, duration);
        _maxScale = isHeavy ? 1.45f : 1.10f;

        _armH = CreateGlintBar("GlintH", new Vector3(1.45f, 0.11f, 0.11f), isHeavy ? redMat : goldMat);
        _armV = CreateGlintBar("GlintV", new Vector3(0.11f, 1.45f, 0.11f), goldMat);
        _core = CreateGlintOrb("GlintCore", 0.34f, isHeavy ? redMat : goldMat);
        transform.localScale = Vector3.one * 0.15f;
    }

    private Transform CreateGlintBar(string n, Vector3 scale, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = n;
        var col = go.GetComponent<Collider>();
        if (col != null) Destroy(col);
        go.transform.SetParent(transform, false);
        go.transform.localScale = scale;
        var mr = go.GetComponent<MeshRenderer>();
        if (mr != null)
        {
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }
        return go.transform;
    }

    private Transform CreateGlintOrb(string n, float scale, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = n;
        var col = go.GetComponent<Collider>();
        if (col != null) Destroy(col);
        go.transform.SetParent(transform, false);
        go.transform.localScale = Vector3.one * scale;
        var mr = go.GetComponent<MeshRenderer>();
        if (mr != null)
        {
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }
        return go.transform;
    }

    private void Update()
    {
        _elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(_elapsed / _duration);

        var cam = MultiplayerPerformanceManager.CachedMainCamera;
        if (cam != null)
            transform.rotation = cam.transform.rotation * Quaternion.Euler(0f, 0f, t * 55f);

        float pulse = Mathf.Sin(t * Mathf.PI);
        float s = Mathf.Lerp(0.22f, _maxScale, pulse);
        transform.localScale = Vector3.one * s;

        if (_elapsed >= _duration)
            Destroy(gameObject);
    }
}
