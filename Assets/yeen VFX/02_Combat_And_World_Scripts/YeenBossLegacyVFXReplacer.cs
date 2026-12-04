using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// ปิดการแสดงผลของเอฟเฟกต์บอสแบบเก่าทั้งหมดจาก BossVfxFactory / MonsterEnemyNPC
/// เพื่อให้บอสแสดงผลเฉพาะเอฟเฟกต์บอสในโฟลเดอร์ Assets/yeen VFX เท่านั้น (ไม่แก้ไขโค้ดเพื่อนแม้แต่บรรทัดเดียว)
/// - ซ่อนเฉพาะ Renderer / ParticleSystem / TrailRenderer โดยไม่ Destroy ตัว GameObject
///   เพื่อไม่ให้ Coroutine ของเพื่อนใน MonsterEnemyNPC.cs เกิด MissingReferenceException
/// - สำหรับบอสทั้ง 5 ตัว (DragonFly, PurpleEater, Minotaur, LordOfDeath, TheUnknown Trio):
///   ใช้เฉพาะสคริปต์เอฟเฟกต์บอสใน Assets/yeen VFX 100% ไม่มีเอฟเฟกต์เก่าซ้อนทับ
/// - สำหรับ BossOgre / บอสทั่วไปที่ไม่มีสคริปต์เฉพาะ: แทนที่ด้วยคลื่นฟัน/ระเบิด AAA จาก yeen VFX
/// </summary>
public static class YeenBossLegacyVFXReplacer
{
    private enum BossVfxTheme
    {
        GenericOgre,
        DragonUsurper,
        DragonSoulEater,
        Minotaur,
        LordOfDeath,
        TheUnknownTrio
    }

    private static readonly HashSet<int> ProcessedIds = new HashSet<int>();
    private static float _nextFallbackScanUnscaledTime;

    // ชื่อ GameObject เอฟเฟกต์บอสเก่าทั้งหมดที่สร้างโดย BossVfxFactory และ MonsterEnemyNPC
    private static readonly string[] LegacyBossVfxExactNames =
    {
        "Vfx_DragonFlameBreath",
        "BossFlameBreathVFX",
        "Vfx_BossImpactBurst",
        "Vfx_BossImpactPillar",
        "Vfx_BossSlashArc",
        "BossMultiPointImpactVFX",
        "BossMultiPointTelegraphVFX",
        "BossThemedDiscTelegraphVFX",
        "BossLaneTelegraphVFX",
        "BossConeTelegraphVFX",
        "BossSlamTelegraphVFX",
        "BossVfx_WeaponTrail",
        "Vfx_BossGroundDecal",
        "Vfx_BossDecal",
        "Vfx_BossTrailProjectile",
        "Vfx_SoulSingularity"
    };

    // Shared AAA procedural assets for GenericOgre fallback
    private static Mesh _slashArcMesh;
    private static Mesh _pillarMesh;
    private static Mesh _rockChunkMesh;
    private static Texture2D _slashTex;
    private static Texture2D _ringTex;
    private static Texture2D _glowTex;
    private static Material _rockLitMat;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        ProcessedIds.Clear();
        _nextFallbackScanUnscaledTime = 0f;
        _slashArcMesh = null;
        _pillarMesh = null;
        _rockChunkMesh = null;
        _slashTex = null;
        _ringTex = null;
        _glowTex = null;
        _rockLitMat = null;
    }

    /// <summary>Event-driven zero-allocation interception ทันทีที่ BossVfxFactory สร้าง GameObject (แทน FindObjectsByType ทุกเฟรม)</summary>
    public static void HandleBossVfxCreatedEvent(GameObject go)
    {
        if (go == null || !IsLegacyBossVfxObject(go)) return;
        int id = go.GetHashCode();
        if (ProcessedIds.Contains(id)) return;
        ProcessedIds.Add(id);

        Vector3 pos = go.transform.position;
        Vector3 fwd = go.transform.forward;
        string n = go.name;
        BossVfxTheme theme = DetectNearestBossTheme(pos, out _);

        SuppressHierarchyVisuals(go);

        if (theme == BossVfxTheme.GenericOgre)
        {
            if (n == "Vfx_BossSlashArc") SpawnAAABossSlashArc(pos, fwd);
            else if (n == "Vfx_BossImpactBurst") SpawnAAABossImpactBurst(pos);
        }
    }

    public static void TickReplaceLegacyBossVFX()
    {
        // จำกัด Fallback Scan เฉพาะตอนมีบอสกำลังสู้อยู่ใกล้กล้องจริง และรันทุก 0.45 วิ (ลดภาระ FindObjectsByType ลง >96%!)
        if (Time.unscaledTime < _nextFallbackScanUnscaledTime) return;
        _nextFallbackScanUnscaledTime = Time.unscaledTime + 0.45f;

        bool hasNearbyCombatBoss = false;
        Camera cam = MultiplayerPerformanceManager.CachedMainCamera;
        Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;
        var enemies = EnemyNPC.All;
        for (int i = 0; i < enemies.Count; i++)
        {
            var e = enemies[i];
            if (e == null || !e.IsSpawned || !e.IsBoss || !e.IsAlive) continue;
            if (e.State == NpcState.Idle || e.State == NpcState.Patrol) continue;
            if (cam == null || (e.transform.position - camPos).sqrMagnitude <= 65f * 65f)
            {
                hasNearbyCombatBoss = true;
                break;
            }
        }
        if (!hasNearbyCombatBoss) return;

        // 1. ซ่อน ParticleSystem เก่าของบอสทั้งหมด
        ParticleSystem[] allPs = UnityEngine.Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None);
        for (int i = 0; i < allPs.Length; i++)
        {
            ParticleSystem ps = allPs[i];
            if (ps == null) continue;
            GameObject go = ps.gameObject;
            int id = go.GetHashCode();
            if (ProcessedIds.Contains(id)) continue;

            if (!IsLegacyBossVfxObject(go)) continue;
            ProcessedIds.Add(id);

            Vector3 pos = go.transform.position;
            Vector3 fwd = go.transform.forward;
            string n = go.name;
            BossVfxTheme theme = DetectNearestBossTheme(pos, out _);

            SuppressHierarchyVisuals(go);

            // บอสทั้ง 5 ตัวใช้เอฟเฟกต์เฉพาะจาก yeen VFX อยู่แล้ว (ไม่เสกซ้ำ)
            // ส่วน BossOgre / บอสทั่วไปให้ใช้เอฟเฟกต์ AAA จาก yeen VFX แทนที่
            if (theme == BossVfxTheme.GenericOgre)
            {
                if (n == "Vfx_BossSlashArc") SpawnAAABossSlashArc(pos, fwd);
                else if (n == "Vfx_BossImpactBurst") SpawnAAABossImpactBurst(pos);
            }
        }

        // 2. ซ่อน MeshRenderer / Disc / Cone / Lane / FlameCone / MultiPoint เก่าของบอสทั้งหมด
        MeshRenderer[] allMeshes = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
        for (int i = 0; i < allMeshes.Length; i++)
        {
            MeshRenderer mr = allMeshes[i];
            if (mr == null || !mr.enabled) continue;
            Transform root = FindLegacyBossVfxRoot(mr.transform);
            if (root == null) continue;

            int id = root.gameObject.GetHashCode();
            if (!ProcessedIds.Contains(id)) ProcessedIds.Add(id);
            SuppressHierarchyVisuals(root.gameObject);
        }

        // 3. ซ่อน TrailRenderer เก่าของบอส (BossVfx_WeaponTrail / Projectile Trail)
        TrailRenderer[] allTrails = UnityEngine.Object.FindObjectsByType<TrailRenderer>(FindObjectsSortMode.None);
        for (int i = 0; i < allTrails.Length; i++)
        {
            TrailRenderer tr = allTrails[i];
            if (tr == null || !tr.enabled) continue;
            Transform root = FindLegacyBossVfxRoot(tr.transform);
            if (root == null) continue;

            int id = root.gameObject.GetHashCode();
            if (!ProcessedIds.Contains(id)) ProcessedIds.Add(id);
            SuppressHierarchyVisuals(root.gameObject);
        }
    }

    private static bool IsLegacyBossVfxObject(GameObject go)
    {
        if (go == null) return false;
        string n = go.name;
        // ไม่ยุ่งกับเอฟเฟกต์ของ yeen VFX เด็ดขาด
        if (n.StartsWith("YeenVFX_", StringComparison.Ordinal) || n.StartsWith("VFX_", StringComparison.Ordinal))
            return false;

        for (int i = 0; i < LegacyBossVfxExactNames.Length; i++)
        {
            if (string.Equals(n, LegacyBossVfxExactNames[i], StringComparison.Ordinal))
                return true;
        }

        return n.StartsWith("Vfx_Boss", StringComparison.Ordinal)
            || n.StartsWith("BossVfx_", StringComparison.Ordinal)
            || (n.StartsWith("Boss", StringComparison.Ordinal) && n.EndsWith("VFX", StringComparison.Ordinal));
    }

    private static Transform FindLegacyBossVfxRoot(Transform t)
    {
        Transform cur = t;
        int depth = 0;
        while (cur != null && depth < 4)
        {
            if (IsLegacyBossVfxObject(cur.gameObject)) return cur;
            cur = cur.parent;
            depth++;
        }
        return null;
    }

    private static void SuppressHierarchyVisuals(GameObject root)
    {
        if (root == null) return;

        ParticleSystem[] pss = root.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < pss.Length; i++)
        {
            if (pss[i] == null) continue;
            pss[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var ren = pss[i].GetComponent<ParticleSystemRenderer>();
            if (ren != null) ren.enabled = false;
        }

        MeshRenderer[] mrs = root.GetComponentsInChildren<MeshRenderer>(true);
        for (int i = 0; i < mrs.Length; i++)
        {
            if (mrs[i] != null) mrs[i].enabled = false;
        }

        TrailRenderer[] trs = root.GetComponentsInChildren<TrailRenderer>(true);
        for (int i = 0; i < trs.Length; i++)
        {
            if (trs[i] == null) continue;
            trs[i].emitting = false;
            trs[i].Clear();
            trs[i].enabled = false;
        }

        LineRenderer[] lrs = root.GetComponentsInChildren<LineRenderer>(true);
        for (int i = 0; i < lrs.Length; i++)
        {
            if (lrs[i] != null) lrs[i].enabled = false;
        }
    }

    // =========================================================================
    // AAA REPLACEMENT FOR GENERIC BOSSES (e.g. BossOgre)
    // =========================================================================

    private static void SpawnAAABossSlashArc(Vector3 pos, Vector3 forward)
    {
        EnsureAssets();
        Color primary = new Color(1.00f, 0.42f, 0.12f);
        Color core = new Color(1.00f, 0.88f, 0.58f);
        Color secondary = new Color(0.58f, 0.12f, 0.04f);

        Quaternion rot = forward.sqrMagnitude > 0.001f
            ? Quaternion.LookRotation(forward.normalized, Vector3.up)
            : Quaternion.identity;

        GameObject root = new GameObject("YeenVFX_AAABossSlash_GenericOgre");
        root.transform.SetPositionAndRotation(pos + Vector3.up * 0.65f, rot);

        Material slashMat = CreateAdditiveMat(primary * 4.5f, _slashTex);
        Material sparkMat = CreateAdditiveMat(core * 4.2f, _glowTex);

        ParticleSystem psArc = CreateStoppedPS(root.transform, "L1_3DRazorSlashArc");
        var m = psArc.main;
        m.duration = 0.34f; m.loop = false; m.playOnAwake = false;
        m.startLifetime = 0.28f; m.startSpeed = 2.8f; m.startSize = 2.85f;
        var em = psArc.emission; em.rateOverTime = 0f; em.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
        var sh = psArc.shape; sh.enabled = false;
        var rotMod = psArc.rotationOverLifetime; rotMod.enabled = true; rotMod.separateAxes = true; rotMod.y = -520f * Mathf.Deg2Rad;
        var col = psArc.colorOverLifetime; col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(core, 0f), new GradientColorKey(primary, 0.42f), new GradientColorKey(secondary, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.10f), new GradientAlphaKey(0.85f, 0.55f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(g);
        var ren = psArc.GetComponent<ParticleSystemRenderer>();
        ren.renderMode = ParticleSystemRenderMode.Mesh; ren.mesh = _slashArcMesh;
        ren.alignment = ParticleSystemRenderSpace.Local; ren.material = slashMat;

        ParticleSystem psSparks = CreateStoppedPS(root.transform, "L2_SlashSparks");
        var ms = psSparks.main;
        ms.duration = 0.50f; ms.loop = false; ms.playOnAwake = false;
        ms.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.44f);
        ms.startSpeed = new ParticleSystem.MinMaxCurve(7.5f, 15.5f);
        ms.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.15f);
        ms.gravityModifier = 0.65f;
        var ems = psSparks.emission; ems.rateOverTime = 0f; ems.SetBursts(new[] { new ParticleSystem.Burst(0f, 26) });
        var shs = psSparks.shape; shs.enabled = true; shs.shapeType = ParticleSystemShapeType.Cone; shs.angle = 38f; shs.radius = 0.55f;
        var rens = psSparks.GetComponent<ParticleSystemRenderer>();
        rens.renderMode = ParticleSystemRenderMode.Stretch; rens.velocityScale = 0.055f; rens.lengthScale = 4.2f; rens.material = sparkMat;

        psArc.Play(true);
        psSparks.Play(true);
        UnityEngine.Object.Destroy(root, 1.35f);
    }

    private static void SpawnAAABossImpactBurst(Vector3 pos)
    {
        EnsureAssets();
        Color primary = new Color(1.00f, 0.42f, 0.12f);
        Color core = new Color(1.00f, 0.88f, 0.58f);
        Color secondary = new Color(0.58f, 0.12f, 0.04f);

        GameObject root = new GameObject("YeenVFX_AAABossImpact_GenericOgre");
        root.transform.position = pos;

        Material ringMat = CreateAdditiveMat(primary * 4.4f, _ringTex);
        Material sparkMat = CreateAdditiveMat(core * 4.6f, _glowTex);

        ParticleSystem psRing = CreateStoppedPS(root.transform, "L1_GroundShockwave");
        var mr = psRing.main;
        mr.duration = 0.65f; mr.loop = false; mr.playOnAwake = false;
        mr.startLifetime = 0.50f; mr.startSpeed = 0f; mr.startSize = 7.2f;
        var emr = psRing.emission; emr.rateOverTime = 0f;
        emr.SetBursts(new[] { new ParticleSystem.Burst(0f, 1), new ParticleSystem.Burst(0.07f, 1) });
        var shr = psRing.shape; shr.enabled = false;
        var szr = psRing.sizeOverLifetime; szr.enabled = true;
        szr.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.22f), new Keyframe(0.55f, 1.05f), new Keyframe(1f, 1.32f)));
        var colr = psRing.colorOverLifetime; colr.enabled = true;
        Gradient gr = new Gradient();
        gr.SetKeys(
            new[] { new GradientColorKey(core, 0f), new GradientColorKey(primary, 0.45f), new GradientColorKey(secondary, 1f) },
            new[] { new GradientAlphaKey(0.96f, 0f), new GradientAlphaKey(0.70f, 0.45f), new GradientAlphaKey(0f, 1f) });
        colr.color = new ParticleSystem.MinMaxGradient(gr);
        var renr = psRing.GetComponent<ParticleSystemRenderer>();
        renr.renderMode = ParticleSystemRenderMode.HorizontalBillboard; renr.material = ringMat;

        ParticleSystem psRocks = CreateStoppedPS(root.transform, "L2_Bouncing3DDebris");
        var mk = psRocks.main;
        mk.duration = 1.6f; mk.loop = false; mk.playOnAwake = false;
        mk.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.45f);
        mk.startSpeed = new ParticleSystem.MinMaxCurve(5.5f, 12.0f);
        mk.startSize = new ParticleSystem.MinMaxCurve(0.32f, 0.72f);
        mk.gravityModifier = 2.3f;
        mk.startRotation3D = true;
        mk.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        mk.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        mk.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        var emk = psRocks.emission; emk.rateOverTime = 0f; emk.SetBursts(new[] { new ParticleSystem.Burst(0f, 16) });
        var shk = psRocks.shape; shk.enabled = true; shk.shapeType = ParticleSystemShapeType.Cone; shk.angle = 48f; shk.radius = 0.75f; shk.rotation = new Vector3(-90f, 0f, 0f);
        var colk = psRocks.collision; colk.enabled = true; colk.type = ParticleSystemCollisionType.World; colk.mode = ParticleSystemCollisionMode.Collision3D;
        colk.bounce = 0.45f; colk.dampen = 0.30f;
        var renk = psRocks.GetComponent<ParticleSystemRenderer>();
        renk.renderMode = ParticleSystemRenderMode.Mesh; renk.mesh = _rockChunkMesh; renk.material = _rockLitMat;

        ParticleSystem psSparks = CreateStoppedPS(root.transform, "L3_ImpactStreaks");
        var ms = psSparks.main;
        ms.duration = 0.75f; ms.loop = false; ms.playOnAwake = false;
        ms.startLifetime = new ParticleSystem.MinMaxCurve(0.30f, 0.65f);
        ms.startSpeed = new ParticleSystem.MinMaxCurve(8f, 16f);
        ms.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
        ms.gravityModifier = 0.85f;
        var ems = psSparks.emission; ems.rateOverTime = 0f; ems.SetBursts(new[] { new ParticleSystem.Burst(0f, 28) });
        var shs = psSparks.shape; shs.enabled = true; shs.shapeType = ParticleSystemShapeType.Cone; shs.angle = 42f; shs.radius = 0.75f; shs.rotation = new Vector3(-90f, 0f, 0f);
        var rens = psSparks.GetComponent<ParticleSystemRenderer>();
        rens.renderMode = ParticleSystemRenderMode.Stretch; rens.velocityScale = 0.055f; rens.lengthScale = 4.4f; rens.material = sparkMat;

        psRing.Play(true);
        psRocks.Play(true);
        psSparks.Play(true);
        UnityEngine.Object.Destroy(root, 2.2f);
    }

    private static BossVfxTheme DetectNearestBossTheme(Vector3 worldPos, out EnemyNPC nearestBoss)
    {
        nearestBoss = null;
        float bestSqr = 45f * 45f;
        var enemies = EnemyNPC.All;
        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyNPC e = enemies[i];
            if (e == null || !e.IsSpawned || !e.IsBoss) continue;
            float sqr = (e.transform.position - worldPos).sqrMagnitude;
            if (sqr < bestSqr)
            {
                bestSqr = sqr;
                nearestBoss = e;
            }
        }

        if (nearestBoss == null) return BossVfxTheme.GenericOgre;
        string n = nearestBoss.gameObject.name.ToLowerInvariant();
        if (n.Contains("dragonfly") || n.Contains("usurper")) return BossVfxTheme.DragonUsurper;
        if (n.Contains("purpleeater") || n.Contains("souleater")) return BossVfxTheme.DragonSoulEater;
        if (n.Contains("minotaur")) return BossVfxTheme.Minotaur;
        if (n.Contains("lord") || n.Contains("necromancer")) return BossVfxTheme.LordOfDeath;
        if (n.Contains("unknown") || n.Contains("demonboss4")) return BossVfxTheme.TheUnknownTrio;
        return BossVfxTheme.GenericOgre;
    }

    private static void EnsureAssets()
    {
        if (_slashArcMesh == null) _slashArcMesh = MMOUnknownTrioClawBloodVFX.CreateCurvedClawArc3DMesh("YeenBoss_AAASlashArc", 36, 155f);
        if (_pillarMesh == null) _pillarMesh = MMOLordOfDeathNecroPillarVFX.CreateNecroLightPillar3DMesh("YeenBoss_AAAPillar", 28, 12.0f);
        if (_rockChunkMesh == null) _rockChunkMesh = MMOMageSkillXStoneMeteorVFX.CreateNaturalStoneMeteor3DMesh("YeenBoss_AAARock");
        if (_slashTex == null) _slashTex = MMOUnknownTrioClawBloodVFX.GenerateTripleClawScratchTexture(512, 256);
        if (_ringTex == null) _ringTex = MMOMageSkillXStoneMeteorVFX.GenerateSeismicShockRingTexture(256);
        if (_glowTex == null) _glowTex = MMOUnknownTrioClawBloodVFX.GenerateClawTrailGlowTexture(128);

        if (_rockLitMat == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _rockLitMat = new Material(s);
            if (_rockLitMat.HasProperty("_BaseColor")) _rockLitMat.SetColor("_BaseColor", new Color(0.38f, 0.35f, 0.32f, 1f));
            if (_rockLitMat.HasProperty("_Smoothness")) _rockLitMat.SetFloat("_Smoothness", 0.2f);
        }
    }

    private static ParticleSystem CreateStoppedPS(Transform parent, string name)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        return ps;
    }

    private static Material CreateAdditiveMat(Color hdrColor, Texture2D tex)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                        ?? Shader.Find("Particles/Standard Unlit")
                        ?? Shader.Find("Sprites/Default");
        Material mat = new Material(shader);
        if (tex != null)
        {
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
        }
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", hdrColor);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", hdrColor);
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 2f);
        if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)BlendMode.One);
        if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
        if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", (int)CullMode.Off);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.EnableKeyword("_BLENDMODE_ADD");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.renderQueue = (int)RenderQueue.Transparent;
        return mat;
    }
}
