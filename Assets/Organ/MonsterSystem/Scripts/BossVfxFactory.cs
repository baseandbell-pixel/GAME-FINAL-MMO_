using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// URP-safe, Zero-Magenta procedural ParticleSystem + TrailRenderer + Shockwave VFX factory
/// for all World Bosses, Phase 2 Ultimates, Ranged Monster Projectiles, and Support Heal Beams.
/// Uses a single cached runtime radial-glow texture and URP Particles/Unlit (fallback Sprites/Default)
/// so Standalone Windows .exe builds NEVER show pink/magenta shaders!
/// </summary>
public static class BossVfxFactory
{
    private static Material _sharedGlowParticleMat;
    private static Material _sharedAdditiveTrailMat;
    private static Material _sharedDecalBaseMat;
    private static Texture2D _sharedRadialGlowTex;
    private static Texture2D _sharedCrackedDecalTex;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        _sharedGlowParticleMat = null;
        _sharedAdditiveTrailMat = null;
        _sharedDecalBaseMat = null;
        _sharedRadialGlowTex = null;
        _sharedCrackedDecalTex = null;
    }

    private static Texture2D GetRadialGlowTexture()
    {
        if (_sharedRadialGlowTex != null) return _sharedRadialGlowTex;
        const int sz = 64;
        var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        tex.name = "BossVfx_RadialGlow64";
        tex.wrapMode = TextureWrapMode.Clamp;
        float half = (sz - 1) * 0.5f;
        var pixels = new Color32[sz * sz];
        for (int y = 0; y < sz; y++)
        {
            for (int x = 0; x < sz; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                // Crisp glowing core with silky smooth circular falloff (zero square corners!)
                float a = Mathf.Clamp01(1f - (d / 0.96f));
                a = a * a * (3f - 2f * a);
                a = Mathf.Pow(a, 1.35f);
                byte alpha = (byte)Mathf.RoundToInt(a * 255f);
                pixels[y * sz + x] = new Color32(255, 255, 255, alpha);
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        _sharedRadialGlowTex = tex;
        return _sharedRadialGlowTex;
    }

    private static Texture2D GetCrackedDecalTexture()
    {
        if (_sharedCrackedDecalTex != null) return _sharedCrackedDecalTex;
        const int sz = 128;
        var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        tex.name = "BossVfx_CrackedRuneDecal128";
        tex.wrapMode = TextureWrapMode.Clamp;
        float half = (sz - 1) * 0.5f;
        var pixels = new Color32[sz * sz];
        for (int y = 0; y < sz; y++)
        {
            for (int x = 0; x < sz; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Atan2(dy, dx);
                // Soft scorched center + outer glowing ring + 8 radial fracture lines
                float core = Mathf.Clamp01(1f - r * 1.15f) * 0.62f;
                float ring = Mathf.Exp(-Mathf.Pow((r - 0.78f) * 11f, 2f)) * 0.85f;
                float crackWave = Mathf.Abs(Mathf.Sin(ang * 4f + r * 3.8f));
                float cracks = (r > 0.12f && r < 0.92f) ? Mathf.Pow(Mathf.Clamp01(1f - crackWave * 5.5f), 2f) * (1f - r) * 0.95f : 0f;
                float edgeMask = Mathf.Clamp01((0.96f - r) * 10f);
                float a = Mathf.Clamp01((core + ring + cracks) * edgeMask);
                byte alpha = (byte)Mathf.RoundToInt(a * 255f);
                pixels[y * sz + x] = new Color32(255, 255, 255, alpha);
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        _sharedCrackedDecalTex = tex;
        return _sharedCrackedDecalTex;
    }

    public static Material GetSharedParticleMaterial()
    {
        if (_sharedGlowParticleMat != null) return _sharedGlowParticleMat;
        // Sprites/Default is 100% alpha-transparent on ALL Unity 6 URP setups & standalone builds (NEVER renders opaque square quads!)
        Shader sh = Shader.Find("Sprites/Default");
        if (sh == null) sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sh == null) sh = Shader.Find("Unlit/Transparent");

        var mat = new Material(sh);
        mat.name = "BossVfx_SharedParticleMat";
        Texture2D tex = GetRadialGlowTexture();
        if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
        if (mat.HasProperty("_Surface"))
        {
            mat.SetFloat("_Surface", 1f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
        }
        if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
        mat.renderQueue = 3100;
        _sharedGlowParticleMat = mat;
        return _sharedGlowParticleMat;
    }

    public static Material GetSharedTrailMaterial()
    {
        if (_sharedAdditiveTrailMat != null) return _sharedAdditiveTrailMat;
        _sharedAdditiveTrailMat = new Material(GetSharedParticleMaterial()) { name = "BossVfx_SharedTrailMat" };
        return _sharedAdditiveTrailMat;
    }

    private static Material GetSharedDecalBaseMaterial()
    {
        if (_sharedDecalBaseMat != null) return _sharedDecalBaseMat;
        Shader sh = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Transparent") ?? Shader.Find("Universal Render Pipeline/Unlit");
        var mat = new Material(sh) { name = "BossVfx_SharedDecalMat" };
        Texture2D tex = GetCrackedDecalTexture();
        if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
        if (mat.HasProperty("_Surface"))
        {
            mat.SetFloat("_Surface", 1f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
        }
        if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
        mat.renderQueue = 2990;
        _sharedDecalBaseMat = mat;
        return _sharedDecalBaseMat;
    }

    public static event Action<GameObject> LegacyBossVfxCreated;

    public static void NotifyLegacyBossVfxCreated(GameObject go)
    {
        if (go != null) LegacyBossVfxCreated?.Invoke(go);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetVfxEvents()
    {
        LegacyBossVfxCreated = null;
    }

    private static ParticleSystem CreateBaseParticle(string name, Vector3 pos, Transform parent = null)
    {
        var go = new GameObject(name);
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.position = pos;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.stopAction = ParticleSystemStopAction.Destroy;

        var rend = ps.GetComponent<ParticleSystemRenderer>();
        rend.renderMode = ParticleSystemRenderMode.Billboard;
        rend.sharedMaterial = GetSharedParticleMaterial();
        rend.shadowCastingMode = ShadowCastingMode.Off;
        rend.receiveShadows = false;
        LegacyBossVfxCreated?.Invoke(go);
        return ps;
    }

    private static void ConfigureSizeFadeOut(ParticleSystem ps, Color startColor, Color endColor)
    {
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(startColor, 0f), new GradientColorKey(endColor, 1f) },
            new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.85f, 0.55f), new GradientAlphaKey(0f, 1f) });
        col.color = grad;

        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        var curve = new AnimationCurve(new Keyframe(0f, 0.45f), new Keyframe(0.25f, 1.0f), new Keyframe(1f, 0.15f));
        sol.size = new ParticleSystem.MinMaxCurve(1f, curve);
    }

    /// <summary>DragonFly Inferno Flame Breath — volumetric roaring fire cone + rising embers.</summary>
    public static void SpawnFlameBreathParticles(Vector3 mouthPos, Vector3 dir, float range, float halfAngleDeg, float duration)
    {
        Vector3 flatDir = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector3.forward;
        var ps = CreateBaseParticle("Vfx_DragonFlameBreath", mouthPos);
        ps.transform.rotation = Quaternion.LookRotation(flatDir, Vector3.up);

        var main = ps.main;
        main.duration = Mathf.Max(0.45f, duration);
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.42f, 0.72f);
        float speed = Mathf.Clamp(range / 0.58f, 10f, 28f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.75f, speed * 1.15f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.85f, 2.05f);
        main.maxParticles = 140;

        var emission = ps.emission;
        emission.enabled = true;
        emission.rateOverTime = 135f;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = Mathf.Clamp(halfAngleDeg * 0.72f, 12f, 45f);
        shape.radius = 0.45f;

        ConfigureSizeFadeOut(ps, new Color(1f, 0.88f, 0.28f), new Color(0.95f, 0.16f, 0.04f));
        ps.Play();
    }

    /// <summary>Skyfire Meteor / Soul Fireball / Void Rift / Necro Pillar impact explosion + rising embers.</summary>
    public static void SpawnImpactBurst(Vector3 groundCenter, float radius, Color primaryColor, Color secondaryColor, int particleCount = 46)
    {
        Vector3 p = groundCenter + Vector3.up * 0.25f;
        var ps = CreateBaseParticle("Vfx_BossImpactBurst", p);
        var main = ps.main;
        main.duration = 0.25f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(radius * 0.75f, radius * 1.85f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.45f, Mathf.Clamp(radius * 0.38f, 0.95f, 2.2f));
        main.gravityModifier = 0.35f;
        main.maxParticles = Mathf.Clamp(particleCount + 16, 24, 120);

        var emission = ps.emission;
        emission.enabled = true;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Clamp(particleCount, 18, 90)) });

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Hemisphere;
        shape.radius = Mathf.Clamp(radius * 0.35f, 0.4f, 2.0f);

        ConfigureSizeFadeOut(ps, primaryColor, secondaryColor);
        ps.Play();

        // Rising vertical pillar core sparks
        var pillar = CreateBaseParticle("Vfx_BossImpactPillar", p);
        var pm = pillar.main;
        pm.duration = 0.30f;
        pm.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 0.90f);
        pm.startSpeed = new ParticleSystem.MinMaxCurve(3.5f, 9.5f);
        pm.startSize = new ParticleSystem.MinMaxCurve(0.55f, 1.45f);
        var pe = pillar.emission;
        pe.enabled = true;
        pe.rateOverTime = 0f;
        pe.SetBursts(new[] { new ParticleSystem.Burst(0f, 22) });
        var psh = pillar.shape;
        psh.enabled = true;
        psh.shapeType = ParticleSystemShapeType.Cone;
        psh.angle = 12f;
        psh.radius = Mathf.Clamp(radius * 0.40f, 0.4f, 2.2f);
        pillar.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
        ConfigureSizeFadeOut(pillar, Color.Lerp(primaryColor, Color.white, 0.35f), primaryColor);
        pillar.Play();
    }

    /// <summary>Sweeping glowing slash arc particles + crescent trail for Cleaves, Tail Vortex &amp; Death Scythe.</summary>
    public static void SpawnSlashArcParticles(Vector3 center, Vector3 forward, float radius, Color accentColor)
    {
        Vector3 flatFwd = forward.sqrMagnitude > 0.001f ? new Vector3(forward.x, 0f, forward.z).normalized : Vector3.forward;
        var ps = CreateBaseParticle("Vfx_BossSlashArc", center + Vector3.up * 1.15f);
        ps.transform.rotation = Quaternion.LookRotation(flatFwd, Vector3.up);

        var main = ps.main;
        main.duration = 0.20f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.58f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(radius * 0.9f, radius * 1.7f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 1.25f);

        var emission = ps.emission;
        emission.enabled = true;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 44) });

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = Mathf.Clamp(radius * 0.45f, 0.8f, 3.5f);
        shape.arc = 360f;
        ps.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

        ConfigureSizeFadeOut(ps, Color.Lerp(accentColor, Color.white, 0.40f), accentColor);
        ps.Play();
    }

    /// <summary>Phase 2 Awakening vertical energy storm + radial aura burst when a Boss crosses &lt;= 50% HP!</summary>
    public static void SpawnPhase2AwakeningBurst(Vector3 floorPos, Color accentColor, float bossHeight = 4.0f)
    {
        SpawnImpactBurst(floorPos, Mathf.Clamp(bossHeight * 1.35f, 4.5f, 8.5f),
            Color.Lerp(accentColor, Color.white, 0.45f), accentColor, particleCount: 72);

        var vortex = CreateBaseParticle("Vfx_Phase2Swirl", floorPos + Vector3.up * 0.5f);
        var vm = vortex.main;
        vm.duration = 1.25f;
        vm.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.15f);
        vm.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4.2f);
        vm.startSize = new ParticleSystem.MinMaxCurve(0.45f, 1.15f);
        var ve = vortex.emission;
        ve.enabled = true;
        ve.rateOverTime = 58f;
        var vsh = vortex.shape;
        vsh.enabled = true;
        vsh.shapeType = ParticleSystemShapeType.Circle;
        vsh.radius = Mathf.Clamp(bossHeight * 0.65f, 1.8f, 4.2f);
        vortex.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
        var vel = vortex.velocityOverLifetime;
        vel.enabled = true;
        vel.orbitalY = 3.8f;
        vel.y = 3.2f;
        ConfigureSizeFadeOut(vortex, Color.white, accentColor);
        vortex.Play();
    }

    /// <summary>Purple Eater Phase 2 Soul Singularity swirling inward vortex particles.</summary>
    public static void SpawnSoulSingularityVortex(Vector3 floorCenter, float radius, Color accentColor, float duration)
    {
        var ps = CreateBaseParticle("Vfx_SoulSingularity", floorCenter + Vector3.up * 0.65f);
        var main = ps.main;
        main.duration = Mathf.Max(0.5f, duration);
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 0.90f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(-radius * 0.95f, -radius * 0.55f); // pulls inward!
        main.startSize = new ParticleSystem.MinMaxCurve(0.42f, 1.05f);
        main.maxParticles = 140;

        var em = ps.emission;
        em.enabled = true;
        em.rateOverTime = 90f;

        var sh = ps.shape;
        sh.enabled = true;
        sh.shapeType = ParticleSystemShapeType.Circle;
        sh.radius = Mathf.Clamp(radius, 3f, 14f);
        sh.radiusThickness = 0.25f;
        ps.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.orbitalZ = 3.2f;

        ConfigureSizeFadeOut(ps, accentColor, Color.white);
        ps.Play();
    }

    /// <summary>Boss Intro Roar intimidation shockwave + dust burst.</summary>
    public static void SpawnIntroRoarRipple(Vector3 floorPos, Color accentColor, float radius = 6.5f)
    {
        SpawnSlashArcParticles(floorPos, Vector3.forward, radius, accentColor);
    }

    /// <summary>Golden + Boss-themed victory dissolution burst when a Boss is defeated!</summary>
    public static void SpawnBossDefeatDissolve(Vector3 centerPos, Color accentColor, float scale = 4.0f)
    {
        Color gold = new Color(1f, 0.85f, 0.28f, 1f);
        SpawnImpactBurst(centerPos, Mathf.Clamp(scale * 1.4f, 4.5f, 8.5f), gold, accentColor, particleCount: 78);

        var motes = CreateBaseParticle("Vfx_BossDefeatMotes", centerPos);
        var m = motes.main;
        m.duration = 1.6f;
        m.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.8f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.72f);
        m.gravityModifier = -0.35f; // rises gently into the sky!
        var em = motes.emission;
        em.enabled = true;
        em.rateOverTime = 42f;
        var sh = motes.shape;
        sh.enabled = true;
        sh.shapeType = ParticleSystemShapeType.Sphere;
        sh.radius = Mathf.Clamp(scale * 0.55f, 1.4f, 3.6f);
        ConfigureSizeFadeOut(motes, gold, Color.white);
        motes.Play();
    }

    /// <summary>Crisp metallic Weapon Clash / Perfect Parry / Heavy Strike spark shower at the exact point of impact!</summary>
    public static void SpawnWeaponClashSparks(Vector3 impactPoint, Color sparkColor, int sparkCount = 28)
    {
        var ps = CreateBaseParticle("Vfx_WeaponClashSparks", impactPoint);
        var main = ps.main;
        main.duration = 0.14f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.42f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(4.5f, 11.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.34f);
        main.gravityModifier = 1.35f;
        main.maxParticles = Mathf.Clamp(sparkCount + 8, 16, 64);

        var em = ps.emission;
        em.enabled = true;
        em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Clamp(sparkCount, 12, 48)) });

        var sh = ps.shape;
        sh.enabled = true;
        sh.shapeType = ParticleSystemShapeType.Sphere;
        sh.radius = 0.22f;

        var rend = ps.GetComponent<ParticleSystemRenderer>();
        rend.renderMode = ParticleSystemRenderMode.Stretch;
        rend.velocityScale = 0.08f;
        rend.lengthScale = 1.8f;

        ConfigureSizeFadeOut(ps, Color.Lerp(sparkColor, Color.white, 0.55f), sparkColor);
        ps.Play();
    }

    /// <summary>Attaches a lightweight looping elemental status aura to a player/target while a debuff is active.</summary>
    public static ParticleSystem SpawnLoopingStatusAura(Transform target, Color primaryColor, Color secondaryColor, string name)
    {
        if (target == null) return null;
        var ps = CreateBaseParticle(name, target.position + Vector3.up * 0.9f, target);
        ps.transform.localPosition = new Vector3(0f, 0.95f, 0f);
        var main = ps.main;
        main.loop = true;
        main.duration = 1.0f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.80f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.4f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.26f, 0.58f);
        main.gravityModifier = -0.25f;
        main.stopAction = ParticleSystemStopAction.None;

        var em = ps.emission;
        em.enabled = true;
        em.rateOverTime = 16f;

        var sh = ps.shape;
        sh.enabled = true;
        sh.shapeType = ParticleSystemShapeType.Sphere;
        sh.radius = 0.55f;

        ConfigureSizeFadeOut(ps, primaryColor, secondaryColor);
        ps.Play();
        return ps;
    }

    /// <summary>Spawns a glowing projectile orb with a TrailRenderer for Ranged Monsters (Slime Acid / Goblin Firebolt / Demon Orb).</summary>
    public static IEnumerator FlyTrailProjectileRoutine(
        Vector3 startPos, Vector3 targetPos, Color color, float speed, float arcHeight, Action onImpact = null)
    {
        var orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        orb.name = "MonsterRangedProjectile";
        var col = orb.GetComponent<Collider>();
        if (col != null) UnityEngine.Object.Destroy(col);
        orb.transform.position = startPos;
        orb.transform.localScale = Vector3.one * 0.42f;
        var mr = orb.GetComponent<Renderer>();
        if (mr != null)
        {
            mr.shadowCastingMode = ShadowCastingMode.Off;
            UrpMaterialHelper.ApplyTransparentColor(mr, new Color(color.r, color.g, color.b, 0.95f));
        }

        var tr = orb.AddComponent<TrailRenderer>();
        tr.time = 0.24f;
        tr.startWidth = 0.32f;
        tr.endWidth = 0.04f;
        tr.sharedMaterial = GetSharedTrailMaterial();
        tr.startColor = Color.Lerp(color, Color.white, 0.3f);
        tr.endColor = new Color(color.r, color.g, color.b, 0f);

        float dist = Mathf.Max(0.5f, Vector3.Distance(startPos, targetPos));
        float dur = Mathf.Clamp(dist / Mathf.Max(4f, speed), 0.18f, 1.45f);
        UnityEngine.Object.Destroy(orb, dur + 0.55f);
        float t = 0f;
        Vector3 prevPos = startPos;
        Vector3 impactPos = targetPos;
        while (t < dur && orb != null)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / dur);
            Vector3 p = Vector3.Lerp(startPos, targetPos, u);
            p.y += Mathf.Sin(u * Mathf.PI) * arcHeight;
            Vector3 seg = p - prevPos;
            float segLen = seg.magnitude;
            if (segLen > 0.01f && Physics.Raycast(prevPos, seg / segLen, out RaycastHit wallHit, segLen, ~0, QueryTriggerInteraction.Ignore))
            {
                if (wallHit.collider != null &&
                    wallHit.collider.GetComponentInParent<PlayerCombat>() == null &&
                    wallHit.collider.GetComponentInParent<EnemyNPC>() == null)
                {
                    impactPos = wallHit.point;
                    orb.transform.position = impactPos;
                    break;
                }
            }
            prevPos = p;
            orb.transform.position = p;
            yield return null;
        }

        if (orb != null) UnityEngine.Object.Destroy(orb);
        SpawnImpactBurst(impactPos, 1.4f, Color.Lerp(color, Color.white, 0.35f), color, particleCount: 18);
        onImpact?.Invoke();
    }

    /// <summary>Emerald healing tether beam connecting a Support Shaman monster to an injured camp ally.</summary>
    public static IEnumerator SupportHealBeamRoutine(Transform caster, Transform ally, float duration)
    {
        if (caster == null || ally == null) yield break;
        var go = new GameObject("Vfx_ShamanHealBeam");
        UnityEngine.Object.Destroy(go, Mathf.Max(0.5f, duration) + 0.55f);
        var lr = go.AddComponent<LineRenderer>();
        lr.positionCount = 2;
        lr.startWidth = 0.18f;
        lr.endWidth = 0.26f;
        lr.sharedMaterial = GetSharedTrailMaterial();
        lr.startColor = new Color(0.25f, 1.0f, 0.55f, 0.92f);
        lr.endColor = new Color(0.60f, 1.0f, 0.78f, 0.92f);
        lr.shadowCastingMode = ShadowCastingMode.Off;
        lr.receiveShadows = false;

        float elapsed = 0f;
        while (elapsed < duration && caster != null && ally != null && go != null)
        {
            elapsed += Time.deltaTime;
            lr.SetPosition(0, caster.position + Vector3.up * 0.9f);
            lr.SetPosition(1, ally.position + Vector3.up * 0.9f);
            yield return null;
        }
        if (go != null) UnityEngine.Object.Destroy(go);
    }

    private static readonly RaycastHit[] s_decalGroundHits = new RaycastHit[32];

    /// <summary>Spawns a slope-aligned cracked/scorched/frosted ground decal that lingers after Boss slams &amp; skills, then fades smoothly.</summary>
    public static void SpawnGroundDecal(Vector3 groundCenter, float radius, Color tint, float lingerSeconds = 4.6f)
    {
        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = "BossVfx_GroundDecal";
        var col = quad.GetComponent<Collider>();
        if (col != null) UnityEngine.Object.Destroy(col);

        Vector3 pos = groundCenter + Vector3.up * 0.06f;
        Quaternion rot = Quaternion.Euler(90f, UnityEngine.Random.Range(0f, 360f), 0f);
        int hitCount = Physics.RaycastNonAlloc(
            new Vector3(groundCenter.x, groundCenter.y + 3.0f, groundCenter.z),
            Vector3.down,
            s_decalGroundHits,
            8.0f,
            ~0,
            QueryTriggerInteraction.Ignore);
        bool foundGround = false;
        float bestDelta = float.MaxValue;
        RaycastHit bestHit = default;
        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit h = s_decalGroundHits[i];
            Collider hc = h.collider;
            if (hc == null || h.normal.y < 0.65f) continue;
            if (hc.attachedRigidbody != null || hc is CharacterController) continue;
            if (hc.gameObject.layer == 4) continue;
            if (hc.GetComponentInParent<EnemyNPC>() != null) continue;
            if (hc.GetComponentInParent<PlayerCombat>() != null) continue;
            if (hc.GetComponentInParent<LootChest>() != null) continue;
            if (hc.GetComponentInParent<WorldItem>() != null) continue;
            if (hc.GetComponentInParent<LocalPersonalLoot>() != null) continue;
            if (hc.GetComponentInParent<TeleportWaystone>() != null) continue;
            if (hc.name.IndexOf("Water", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (hc.name.IndexOf("NoCol", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;

            float delta = Mathf.Abs(h.point.y - groundCenter.y);
            if (!foundGround || delta < bestDelta)
            {
                bestDelta = delta;
                bestHit = h;
                foundGround = true;
            }
        }
        if (foundGround)
        {
            pos = bestHit.point + bestHit.normal * 0.055f;
            rot = Quaternion.FromToRotation(Vector3.up, bestHit.normal) * Quaternion.Euler(90f, UnityEngine.Random.Range(0f, 360f), 0f);
        }

        quad.transform.SetPositionAndRotation(pos, rot);
        float d = Mathf.Clamp(radius * 2.1f, 1.8f, 24f);
        quad.transform.localScale = new Vector3(d, d, 1f);

        var mr = quad.GetComponent<MeshRenderer>();
        if (mr != null)
        {
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            var instMat = new Material(GetSharedDecalBaseMaterial());
            Color startCol = new Color(tint.r, tint.g, tint.b, 0.84f);
            if (instMat.HasProperty("_Color")) instMat.SetColor("_Color", startCol);
            if (instMat.HasProperty("_BaseColor")) instMat.SetColor("_BaseColor", startCol);
            mr.sharedMaterial = instMat;
            var fader = quad.AddComponent<GroundDecalAutoFade>();
            fader.Init(instMat, startCol, Mathf.Max(0.8f, lingerSeconds));
        }
        LegacyBossVfxCreated?.Invoke(quad);
    }

    /// <summary>Attaches a sleek weapon slash TrailRenderer to a Boss weapon/claw bone (emitting toggled during swings).</summary>
    public static TrailRenderer AttachWeaponTrail(Transform bone, Color accentColor, float width = 0.28f)
    {
        if (bone == null) return null;
        var go = new GameObject("BossVfx_WeaponTrail");
        go.transform.SetParent(bone, false);
        go.transform.localPosition = Vector3.zero;
        var tr = go.AddComponent<TrailRenderer>();
        tr.time = 0.22f;
        tr.minVertexDistance = 0.12f;
        tr.startWidth = Mathf.Clamp(width, 0.14f, 0.55f);
        tr.endWidth = 0.02f;
        tr.sharedMaterial = GetSharedTrailMaterial();
        tr.startColor = new Color(Mathf.Min(1f, accentColor.r + 0.35f), Mathf.Min(1f, accentColor.g + 0.35f), Mathf.Min(1f, accentColor.b + 0.35f), 0.92f);
        tr.endColor = new Color(accentColor.r, accentColor.g, accentColor.b, 0f);
        tr.shadowCastingMode = ShadowCastingMode.Off;
        tr.receiveShadows = false;
        tr.emitting = false;
        LegacyBossVfxCreated?.Invoke(go);
        return tr;
    }

    /// <summary>Spawns soft dust/ember puffs beneath giant boss footsteps or heavy landings.</summary>
    public static void SpawnFootstepDust(Vector3 footPos, float scale = 1.0f, Color? tint = null)
    {
        Color c = tint ?? new Color(0.82f, 0.78f, 0.70f, 0.68f);
        var ps = CreateBaseParticle("BossVfx_FootDust", footPos + Vector3.up * 0.12f);
        var main = ps.main;
        main.duration = 0.16f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.62f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.9f * scale, 2.4f * scale);
        main.startSize = new ParticleSystem.MinMaxCurve(0.40f * scale, 0.95f * scale);
        main.gravityModifier = -0.06f;
        main.maxParticles = 18;

        var em = ps.emission;
        em.enabled = true;
        em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, 10) });

        var sh = ps.shape;
        sh.enabled = true;
        sh.shapeType = ParticleSystemShapeType.Circle;
        sh.radius = Mathf.Clamp(0.45f * scale, 0.25f, 1.4f);

        ConfigureSizeFadeOut(ps, c, new Color(c.r, c.g, c.b, 0f));
        ps.Play();
    }

    /// <summary>Attaches a persistent Golden Champion Aura onto Rare Champion normal monsters.</summary>
    public static ParticleSystem AttachChampionGoldenAura(Transform target, float radius = 0.65f)
    {
        if (target == null) return null;
        return SpawnLoopingStatusAura(target, new Color(1.0f, 0.88f, 0.28f, 0.92f), new Color(1.0f, 0.56f, 0.10f, 0.85f), "Vfx_ChampionAura");
    }

    /// <summary>Spawns a glowing floating crystal/totem pillar + disrupt ring for interactive Boss Arena Gimmicks.</summary>
    public static GameObject SpawnArenaGimmickObject(Vector3 floorPos, float ringRadius, Color color, string name)
    {
        var root = new GameObject(name);
        root.transform.position = floorPos;

        // Floating glowing crystal/totem core
        var crystal = GameObject.CreatePrimitive(PrimitiveType.Cube);
        crystal.name = "Core";
        var cCol = crystal.GetComponent<Collider>();
        if (cCol != null) UnityEngine.Object.Destroy(cCol);
        crystal.transform.SetParent(root.transform, false);
        crystal.transform.localPosition = new Vector3(0f, 1.55f, 0f);
        crystal.transform.localRotation = Quaternion.Euler(45f, 45f, 0f);
        crystal.transform.localScale = new Vector3(0.75f, 1.35f, 0.75f);
        var mr = crystal.GetComponent<Renderer>();
        if (mr != null) UrpMaterialHelper.ApplyTransparentColor(mr, new Color(color.r, color.g, color.b, 0.92f), disableShadows: true);

        // Disrupt circle on ground
        var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        ring.name = "DisruptRing";
        var rCol = ring.GetComponent<Collider>();
        if (rCol != null) UnityEngine.Object.Destroy(rCol);
        ring.transform.SetParent(root.transform, false);
        ring.transform.localPosition = new Vector3(0f, 0.08f, 0f);
        ring.transform.localScale = new Vector3(ringRadius * 2f, 0.025f, ringRadius * 2f);
        var rmr = ring.GetComponent<Renderer>();
        if (rmr != null) UrpMaterialHelper.ApplyTransparentColor(rmr, new Color(color.r, color.g, color.b, 0.38f), disableShadows: true);

        SpawnLoopingStatusAura(root.transform, Color.Lerp(color, Color.white, 0.35f), color, "GimmickAura");
        UnityEngine.Object.Destroy(root, 15.0f);
        return root;
    }

    private sealed class GroundDecalAutoFade : MonoBehaviour
    {
        private Material _mat;
        private Color _baseCol;
        private float _dur;
        private float _elapsed;

        public void Init(Material mat, Color baseCol, float duration)
        {
            _mat = mat;
            _baseCol = baseCol;
            _dur = duration;
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;
            if (_elapsed >= _dur)
            {
                if (_mat != null) Destroy(_mat);
                Destroy(gameObject);
                return;
            }
            if (_mat != null && _elapsed > _dur * 0.55f)
            {
                float fade = 1f - Mathf.Clamp01((_elapsed - _dur * 0.55f) / (_dur * 0.45f));
                Color c = new Color(_baseCol.r, _baseCol.g, _baseCol.b, _baseCol.a * fade);
                if (_mat.HasProperty("_Color")) _mat.SetColor("_Color", c);
                if (_mat.HasProperty("_BaseColor")) _mat.SetColor("_BaseColor", c);
            }
        }
    }
}
