using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Editor Generator สำหรับสร้างระบบเอฟเฟกต์ "ยิงลูกไฟจอมเวทครบวงจร 4 เลเยอร์ (Arcane Mage Fireball & Explosion VFX)"
/// กดคลิกเดียวจากเมนู:
/// VFX Mentor/21. สร้างเอฟเฟกต์ยิงลูกไฟจอมเวท 4 เลเยอร์ (Mage Fireball VFX)
/// หรือ yeen VFX/17. [ใส่บน Player] สร้างเอฟเฟกต์ยิงลูกไฟจอมเวท 4 เลเยอร์ (Mage Fireball VFX)
/// จะสร้างไฟล์ทั้งหมดลงใน Assets/VFX_MageFireball อัตโนมัติ:
/// - T_ArcaneFireCircle.png (512x512 px): วงเวทย์อัคคี (วงแหวนคู่ + แถบอักขระ + ดาว 6 แฉก Hexagram + แกนแสง)
/// - T_FireballPlasma.png (256x256 px): เปลวไฟพลาสมาขอบหยักธรรมชาติด้วย Perlin Noise
/// - T_FireCoreGlow.png (128x128 px): แกนแสงทรงกลมฟุ้งนุ่มนวล
/// - T_FireShockwave.png (256x256 px): วงแหวนคลื่นความร้อนขอบคม
/// - Materials URP Additive HDR (Transparent, Additive, Cull = Off)
/// - 3 Prefabs ทำงานประสานกัน:
///   1) VFX_Fireball_CastCircle.prefab
///   2) VFX_Fireball_Projectile.prefab
///   3) VFX_Fireball_Explosion.prefab
/// พร้อมสร้าง Pivot_FireballCastOrigin และผูกเข้ากับตัวละครที่เลือกใน Hierarchy อัตโนมัติ
/// </summary>
public static class VFXMageFireballGenerator
{
    private const string OutputFolder = "Assets/yeen VFX/03_VFX_Prefabs_And_Assets/Generated_VFX/VFX_MageFireball";

    private const string CastCircleTexPath = OutputFolder + "/T_ArcaneFireCircle.png";
    private const string PlasmaTexPath = OutputFolder + "/T_FireballPlasma.png";
    private const string CoreGlowTexPath = OutputFolder + "/T_FireCoreGlow.png";
    private const string ShockwaveTexPath = OutputFolder + "/T_FireShockwave.png";

    private const string MatCastCirclePath = OutputFolder + "/Mat_Fireball_CastCircle_Add.mat";
    private const string MatCorePath = OutputFolder + "/Mat_Fireball_Core_Add.mat";
    private const string MatPlasmaPath = OutputFolder + "/Mat_Fireball_Plasma_Add.mat";
    private const string MatTrailPath = OutputFolder + "/Mat_Fireball_RibbonTrail_Add.mat";
    private const string MatEmbersPath = OutputFolder + "/Mat_Fireball_Embers_Add.mat";
    private const string MatSparksPath = OutputFolder + "/Mat_Fireball_ExplosionSparks_Add.mat";
    private const string MatShockwavePath = OutputFolder + "/Mat_Fireball_HeatShockwave_Add.mat";

    private const string CastCirclePrefabPath = OutputFolder + "/VFX_Fireball_CastCircle.prefab";
    private const string ProjectilePrefabPath = OutputFolder + "/VFX_Fireball_Projectile.prefab";
    private const string ExplosionPrefabPath = OutputFolder + "/VFX_Fireball_Explosion.prefab";

    [MenuItem("VFX Mentor/21. สร้างเอฟเฟกต์ยิงลูกไฟจอมเวท 4 เลเยอร์ (Mage Fireball VFX)")]
    [MenuItem("yeen VFX/17. [ใส่บน Player] สร้างเอฟเฟกต์ยิงลูกไฟจอมเวท 4 เลเยอร์ (Mage Fireball VFX)")]
    public static void GenerateMageFireballVFX()
    {
        EnsureFolderHierarchy(OutputFolder);

        // 1. วาดและบันทึกไฟล์ Texture 4 ใบด้วยสมการคณิตศาสตร์
        Texture2D castCircleTex = SaveTexturePng(GenerateArcaneFireCircleTexture(512), CastCircleTexPath);
        Texture2D plasmaTex = SaveTexturePng(GenerateFireballPlasmaTexture(256), PlasmaTexPath);
        Texture2D coreGlowTex = SaveTexturePng(GenerateFireCoreGlowTexture(128), CoreGlowTexPath);
        Texture2D shockwaveTex = SaveTexturePng(GenerateFireShockwaveTexture(256), ShockwaveTexPath);

        // 2. สร้าง Materials แบบ URP Additive HDR (ขับ HDR Intensity บน _BaseColor เพื่อ Bloom จริงใน Unity 6 URP)
        Material matCastCircle = CreateOrUpdateAdditiveMaterial(MatCastCirclePath, castCircleTex, 4.0f);
        Material matCore = CreateOrUpdateAdditiveMaterial(MatCorePath, coreGlowTex, 4.8f);
        Material matPlasma = CreateOrUpdateAdditiveMaterial(MatPlasmaPath, plasmaTex, 3.6f);
        Material matTrail = CreateOrUpdateAdditiveMaterial(MatTrailPath, coreGlowTex, 3.6f);
        Material matEmbers = CreateOrUpdateAdditiveMaterial(MatEmbersPath, coreGlowTex, 4.0f);
        Material matSparks = CreateOrUpdateAdditiveMaterial(MatSparksPath, coreGlowTex, 4.5f);
        Material matShockwave = CreateOrUpdateAdditiveMaterial(MatShockwavePath, shockwaveTex, 3.8f);

        Mesh quadMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");

        // 3. สร้างและบันทึก Prefabs ทั้ง 3 ชิ้นลงใน Assets/VFX_MageFireball
        GameObject castCirclePrefab = BuildAndSaveCastCirclePrefab(quadMesh, matCastCircle);
        GameObject projectilePrefab = BuildAndSaveProjectilePrefab(matCore, matPlasma, matTrail, matEmbers);
        GameObject explosionPrefab = BuildAndSaveExplosionPrefab(quadMesh, matCore, matPlasma, matSparks, matShockwave);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 4. สร้าง Pivot_FireballCastOrigin และผูกเข้ากับตัวละครที่เลือกใน Hierarchy อัตโนมัติ
        InstallOnSelectedCharacterOrCreateTester(castCirclePrefab, projectilePrefab, explosionPrefab);

        EditorGUIUtility.PingObject(projectilePrefab);
        Debug.Log($"[VFXMageFireballGenerator] สร้างระบบยิงลูกไฟจอมเวท 4 เลเยอร์ (3 Prefabs) สำเร็จที่: {OutputFolder}");
    }

    // =========================================================================
    // PREFAB 1: LAYER 1 (ARCANE FIRE CAST CIRCLE - 0.00s - 0.45s)
    // =========================================================================

    private static GameObject BuildAndSaveCastCirclePrefab(Mesh quadMesh, Material matCastCircle)
    {
        GameObject root = new GameObject("VFX_Fireball_CastCircle");
        try
        {
            ParticleSystem ps = CreateParticleLayer(root.transform, "L1_Anticipation_ArcaneFireCircle");

            var main = ps.main;
            main.duration = 0.45f;
            main.loop = false;
            main.playOnAwake = true;
            main.startDelay = 0.00f;
            main.startLifetime = 0.45f;
            main.startSpeed = 0f;
            main.startSize = 1.65f;
            main.startColor = Color.white; // HDR Intensity 4.0x ขับผ่าน Mat_Fireball_CastCircle_Add._BaseColor
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = 4;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0.00f, 1) });

            var shape = ps.shape;
            shape.enabled = false;

            // Rotation over Lifetime Z = 240 deg/s (Constant ครบทั้ง 3 แกนสำหรับ Unity 6)
            var rol = ps.rotationOverLifetime;
            rol.enabled = true;
            rol.separateAxes = true;
            rol.x = new ParticleSystem.MinMaxCurve(0f);
            rol.y = new ParticleSystem.MinMaxCurve(0f);
            rol.z = new ParticleSystem.MinMaxCurve(240f * Mathf.Deg2Rad);

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1.0f, new AnimationCurve(
                new Keyframe(0.00f, 0.24f, 5.2f, 5.2f),
                new Keyframe(0.26f, 1.04f, 0.35f, 0.35f),
                new Keyframe(0.78f, 1.12f, 0.0f, 0.0f),
                new Keyframe(1.00f, 0.00f, -4.0f, -4.0f)));

            var col = ps.colorOverLifetime;
            col.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1.00f, 0.90f, 0.46f), 0.00f),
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
            col.color = new ParticleSystem.MinMaxGradient(grad);

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = quadMesh;
            renderer.alignment = ParticleSystemRenderSpace.Local;
            renderer.sharedMaterial = matCastCircle;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sortingOrder = 11;

            return PrefabUtility.SaveAsPrefabAsset(root, CastCirclePrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    // =========================================================================
    // PREFAB 2: LAYER 2 & LAYER 3 (FIREBALL PROJECTILE + RIBBON TRAIL + EMBERS)
    // =========================================================================

    private static GameObject BuildAndSaveProjectilePrefab(
        Material matCore,
        Material matPlasma,
        Material matTrail,
        Material matEmbers)
    {
        GameObject root = new GameObject("VFX_Fireball_Projectile");
        try
        {
            // Layer 2A: Blazing Plasma Core (Billboard, Local, Start Size = 0.72, HDR 4.8x)
            ParticleSystem l2a = CreateParticleLayer(root.transform, "L2A_Main_FireballCore");
            var m2a = l2a.main;
            m2a.duration = 1.0f;
            m2a.loop = true;
            m2a.playOnAwake = true;
            m2a.startLifetime = 0.28f;
            m2a.startSpeed = 0f;
            m2a.startSize = 0.72f;
            m2a.startColor = Color.white; // HDR Intensity 4.8x ขับผ่าน Mat_Fireball_Core_Add._BaseColor
            m2a.simulationSpace = ParticleSystemSimulationSpace.Local;
            m2a.scalingMode = ParticleSystemScalingMode.Hierarchy;
            m2a.maxParticles = 14;

            var e2a = l2a.emission;
            e2a.enabled = true;
            e2a.rateOverTime = 26f;

            var sh2a = l2a.shape;
            sh2a.enabled = false;

            var col2a = l2a.colorOverLifetime;
            col2a.enabled = true;
            Gradient g2a = new Gradient();
            g2a.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1.00f, 0.99f, 0.84f), 0.00f),
                    new GradientColorKey(new Color(1.00f, 0.84f, 0.32f), 1.00f)
                },
                new[]
                {
                    new GradientAlphaKey(1.00f, 0.00f),
                    new GradientAlphaKey(0.88f, 0.55f),
                    new GradientAlphaKey(0.00f, 1.00f)
                });
            col2a.color = new ParticleSystem.MinMaxGradient(g2a);

            var r2a = l2a.GetComponent<ParticleSystemRenderer>();
            r2a.renderMode = ParticleSystemRenderMode.Billboard;
            r2a.sharedMaterial = matCore;
            r2a.shadowCastingMode = ShadowCastingMode.Off;
            r2a.receiveShadows = false;
            r2a.sortingOrder = 14;

            // Layer 2B: Swirling Plasma Flames (Billboard, Local, Rate = 45, Rotation Z = 260 deg/s)
            ParticleSystem l2b = CreateParticleLayer(root.transform, "L2B_Main_SwirlingFlames");
            var m2b = l2b.main;
            m2b.duration = 1.0f;
            m2b.loop = true;
            m2b.playOnAwake = true;
            m2b.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.30f);
            m2b.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.9f);
            m2b.startSize = new ParticleSystem.MinMaxCurve(0.58f, 0.94f);
            m2b.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            m2b.startColor = Color.white;
            m2b.simulationSpace = ParticleSystemSimulationSpace.Local;
            m2b.scalingMode = ParticleSystemScalingMode.Hierarchy;
            m2b.maxParticles = 45;

            var e2b = l2b.emission;
            e2b.enabled = true;
            e2b.rateOverTime = 45f;

            var sh2b = l2b.shape;
            sh2b.enabled = true;
            sh2b.shapeType = ParticleSystemShapeType.Sphere;
            sh2b.radius = 0.16f;

            var rol2b = l2b.rotationOverLifetime;
            rol2b.enabled = true;
            rol2b.z = new ParticleSystem.MinMaxCurve(260f * Mathf.Deg2Rad);

            var sol2b = l2b.sizeOverLifetime;
            sol2b.enabled = true;
            sol2b.size = new ParticleSystem.MinMaxCurve(1.0f, new AnimationCurve(
                new Keyframe(0.00f, 0.68f),
                new Keyframe(0.35f, 1.08f),
                new Keyframe(1.00f, 0.25f)));

            var col2b = l2b.colorOverLifetime;
            col2b.enabled = true;
            Gradient g2b = new Gradient();
            g2b.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1.00f, 0.86f, 0.34f), 0.00f),
                    new GradientColorKey(new Color(1.00f, 0.36f, 0.05f), 0.45f),
                    new GradientColorKey(new Color(0.86f, 0.06f, 0.01f), 1.00f)
                },
                new[]
                {
                    new GradientAlphaKey(0.00f, 0.00f),
                    new GradientAlphaKey(0.95f, 0.18f),
                    new GradientAlphaKey(0.70f, 0.62f),
                    new GradientAlphaKey(0.00f, 1.00f)
                });
            col2b.color = new ParticleSystem.MinMaxGradient(g2b);

            var r2b = l2b.GetComponent<ParticleSystemRenderer>();
            r2b.renderMode = ParticleSystemRenderMode.Billboard;
            r2b.sharedMaterial = matPlasma;
            r2b.shadowCastingMode = ShadowCastingMode.Off;
            r2b.receiveShadows = false;
            r2b.sortingOrder = 13;

            // Layer 3A: Fiery Ribbon Trail (TrailRenderer, Time = 0.24s, Width 0.62 -> 0.28 -> 0.0)
            GameObject trailGo = new GameObject("L3A_Secondary_FireRibbonTrail");
            trailGo.transform.SetParent(root.transform, false);
            TrailRenderer tr = trailGo.AddComponent<TrailRenderer>();
            tr.time = 0.24f;
            tr.minVertexDistance = 0.04f;
            tr.numCornerVertices = 4;
            tr.numCapVertices = 4;
            tr.widthCurve = new AnimationCurve(
                new Keyframe(0.00f, 0.62f),
                new Keyframe(0.45f, 0.28f),
                new Keyframe(1.00f, 0.00f));

            Gradient trailGrad = new Gradient();
            trailGrad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1.00f, 0.96f, 0.72f), 0.00f), // ขาวเหลือง HDR
                    new GradientColorKey(new Color(1.00f, 0.58f, 0.10f), 0.38f), // ส้มทอง HDR
                    new GradientColorKey(new Color(0.96f, 0.16f, 0.02f), 0.78f), // แดงเพลิง
                    new GradientColorKey(new Color(0.60f, 0.04f, 0.01f), 1.00f)  // จางใส
                },
                new[]
                {
                    new GradientAlphaKey(1.00f, 0.00f),
                    new GradientAlphaKey(0.88f, 0.42f),
                    new GradientAlphaKey(0.36f, 0.80f),
                    new GradientAlphaKey(0.00f, 1.00f)
                });
            tr.colorGradient = trailGrad;
            tr.sharedMaterial = matTrail;
            tr.shadowCastingMode = ShadowCastingMode.Off;
            tr.receiveShadows = false;
            tr.sortingOrder = 12;

            // Layer 3B: Trailing Embers (Billboard, World, Rate = 55, Noise Strength = 0.6)
            ParticleSystem l3b = CreateParticleLayer(root.transform, "L3B_Secondary_TrailingEmbers");
            var m3b = l3b.main;
            m3b.duration = 1.0f;
            m3b.loop = true;
            m3b.playOnAwake = true;
            m3b.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.68f);
            m3b.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.8f);
            m3b.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.14f);
            m3b.startColor = Color.white;
            m3b.simulationSpace = ParticleSystemSimulationSpace.World;
            m3b.scalingMode = ParticleSystemScalingMode.Hierarchy;
            m3b.maxParticles = 90;

            var e3b = l3b.emission;
            e3b.enabled = true;
            e3b.rateOverTime = 55f;

            var sh3b = l3b.shape;
            sh3b.enabled = true;
            sh3b.shapeType = ParticleSystemShapeType.Sphere;
            sh3b.radius = 0.24f;

            var noise3b = l3b.noise;
            noise3b.enabled = true;
            noise3b.strength = 0.6f;
            noise3b.frequency = 2.2f;
            noise3b.scrollSpeed = 1.4f;

            var col3b = l3b.colorOverLifetime;
            col3b.enabled = true;
            Gradient g3b = new Gradient();
            g3b.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1.00f, 0.92f, 0.48f), 0.00f),
                    new GradientColorKey(new Color(1.00f, 0.36f, 0.05f), 0.48f),
                    new GradientColorKey(new Color(0.80f, 0.06f, 0.01f), 1.00f)
                },
                new[]
                {
                    new GradientAlphaKey(1.00f, 0.00f),
                    new GradientAlphaKey(0.82f, 0.55f),
                    new GradientAlphaKey(0.00f, 1.00f)
                });
            col3b.color = new ParticleSystem.MinMaxGradient(g3b);

            var r3b = l3b.GetComponent<ParticleSystemRenderer>();
            r3b.renderMode = ParticleSystemRenderMode.Billboard;
            r3b.sharedMaterial = matEmbers;
            r3b.shadowCastingMode = ShadowCastingMode.Off;
            r3b.receiveShadows = false;
            r3b.sortingOrder = 15;

            return PrefabUtility.SaveAsPrefabAsset(root, ProjectilePrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    // =========================================================================
    // PREFAB 3: LAYER 4 (FIREBALL EXPLOSION & HEAT SHOCKWAVE - ON HIT)
    // =========================================================================

    private static GameObject BuildAndSaveExplosionPrefab(
        Mesh quadMesh,
        Material matCore,
        Material matPlasma,
        Material matSparks,
        Material matShockwave)
    {
        GameObject root = new GameObject("VFX_Fireball_Explosion");
        try
        {
            // L4A: Core Flash (Start Size = 3.2, HDR 4.8x)
            ParticleSystem l4a = CreateParticleLayer(root.transform, "L4A_Impact_CoreFlash");
            var m4a = l4a.main;
            m4a.duration = 0.22f;
            m4a.loop = false;
            m4a.playOnAwake = true;
            m4a.startLifetime = 0.16f;
            m4a.startSpeed = 0f;
            m4a.startSize = 3.2f;
            m4a.startColor = Color.white;
            m4a.simulationSpace = ParticleSystemSimulationSpace.Local;
            m4a.scalingMode = ParticleSystemScalingMode.Hierarchy;
            m4a.maxParticles = 4;

            var e4a = l4a.emission;
            e4a.enabled = true;
            e4a.rateOverTime = 0f;
            e4a.SetBursts(new[] { new ParticleSystem.Burst(0.00f, 1) });
            var sh4a = l4a.shape;
            sh4a.enabled = false;

            var sol4a = l4a.sizeOverLifetime;
            sol4a.enabled = true;
            sol4a.size = new ParticleSystem.MinMaxCurve(1.0f, new AnimationCurve(
                new Keyframe(0.00f, 0.20f, 7.5f, 7.5f),
                new Keyframe(0.28f, 1.05f, 0.4f, 0.4f),
                new Keyframe(1.00f, 0.00f, -2.0f, -2.0f)));

            var col4a = l4a.colorOverLifetime;
            col4a.enabled = true;
            Gradient g4a = new Gradient();
            g4a.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1.00f, 0.99f, 0.85f), 0.00f),
                    new GradientColorKey(new Color(1.00f, 0.72f, 0.20f), 0.55f),
                    new GradientColorKey(new Color(1.00f, 0.30f, 0.04f), 1.00f)
                },
                new[]
                {
                    new GradientAlphaKey(1.00f, 0.00f),
                    new GradientAlphaKey(0.95f, 0.35f),
                    new GradientAlphaKey(0.00f, 1.00f)
                });
            col4a.color = new ParticleSystem.MinMaxGradient(g4a);

            var r4a = l4a.GetComponent<ParticleSystemRenderer>();
            r4a.renderMode = ParticleSystemRenderMode.Billboard;
            r4a.sharedMaterial = matCore;
            r4a.shadowCastingMode = ShadowCastingMode.Off;
            r4a.receiveShadows = false;
            r4a.sortingOrder = 16;

            // L4B: Fire Burst (World, Burst 14 ก้อน)
            ParticleSystem l4b = CreateParticleLayer(root.transform, "L4B_Impact_FireBurst");
            var m4b = l4b.main;
            m4b.duration = 0.65f;
            m4b.loop = false;
            m4b.playOnAwake = true;
            m4b.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.58f);
            m4b.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 7.2f);
            m4b.startSize = new ParticleSystem.MinMaxCurve(1.1f, 2.2f);
            m4b.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            m4b.startColor = Color.white;
            m4b.simulationSpace = ParticleSystemSimulationSpace.World;
            m4b.scalingMode = ParticleSystemScalingMode.Hierarchy;
            m4b.maxParticles = 24;

            var e4b = l4b.emission;
            e4b.enabled = true;
            e4b.rateOverTime = 0f;
            e4b.SetBursts(new[] { new ParticleSystem.Burst(0.00f, 14) });

            var sh4b = l4b.shape;
            sh4b.enabled = true;
            sh4b.shapeType = ParticleSystemShapeType.Sphere;
            sh4b.radius = 0.35f;

            var lv4b = l4b.limitVelocityOverLifetime;
            lv4b.enabled = true;
            lv4b.limit = 1.2f;
            lv4b.dampen = 0.25f;

            var sol4b = l4b.sizeOverLifetime;
            sol4b.enabled = true;
            sol4b.size = new ParticleSystem.MinMaxCurve(1.0f, new AnimationCurve(
                new Keyframe(0.00f, 0.45f, 3.0f, 3.0f),
                new Keyframe(0.38f, 1.15f, 0.5f, 0.5f),
                new Keyframe(1.00f, 1.45f, 0.1f, 0.1f)));

            var col4b = l4b.colorOverLifetime;
            col4b.enabled = true;
            Gradient g4b = new Gradient();
            g4b.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1.00f, 0.90f, 0.42f), 0.00f),
                    new GradientColorKey(new Color(1.00f, 0.35f, 0.05f), 0.45f),
                    new GradientColorKey(new Color(0.65f, 0.05f, 0.01f), 1.00f)
                },
                new[]
                {
                    new GradientAlphaKey(0.95f, 0.00f),
                    new GradientAlphaKey(0.85f, 0.40f),
                    new GradientAlphaKey(0.00f, 1.00f)
                });
            col4b.color = new ParticleSystem.MinMaxGradient(g4b);

            var r4b = l4b.GetComponent<ParticleSystemRenderer>();
            r4b.renderMode = ParticleSystemRenderMode.Billboard;
            r4b.sharedMaterial = matPlasma;
            r4b.shadowCastingMode = ShadowCastingMode.Off;
            r4b.receiveShadows = false;
            r4b.sortingOrder = 15;

            // L4C: Explosion Sparks (Stretched Billboard, Gravity = 1.2, Burst 32 เส้น)
            ParticleSystem l4c = CreateParticleLayer(root.transform, "L4C_Impact_ExplosionSparks");
            var m4c = l4c.main;
            m4c.duration = 0.75f;
            m4c.loop = false;
            m4c.playOnAwake = true;
            m4c.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.65f);
            m4c.startSpeed = new ParticleSystem.MinMaxCurve(7.5f, 16.5f);
            m4c.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.16f);
            m4c.startColor = Color.white;
            m4c.gravityModifier = 1.2f;
            m4c.simulationSpace = ParticleSystemSimulationSpace.World;
            m4c.scalingMode = ParticleSystemScalingMode.Hierarchy;
            m4c.maxParticles = 48;

            var e4c = l4c.emission;
            e4c.enabled = true;
            e4c.rateOverTime = 0f;
            e4c.SetBursts(new[] { new ParticleSystem.Burst(0.00f, 32) });

            var sh4c = l4c.shape;
            sh4c.enabled = true;
            sh4c.shapeType = ParticleSystemShapeType.Sphere;
            sh4c.radius = 0.25f;

            var col4c = l4c.colorOverLifetime;
            col4c.enabled = true;
            Gradient g4c = new Gradient();
            g4c.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1.00f, 0.96f, 0.65f), 0.00f),
                    new GradientColorKey(new Color(1.00f, 0.46f, 0.06f), 0.45f),
                    new GradientColorKey(new Color(0.90f, 0.12f, 0.01f), 1.00f)
                },
                new[]
                {
                    new GradientAlphaKey(1.00f, 0.00f),
                    new GradientAlphaKey(0.88f, 0.50f),
                    new GradientAlphaKey(0.00f, 1.00f)
                });
            col4c.color = new ParticleSystem.MinMaxGradient(g4c);

            var sol4c = l4c.sizeOverLifetime;
            sol4c.enabled = true;
            sol4c.size = new ParticleSystem.MinMaxCurve(1.0f, new AnimationCurve(
                new Keyframe(0.00f, 1.00f),
                new Keyframe(1.00f, 0.18f)));

            var r4c = l4c.GetComponent<ParticleSystemRenderer>();
            r4c.renderMode = ParticleSystemRenderMode.Stretch;
            r4c.velocityScale = 0.055f;
            r4c.lengthScale = 3.8f;
            r4c.sharedMaterial = matSparks;
            r4c.shadowCastingMode = ShadowCastingMode.Off;
            r4c.receiveShadows = false;
            r4c.sortingOrder = 17;

            // L4D: Residual Heat Shockwave (Mesh Quad, Alignment = Local, Start Size = 3.8)
            ParticleSystem l4d = CreateParticleLayer(root.transform, "L4D_Residual_HeatShockwave");
            var m4d = l4d.main;
            m4d.duration = 0.42f;
            m4d.loop = false;
            m4d.playOnAwake = true;
            m4d.startDelay = 0.02f;
            m4d.startLifetime = 0.34f;
            m4d.startSpeed = 0f;
            m4d.startSize = 3.8f;
            m4d.startColor = Color.white;
            m4d.simulationSpace = ParticleSystemSimulationSpace.Local;
            m4d.scalingMode = ParticleSystemScalingMode.Hierarchy;
            m4d.maxParticles = 4;

            var e4d = l4d.emission;
            e4d.enabled = true;
            e4d.rateOverTime = 0f;
            e4d.SetBursts(new[] { new ParticleSystem.Burst(0.00f, 1) });

            var sh4d = l4d.shape;
            sh4d.enabled = false;

            var sol4d = l4d.sizeOverLifetime;
            sol4d.enabled = true;
            sol4d.size = new ParticleSystem.MinMaxCurve(1.0f, new AnimationCurve(
                new Keyframe(0.00f, 0.14f, 4.2f, 4.2f),
                new Keyframe(0.38f, 0.90f, 0.9f, 0.9f),
                new Keyframe(1.00f, 1.24f, 0.1f, 0.1f)));

            var col4d = l4d.colorOverLifetime;
            col4d.enabled = true;
            Gradient g4d = new Gradient();
            g4d.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1.00f, 0.72f, 0.28f), 0.00f),
                    new GradientColorKey(new Color(1.00f, 0.22f, 0.04f), 0.45f),
                    new GradientColorKey(new Color(0.75f, 0.04f, 0.01f), 1.00f)
                },
                new[]
                {
                    new GradientAlphaKey(0.95f, 0.00f),
                    new GradientAlphaKey(0.78f, 0.35f),
                    new GradientAlphaKey(0.00f, 1.00f)
                });
            col4d.color = new ParticleSystem.MinMaxGradient(g4d);

            var r4d = l4d.GetComponent<ParticleSystemRenderer>();
            r4d.renderMode = ParticleSystemRenderMode.Mesh;
            r4d.mesh = quadMesh;
            r4d.alignment = ParticleSystemRenderSpace.Local;
            r4d.sharedMaterial = matShockwave;
            r4d.shadowCastingMode = ShadowCastingMode.Off;
            r4d.receiveShadows = false;
            r4d.sortingOrder = 14;

            return PrefabUtility.SaveAsPrefabAsset(root, ExplosionPrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static ParticleSystem CreateParticleLayer(Transform parent, string layerName)
    {
        GameObject go = new GameObject(layerName);
        go.transform.SetParent(parent, false);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        return ps;
    }

    // =========================================================================
    // PROCEDURAL TEXTURES (4 ใบ: ArcaneCircle 512, Plasma 256, CoreGlow 128, Shockwave 256)
    // =========================================================================

    /// <summary>
    /// T_ArcaneFireCircle.png (512x512 px): วงเวทย์อัคคี (วงแหวนคู่ + แถบอักขระรอบวง + ดาว 6 แฉก Hexagram + แกนแสงตรงกลาง)
    /// </summary>
    private static Texture2D GenerateArcaneFireCircleTexture(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[size * size];
        float inv = 1f / (size - 1);

        for (int y = 0; y < size; y++)
        {
            float ny = y * inv * 2f - 1f;
            for (int x = 0; x < size; x++)
            {
                float nx = x * inv * 2f - 1f;
                float r = Mathf.Sqrt(nx * nx + ny * ny);
                if (r >= 0.99f)
                {
                    pixels[y * size + x] = Color.clear;
                    continue;
                }

                float angle = Mathf.Atan2(ny, nx);
                if (angle < 0f) angle += Mathf.PI * 2f;

                float outerCut = 1f - SmoothStep(0.94f, 0.99f, r);

                // วงแหวนคู่ด้านนอก + วงแหวนด้านใน
                float outerRing1 = Mathf.Exp(-Mathf.Pow((r - 0.91f) / 0.017f, 2f)) * 1.10f;
                float outerRing2 = Mathf.Exp(-Mathf.Pow((r - 0.72f) / 0.015f, 2f)) * 0.95f;
                float innerRing = Mathf.Exp(-Mathf.Pow((r - 0.36f) / 0.013f, 2f)) * 0.75f;

                // แถบอักขระเวทย์รอบวงระหว่าง r = 0.75 ถึง 0.87 (18 ช่องอักขระพร้อมเส้นขีดเรขาคณิต)
                float bandMask = Mathf.Exp(-Mathf.Pow((r - 0.815f) / 0.048f, 2f));
                float glyphSector = Mathf.Repeat(angle / (Mathf.PI * 2f) * 18f, 1f);
                float glyphBar = Mathf.Exp(-Mathf.Pow((glyphSector - 0.50f) / 0.14f, 2f));
                float glyphTick = Mathf.Exp(-Mathf.Pow((glyphSector - 0.22f) / 0.07f, 2f)) * (r > 0.815f ? 0.85f : 0.35f);
                float glyphCross = Mathf.Exp(-Mathf.Pow((r - 0.815f) / 0.011f, 2f)) * (glyphSector > 0.20f && glyphSector < 0.80f ? 0.90f : 0.0f);
                float runeBand = bandMask * Mathf.Clamp01(glyphBar * 0.85f + glyphTick + glyphCross) * 0.92f;

                // ดาว 6 แฉก (Hexagram: สามเหลี่ยมด้านเท่า 2 รูปซ้อนกัน)
                float triA = EvaluateEquilateralTriangleEdge(nx, ny, 0.72f, 0f, 0.016f);
                float triB = EvaluateEquilateralTriangleEdge(nx, ny, 0.72f, Mathf.PI, 0.016f);
                float hexagram = Mathf.Max(triA, triB) * 1.05f;

                // จุดประดับตามยอดมุมทั้ง 6 ของดาว 6 แฉก
                float vertexOrbs = 0f;
                for (int k = 0; k < 6; k++)
                {
                    float va = k * (Mathf.PI / 3f);
                    float dx = nx - Mathf.Cos(va) * 0.72f;
                    float dy = ny - Mathf.Sin(va) * 0.72f;
                    vertexOrbs = Mathf.Max(vertexOrbs, Mathf.Exp(-(dx * dx + dy * dy) / (0.042f * 0.042f)) * 0.95f);
                }

                // แกนแสงตรงกลาง
                float centerCore = Mathf.Exp(-r * r * 14.0f) * 0.95f + Mathf.Exp(-r * r * 4.5f) * 0.25f;

                float val = Mathf.Clamp01((outerRing1 + outerRing2 + innerRing + runeBand + hexagram + vertexOrbs + centerCore) * outerCut);
                pixels[y * size + x] = new Color(val, val, val, val);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    private static float EvaluateEquilateralTriangleEdge(float x, float y, float radius, float rotOffset, float lineWidth)
    {
        float best = 0f;
        Vector2 p = new Vector2(x, y);
        for (int i = 0; i < 3; i++)
        {
            float a0 = rotOffset + i * (Mathf.PI * 2f / 3f);
            float a1 = rotOffset + ((i + 1) % 3) * (Mathf.PI * 2f / 3f);
            Vector2 p0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * radius;
            Vector2 p1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * radius;
            float dist = DistancePointToSegment(p, p0, p1);
            float core = Mathf.Exp(-(dist * dist) / (lineWidth * lineWidth));
            float halo = Mathf.Exp(-(dist * dist) / ((lineWidth * 2.6f) * (lineWidth * 2.6f))) * 0.30f;
            best = Mathf.Max(best, core + halo);
        }
        return best;
    }

    private static float DistancePointToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
        return Vector2.Distance(p, a + ab * t);
    }

    /// <summary>
    /// T_FireballPlasma.png (256x256 px): เปลวไฟพลาสมาขอบหยักธรรมชาติด้วย Multi-Octave Perlin Noise
    /// </summary>
    private static Texture2D GenerateFireballPlasmaTexture(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[size * size];
        float inv = 1f / (size - 1);

        for (int y = 0; y < size; y++)
        {
            float ny = y * inv * 2f - 1f;
            for (int x = 0; x < size; x++)
            {
                float nx = x * inv * 2f - 1f;
                float r = Mathf.Sqrt(nx * nx + ny * ny);
                if (r >= 0.99f)
                {
                    pixels[y * size + x] = Color.clear;
                    continue;
                }

                float n1 = Mathf.PerlinNoise(nx * 2.6f + 4.3f, ny * 2.6f + 7.1f);
                float n2 = Mathf.PerlinNoise(nx * 5.8f + 13.7f, ny * 5.8f + 2.9f) * 0.50f;
                float n3 = Mathf.PerlinNoise(nx * 11.4f + 8.2f, ny * 11.4f + 19.4f) * 0.25f;
                float fbm = (n1 + n2 + n3) / 1.75f;

                float warpedR = r - (fbm - 0.5f) * 0.38f;
                float radialMask = 1f - SmoothStep(0.14f, 0.88f, warpedR);
                float borderGuard = 1f - SmoothStep(0.78f, 0.97f, r);
                float hotCore = Mathf.Exp(-r * r * 6.5f) * 0.55f;

                float val = Mathf.Clamp01((radialMask * (0.42f + fbm * 0.82f) + hotCore) * borderGuard);
                pixels[y * size + x] = new Color(val, val, val, val);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    /// <summary>
    /// T_FireCoreGlow.png (128x128 px): แกนแสงทรงกลมฟุ้งนุ่มนวล
    /// </summary>
    private static Texture2D GenerateFireCoreGlowTexture(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[size * size];
        float inv = 1f / (size - 1);

        for (int y = 0; y < size; y++)
        {
            float ny = y * inv * 2f - 1f;
            for (int x = 0; x < size; x++)
            {
                float nx = x * inv * 2f - 1f;
                float invR = Mathf.Clamp01(1f - Mathf.Sqrt(nx * nx + ny * ny));
                float val = Mathf.Clamp01(Mathf.Pow(invR, 1.85f) * 0.72f + Mathf.Pow(invR, 4.8f) * 0.52f);
                pixels[y * size + x] = new Color(val, val, val, val);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    /// <summary>
    /// T_FireShockwave.png (256x256 px): วงแหวนคลื่นความร้อนขอบคม
    /// </summary>
    private static Texture2D GenerateFireShockwaveTexture(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[size * size];
        float inv = 1f / (size - 1);

        for (int y = 0; y < size; y++)
        {
            float ny = y * inv * 2f - 1f;
            for (int x = 0; x < size; x++)
            {
                float nx = x * inv * 2f - 1f;
                float r = Mathf.Sqrt(nx * nx + ny * ny);
                if (r >= 0.98f)
                {
                    pixels[y * size + x] = Color.clear;
                    continue;
                }

                float angle = Mathf.Atan2(ny, nx);
                float outerCut = 1f - SmoothStep(0.84f, 0.95f, r);
                float innerTrail = SmoothStep(0.54f, 0.81f, r);
                float crispRim = Mathf.Exp(-Mathf.Pow((r - 0.83f) / 0.040f, 2f));
                float heatRipple = 0.84f + 0.16f * Mathf.PerlinNoise(Mathf.Cos(angle) * 6.5f + 3.0f, Mathf.Sin(angle) * 6.5f + 3.0f);

                float val = Mathf.Clamp01((innerTrail * outerCut * 0.65f + crispRim * 0.98f) * heatRipple * outerCut);
                pixels[y * size + x] = new Color(val, val, val, val);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    // =========================================================================
    // AUTO-INSTALLER ON SELECTED CHARACTER (OR CREATE MAGE TESTER)
    // =========================================================================

    private static void InstallOnSelectedCharacterOrCreateTester(
        GameObject castCirclePrefab,
        GameObject projectilePrefab,
        GameObject explosionPrefab)
    {
        GameObject target = Selection.activeGameObject;

        if (target == null || EditorUtility.IsPersistent(target))
        {
            target = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            target.name = "Mage_FireballVFX_Tester";
            target.transform.position = new Vector3(0f, 1.0f, 0f);
            Undo.RegisterCreatedObjectUndo(target, "Create Mage Fireball VFX Tester");

            // สร้างเป้าทดสอบด้านหน้า 12 เมตรเพื่อให้เห็นแรงระเบิดและคลื่นความร้อนทันทีที่กด R
            GameObject targetDummy = GameObject.CreatePrimitive(PrimitiveType.Cube);
            targetDummy.name = "Fireball_TargetDummy";
            targetDummy.transform.position = new Vector3(0f, 1.2f, 12.0f);
            targetDummy.transform.localScale = new Vector3(2.2f, 2.4f, 1.2f);
            Undo.RegisterCreatedObjectUndo(targetDummy, "Create Fireball Target Dummy");

            Debug.Log("[VFXMageFireballGenerator] ไม่ได้เลือกตัวละครใน Hierarchy จึงสร้าง 'Mage_FireballVFX_Tester' พร้อมเป้า 'Fireball_TargetDummy' ด้านหน้าให้ทดสอบกด [R] ทันที");
        }

        // สร้างหรืออัปเดตจุดปล่อยพลัง Pivot_FireballCastOrigin
        Transform pivot = target.transform.Find("Pivot_FireballCastOrigin");
        if (pivot == null)
        {
            GameObject pivotGo = new GameObject("Pivot_FireballCastOrigin");
            Undo.RegisterCreatedObjectUndo(pivotGo, "Create Pivot_FireballCastOrigin");
            pivotGo.transform.SetParent(target.transform, false);
            pivot = pivotGo.transform;
        }

        Transform visualChild = target.transform.Find("CharacterVisual");
        if (visualChild != null)
        {
            pivot.localPosition = new Vector3(0.32f, visualChild.localPosition.y + 1.32f, 0.95f);
        }
        else
        {
            CapsuleCollider rootCap = target.GetComponent<CapsuleCollider>();
            bool pivotAtBodyCenter = rootCap != null && Mathf.Abs(rootCap.center.y) < 0.25f;
            pivot.localPosition = pivotAtBodyCenter
                ? new Vector3(0.32f, 0.28f, 0.95f)
                : new Vector3(0.32f, 1.32f, 0.95f);
        }
        pivot.localRotation = Quaternion.identity;

        MMOMageFireballVFX comp = target.GetComponent<MMOMageFireballVFX>();
        if (comp == null)
        {
            comp = Undo.AddComponent<MMOMageFireballVFX>(target);
        }

        Undo.RecordObject(comp, "Assign Mage Fireball VFX Prefabs");
        comp.castCirclePrefab = castCirclePrefab;
        comp.projectilePrefab = projectilePrefab;
        comp.explosionPrefab = explosionPrefab;
        comp.castOriginPivot = pivot;
        comp.projectileSpeed = 22f;
        comp.maxFlightDistance = 35f;
        comp.enableTestHotkey = true;
        comp.showDebugHUD = true;

        EditorUtility.SetDirty(comp);
        Selection.activeGameObject = target;
        if (SceneView.lastActiveSceneView != null)
        {
            SceneView.lastActiveSceneView.FrameSelected();
        }
    }

    // =========================================================================
    // ASSET SAVING & URP ADDITIVE HDR MATERIAL HELPERS
    // =========================================================================

    private static Texture2D SaveTexturePng(Texture2D sourceTex, string assetPath)
    {
        byte[] pngBytes = sourceTex.EncodeToPNG();
        Object.DestroyImmediate(sourceTex);

        File.WriteAllBytes(assetPath, pngBytes);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer != null)
        {
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }

        return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
    }

    private static Material CreateOrUpdateAdditiveMaterial(string assetPath, Texture2D mainTex, float hdrIntensity)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Particles/Standard Unlit");

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
        bool isNew = mat == null;
        if (isNew) mat = new Material(shader);
        else mat.shader = shader;

        Color hdrCol = new Color(hdrIntensity, hdrIntensity, hdrIntensity, 1f);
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
        mat.EnableKeyword("_BLENDMODE_ADD");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.DisableKeyword("_ALPHATEST_ON");
        mat.renderQueue = (int)RenderQueue.Transparent;

        if (isNew) AssetDatabase.CreateAsset(mat, assetPath);
        else EditorUtility.SetDirty(mat);

        return AssetDatabase.LoadAssetAtPath<Material>(assetPath);
    }

    private static void EnsureFolderHierarchy(string folderPath)
    {
        string[] parts = folderPath.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
            {
                AssetDatabase.CreateFolder(current, parts[i]);
            }
            current = next;
        }
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Mathf.Clamp01((x - edge0) / Mathf.Max(0.0001f, edge1 - edge0));
        return t * t * (3f - 2f * t);
    }
}
