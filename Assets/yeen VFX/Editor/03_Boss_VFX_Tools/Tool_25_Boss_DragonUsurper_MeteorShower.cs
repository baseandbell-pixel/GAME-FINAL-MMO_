#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// One-Click AAA VFX Generator for Dragon Usurper Red:
/// 4-Meteor Shower &amp; Crater Impact VFX (4 Layers / 3 Prefabs)
/// Menu: VFX Mentor/25. สร้างเอฟเฟกต์ฝนอุกกาบาต 4 ลูกตกจากฟ้า 4 เลเยอร์ (Meteor Shower VFX)
/// </summary>
public static class VFXMeteorShowerGenerator
{
    private const string RootDir = "Assets/yeen VFX/03_VFX_Prefabs_And_Assets/Generated_VFX/VFX_MeteorShower";
    private const string TexDir = RootDir + "/Textures";
    private const string MatDir = RootDir + "/Materials";
    private const string MeshDir = RootDir + "/Meshes";
    private const string PrefabDir = RootDir + "/Prefabs";

    [MenuItem("VFX Mentor/25. สร้างเอฟเฟกต์ฝนอุกกาบาต 4 ลูกตกจากฟ้า 4 เลเยอร์ (Meteor Shower VFX)")]
    public static void GenerateMeteorShowerVFX()
    {
        EnsureDirectories();

        // 1. Procedural Textures (including Dark Volcanic Rock Albedo + Sharp Voronoi Red-Orange Lava Cracks)
        Texture2D texWarningCircle = CreateAndSaveWarningCircleTexture(TexDir + "/T_MeteorWarningCircle.png");
        Texture2D texFlameCloud = CreateAndSaveFlameCloudTexture(TexDir + "/T_MeteorFlameCloud.png");
        Texture2D texCoreGlow = CreateAndSaveCoreGlowTexture(TexDir + "/T_MeteorCoreGlow.png");
        Texture2D texCraterRing = CreateAndSaveCraterRingTexture(TexDir + "/T_MeteorCraterRing.png");
        MMOMeteorShowerVFX.GenerateLavaCrackRockTextures(512, out Texture2D tmpRockAlb, out Texture2D tmpRockCrackEm);
        Texture2D texRockAlbedo = SavePngAndImport(tmpRockAlb, TexDir + "/T_MeteorRockBasalt_Albedo.png");
        Texture2D texRockLavaCracks = SavePngAndImport(tmpRockCrackEm, TexDir + "/T_MeteorRockLavaCracks_Emission.png");

        // 2. Procedural 3D Meteor Mesh (10 vertices, 16 triangles)
        Mesh meteorMesh = CreateAndSaveJaggedMeteorMesh(MeshDir + "/Mesh_JaggedMeteor3D.asset");

        // 3. Unity 6 URP Materials (Additive HDR, Alpha Blend, URP Lit + Sharp Red-Orange Lava Crack Emission)
        Material matWarning = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Meteor_WarningTelegraph.mat", texWarningCircle, true, Color.white);
        Material matFlameAdditive = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Meteor_FlameAdditiveHDR.mat", texFlameCloud, true, Color.white);
        Material matCoreGlow = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Meteor_CoreGlowHDR.mat", texCoreGlow, true, Color.white);
        Material matCraterRing = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Meteor_CraterShockwaveHDR.mat", texCraterRing, true, Color.white);
        Material matVolcanicSmoke = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Meteor_VolcanicSmokeAlpha.mat", texFlameCloud, false, new Color(0.07f, 0.06f, 0.07f, 0.92f));
        Material matMagmaMeteor3D = CreateOrUpdateMagmaMeteorLitMaterial(
            MatDir + "/MAT_Meteor_MagmaRock3D.mat", texRockAlbedo, texRockLavaCracks);

        // 4. Build Prefabs (Sky Dark Clouds + Warning + Falling Cracked Meteor + Crater Explosion)
        GameObject skyCloudPrefab = BuildSkyDarkCloudPrefab(
            PrefabDir + "/VFX_Meteor_SkyStormClouds.prefab", matVolcanicSmoke, matFlameAdditive);

        GameObject warningPrefab = BuildWarningTelegraphPrefab(
            PrefabDir + "/VFX_Meteor_WarningTelegraph.prefab", matWarning);

        GameObject fallingPrefab = BuildFallingProjectilePrefab(
            PrefabDir + "/VFX_Meteor_FallingProjectile.prefab",
            meteorMesh, matMagmaMeteor3D, matFlameAdditive, matCoreGlow);

        GameObject craterPrefab = BuildCraterExplosionPrefab(
            PrefabDir + "/VFX_Meteor_CraterExplosion.prefab",
            meteorMesh, matCoreGlow, matFlameAdditive, matMagmaMeteor3D, matCraterRing, matVolcanicSmoke);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 5. Auto-find Dragon Usurper Red (or selected GameObject) and wire MMOMeteorShowerVFX
        GameObject targetDragon = FindDragonUsurperInScene(Selection.activeGameObject);
        string summary;
        if (targetDragon != null && targetDragon.scene.IsValid())
        {
            MMOMeteorShowerVFX controller = targetDragon.GetComponent<MMOMeteorShowerVFX>();
            if (controller == null)
                controller = Undo.AddComponent<MMOMeteorShowerVFX>(targetDragon);

            Undo.RecordObject(controller, "Wire 4-Meteor Shower VFX on Dragon Usurper Red");
            controller.skyDarkCloudPrefab = skyCloudPrefab;
            controller.warningTelegraphPrefab = warningPrefab;
            controller.fallingMeteorPrefab = fallingPrefab;
            controller.craterExplosionPrefab = craterPrefab;
            controller.targetAnimator = targetDragon.GetComponent<Animator>() ?? targetDragon.GetComponentInChildren<Animator>();
            controller.enableAutoAnimatorSync = true;
            controller.forwardCastDistance = 10.5f;
            controller.impactSpreadRadius = 4.2f;
            controller.skySpawnHeight = 18.0f;
            controller.meteorScale = 1.35f;
            controller.meteorSyncRules = new List<MMOMeteorShowerVFX.MeteorAnimSyncRule>
            {
                new MMOMeteorShowerVFX.MeteorAnimSyncRule
                {
                    animatorStateName = "Fly Flame Attack",
                    layerIndex = 0,
                    triggerNormalizedTime = 0.35f
                }
            };

            EditorUtility.SetDirty(controller);
            summary = $"ติดตั้งและเชื่อม Prefabs ทั้ง 3 ชิ้นลงบน '{targetDragon.name}' สำเร็จ 100%!\nซิงก์ท่า: 'Fly Flame Attack' @ 0.35\n\nกด Play แล้วกดปุ่ม U เพื่อทดสอบฝนอุกกาบาต 4 ลูกทันที!";
        }
        else
        {
            summary = "สร้าง 3D Meteor Mesh, Textures 4 ใบ และ Prefabs ทั้ง 3 ชิ้นครบแล้ว!\n(คลิกเลือก Dragon Usurper Red ใน Hierarchy แล้วกดเมนูนี้อีกครั้งเพื่อติดตั้งอัตโนมัติ)";
        }

        Debug.Log($"[VFXMeteorShowerGenerator] Generated all assets at '{RootDir}'. {summary}");
        EditorUtility.DisplayDialog(
            "4-Meteor Shower & Crater Impact VFX (Dragon Usurper Red)",
            $"สร้างระบบฝนอุกกาบาต 4 ลูกตกจากฟ้าสำเร็จ 100%!\n\nโฟลเดอร์ไฟล์:\n{RootDir}\n\n{summary}",
            "ตกลง");
    }

    // =========================================================================
    // PREFAB 1: LAYER 1 — GROUND TARGET WARNING RING
    // =========================================================================

    private static GameObject BuildWarningTelegraphPrefab(string prefabPath, Material matWarning)
    {
        GameObject root = new GameObject("VFX_Meteor_WarningTelegraph");

        GameObject l1Obj = new GameObject("L1_Anticipation_WarningRing");
        l1Obj.transform.SetParent(root.transform, false);

        ParticleSystem ps = l1Obj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.duration = 1.2f;
        main.loop = true;
        main.startLifetime = 0.90f;
        main.startSpeed = 0f;
        main.startSize = 3.2f;
        main.startColor = new Color(1f * 3.8f, 0.24f * 3.8f, 0.03f * 3.8f, 1f);
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.playOnAwake = true;

        var em = ps.emission;
        em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });

        var sh = ps.shape;
        sh.enabled = false;

        var rot = ps.rotationOverLifetime;
        rot.enabled = true;
        rot.separateAxes = true;
        float rad140 = 140f * Mathf.Deg2Rad;
        rot.y = rad140;
        rot.z = rad140;

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.45f),
            new Keyframe(0.25f, 1.0f),
            new Keyframe(0.85f, 1.08f),
            new Keyframe(1f, 1.15f)));

        var col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.42f, 0.08f), 0f), new GradientColorKey(new Color(1f, 0.12f, 0.02f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.95f, 0.15f), new GradientAlphaKey(0.95f, 0.85f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(g);

        var ren = ps.GetComponent<ParticleSystemRenderer>();
        ren.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        ren.sharedMaterial = matWarning;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    // =========================================================================
    // PREFAB 2: LAYERS 2 & 3 — SPINNING 3D MAGMA METEOR + AURA + TRAIL + EMBERS
    // =========================================================================

    private static GameObject BuildFallingProjectilePrefab(
        string prefabPath,
        Mesh meteorMesh,
        Material matMagmaMeteor3D,
        Material matFlameAdditive,
        Material matCoreGlow)
    {
        GameObject root = new GameObject("VFX_Meteor_FallingProjectile");

        // Layer 2A: Spinning 3D Jagged Magma Meteor
        GameObject l2aObj = new GameObject("L2A_Main_3DMagmaMeteor");
        l2aObj.transform.SetParent(root.transform, false);
        l2aObj.AddComponent<MeshFilter>().sharedMesh = meteorMesh;
        MeshRenderer mr = l2aObj.AddComponent<MeshRenderer>();
        mr.sharedMaterial = matMagmaMeteor3D;
        mr.shadowCastingMode = ShadowCastingMode.On;

        // Layer 2B: Meteor Head Aura (Billboard, Local, Rate 45)
        GameObject l2bObj = new GameObject("L2B_Main_MeteorHeadAura");
        l2bObj.transform.SetParent(root.transform, false);
        ParticleSystem ps2b = l2bObj.AddComponent<ParticleSystem>();
        var main2b = ps2b.main;
        main2b.duration = 1f;
        main2b.loop = true;
        main2b.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.30f);
        main2b.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.8f);
        main2b.startSize = new ParticleSystem.MinMaxCurve(1.1f, 1.9f);
        main2b.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main2b.startColor = new Color(1f * 3.8f, 0.28f * 3.8f, 0.04f * 3.8f, 1f);
        main2b.simulationSpace = ParticleSystemSimulationSpace.Local;
        main2b.playOnAwake = true;

        var em2b = ps2b.emission;
        em2b.rateOverTime = 45f;

        var sh2b = ps2b.shape;
        sh2b.shapeType = ParticleSystemShapeType.Sphere;
        sh2b.radius = 0.45f;

        var col2b = ps2b.colorOverLifetime;
        col2b.enabled = true;
        Gradient g2b = new Gradient();
        g2b.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.80f, 0.25f), 0f), new GradientColorKey(new Color(0.95f, 0.14f, 0.02f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.92f, 0.22f), new GradientAlphaKey(0f, 1f) });
        col2b.color = new ParticleSystem.MinMaxGradient(g2b);

        var ren2b = ps2b.GetComponent<ParticleSystemRenderer>();
        ren2b.renderMode = ParticleSystemRenderMode.Billboard;
        ren2b.sharedMaterial = matFlameAdditive;

        // Layer 3A: Blazing Meteor Ribbon Trail (Time 0.38s, Width 1.35 -> 0.55 -> 0.0)
        GameObject l3aObj = new GameObject("L3A_Secondary_MeteorFireTrail");
        l3aObj.transform.SetParent(root.transform, false);
        TrailRenderer tr = l3aObj.AddComponent<TrailRenderer>();
        tr.time = 0.38f;
        tr.minVertexDistance = 0.15f;
        tr.widthCurve = new AnimationCurve(
            new Keyframe(0f, 1.35f),
            new Keyframe(0.45f, 0.55f),
            new Keyframe(1f, 0f));
        Gradient trailGrad = new Gradient();
        trailGrad.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1f, 0.96f, 0.65f), 0f),
                new GradientColorKey(new Color(1f, 0.42f, 0.06f), 0.35f),
                new GradientColorKey(new Color(0.65f, 0.04f, 0.01f), 0.78f),
                new GradientColorKey(new Color(0.25f, 0.02f, 0.01f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(1f, 0f),
                new GradientAlphaKey(0.85f, 0.45f),
                new GradientAlphaKey(0f, 1f)
            });
        tr.colorGradient = trailGrad;
        tr.sharedMaterial = matFlameAdditive;

        // Layer 3B: Sky Embers (Billboard, World, Rate 60, Noise Strength 0.85)
        GameObject l3bObj = new GameObject("L3B_Secondary_SkyEmbers");
        l3bObj.transform.SetParent(root.transform, false);
        ParticleSystem ps3b = l3bObj.AddComponent<ParticleSystem>();
        var main3b = ps3b.main;
        main3b.duration = 1f;
        main3b.loop = true;
        main3b.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
        main3b.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 3.8f);
        main3b.startSize = new ParticleSystem.MinMaxCurve(0.10f, 0.24f);
        main3b.startColor = new Color(1f * 4.2f, 0.48f * 4.2f, 0.08f * 4.2f, 1f);
        main3b.simulationSpace = ParticleSystemSimulationSpace.World;
        main3b.maxParticles = 180;
        main3b.playOnAwake = true;

        var em3b = ps3b.emission;
        em3b.rateOverTime = 60f;

        var sh3b = ps3b.shape;
        sh3b.shapeType = ParticleSystemShapeType.Sphere;
        sh3b.radius = 0.65f;

        var noise3b = ps3b.noise;
        noise3b.enabled = true;
        noise3b.strength = 0.85f;
        noise3b.frequency = 1.4f;
        noise3b.scrollSpeed = 1.8f;

        var ren3b = ps3b.GetComponent<ParticleSystemRenderer>();
        ren3b.renderMode = ParticleSystemRenderMode.Billboard;
        ren3b.sharedMaterial = matCoreGlow;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    // =========================================================================
    // PREFAB 3: LAYER 4 — CRATER EXPLOSION, BOUNCING LAVA ROCKS, SHOCKWAVE, SMOKE
    // =========================================================================

    private static GameObject BuildCraterExplosionPrefab(
        string prefabPath,
        Mesh meteorMesh,
        Material matCoreGlow,
        Material matFlameAdditive,
        Material matMagmaMeteor3D,
        Material matCraterRing,
        Material matVolcanicSmoke)
    {
        GameObject root = new GameObject("VFX_Meteor_CraterExplosion");

        // Layer 4A: Crater Flash (Size 4.5, HDR 4.8x)
        GameObject l4aObj = new GameObject("L4A_Impact_CraterFlash");
        l4aObj.transform.SetParent(root.transform, false);
        l4aObj.transform.localPosition = new Vector3(0f, 0.55f, 0f);
        ParticleSystem ps4a = l4aObj.AddComponent<ParticleSystem>();
        var main4a = ps4a.main;
        main4a.duration = 0.4f;
        main4a.loop = false;
        main4a.startLifetime = 0.24f;
        main4a.startSpeed = 0f;
        main4a.startSize = 4.5f;
        main4a.startColor = new Color(1f * 4.8f, 0.62f * 4.8f, 0.18f * 4.8f, 1f);
        main4a.playOnAwake = true;
        var em4a = ps4a.emission; em4a.rateOverTime = 0f; em4a.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
        var sh4a = ps4a.shape; sh4a.enabled = false;
        var col4a = ps4a.colorOverLifetime; col4a.enabled = true;
        Gradient g4a = new Gradient();
        g4a.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.92f, 0.65f), 0f), new GradientColorKey(new Color(1f, 0.20f, 0.03f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        col4a.color = new ParticleSystem.MinMaxGradient(g4a);
        ps4a.GetComponent<ParticleSystemRenderer>().sharedMaterial = matCoreGlow;

        // Layer 4B: Magma Fire Burst (Hemisphere Shape, Burst 16)
        GameObject l4bObj = new GameObject("L4B_Impact_MagmaFireBurst");
        l4bObj.transform.SetParent(root.transform, false);
        l4bObj.transform.localPosition = new Vector3(0f, 0.25f, 0f);
        ParticleSystem ps4b = l4bObj.AddComponent<ParticleSystem>();
        var main4b = ps4b.main;
        main4b.duration = 1.2f;
        main4b.loop = false;
        main4b.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 0.95f);
        main4b.startSpeed = new ParticleSystem.MinMaxCurve(4.5f, 9.5f);
        main4b.startSize = new ParticleSystem.MinMaxCurve(1.4f, 2.8f);
        main4b.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main4b.startColor = new Color(1f * 3.8f, 0.30f * 3.8f, 0.04f * 3.8f, 1f);
        main4b.simulationSpace = ParticleSystemSimulationSpace.World;
        main4b.playOnAwake = true;
        var em4b = ps4b.emission; em4b.rateOverTime = 0f; em4b.SetBursts(new[] { new ParticleSystem.Burst(0f, 16) });
        var sh4b = ps4b.shape; sh4b.shapeType = ParticleSystemShapeType.Hemisphere; sh4b.radius = 0.85f; sh4b.rotation = new Vector3(-90f, 0f, 0f);
        var lim4b = ps4b.limitVelocityOverLifetime; lim4b.enabled = true; lim4b.dampen = 0.28f; lim4b.limit = 1.8f;
        var col4b = ps4b.colorOverLifetime; col4b.enabled = true;
        Gradient g4b = new Gradient();
        g4b.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.72f, 0.20f), 0f), new GradientColorKey(new Color(0.85f, 0.10f, 0.02f), 1f) },
            new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.75f, 0.45f), new GradientAlphaKey(0f, 1f) });
        col4b.color = new ParticleSystem.MinMaxGradient(g4b);
        ps4b.GetComponent<ParticleSystemRenderer>().sharedMaterial = matFlameAdditive;

        // Layer 4C: Bouncing 3D Lava Rocks (Mesh, Burst 18, Gravity 2.2, Collision3D Bounce 0.55, Dampen 0.22)
        GameObject l4cObj = new GameObject("L4C_Impact_BouncingLavaRocks");
        l4cObj.transform.SetParent(root.transform, false);
        l4cObj.transform.localPosition = new Vector3(0f, 0.20f, 0f);
        ParticleSystem ps4c = l4cObj.AddComponent<ParticleSystem>();
        var main4c = ps4c.main;
        main4c.duration = 2.8f;
        main4c.loop = false;
        main4c.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 2.8f);
        main4c.startSpeed = new ParticleSystem.MinMaxCurve(6.8f, 13.5f);
        main4c.startSize = new ParticleSystem.MinMaxCurve(0.26f, 0.65f);
        main4c.startRotation3D = true;
        main4c.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main4c.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main4c.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main4c.gravityModifier = 2.2f;
        main4c.simulationSpace = ParticleSystemSimulationSpace.World;
        main4c.playOnAwake = true;
        var em4c = ps4c.emission; em4c.rateOverTime = 0f; em4c.SetBursts(new[] { new ParticleSystem.Burst(0.02f, 18) });
        var sh4c = ps4c.shape; sh4c.shapeType = ParticleSystemShapeType.Cone; sh4c.angle = 48f; sh4c.radius = 0.75f; sh4c.rotation = new Vector3(-90f, 0f, 0f);
        var col4c = ps4c.collision;
        col4c.enabled = true; col4c.type = ParticleSystemCollisionType.World; col4c.mode = ParticleSystemCollisionMode.Collision3D;
        col4c.bounce = 0.55f; col4c.dampen = 0.22f; col4c.radiusScale = 0.85f; col4c.collidesWith = ~(1 << 2);
        var rot4c = ps4c.rotationOverLifetime;
        rot4c.enabled = true; rot4c.separateAxes = true;
        rot4c.x = new ParticleSystem.MinMaxCurve(-6f, 6f);
        rot4c.y = new ParticleSystem.MinMaxCurve(-6f, 6f);
        rot4c.z = new ParticleSystem.MinMaxCurve(-6f, 6f);
        var size4c = ps4c.sizeOverLifetime; size4c.enabled = true;
        size4c.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.8f, 1f), new Keyframe(1f, 0f)));
        var ren4c = ps4c.GetComponent<ParticleSystemRenderer>();
        ren4c.renderMode = ParticleSystemRenderMode.Mesh;
        ren4c.mesh = meteorMesh;
        ren4c.sharedMaterial = matMagmaMeteor3D;
        ren4c.shadowCastingMode = ShadowCastingMode.On;

        // Layer 4D: Crater Shockwave (Horizontal Billboard, Start Size 5.0)
        GameObject l4dObj = new GameObject("L4D_Residual_CraterShockwave");
        l4dObj.transform.SetParent(root.transform, false);
        l4dObj.transform.localPosition = new Vector3(0f, 0.08f, 0f);
        ParticleSystem ps4d = l4dObj.AddComponent<ParticleSystem>();
        var main4d = ps4d.main;
        main4d.duration = 0.65f;
        main4d.loop = false;
        main4d.startLifetime = 0.48f;
        main4d.startSpeed = 0f;
        main4d.startSize = 5.0f;
        main4d.startColor = new Color(1f * 3.8f, 0.44f * 3.8f, 0.08f * 3.8f, 1f);
        main4d.playOnAwake = true;
        var em4d = ps4d.emission; em4d.rateOverTime = 0f; em4d.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
        var sh4d = ps4d.shape; sh4d.enabled = false;
        var size4d = ps4d.sizeOverLifetime; size4d.enabled = true;
        size4d.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.18f), new Keyframe(0.35f, 0.95f), new Keyframe(1f, 1.60f)));
        var col4d = ps4d.colorOverLifetime; col4d.enabled = true;
        Gradient g4d = new Gradient();
        g4d.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.78f, 0.25f), 0f), new GradientColorKey(new Color(0.95f, 0.16f, 0.02f), 1f) },
            new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.70f, 0.45f), new GradientAlphaKey(0f, 1f) });
        col4d.color = new ParticleSystem.MinMaxGradient(g4d);
        var ren4d = ps4d.GetComponent<ParticleSystemRenderer>();
        ren4d.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        ren4d.sharedMaterial = matCraterRing;

        // Layer 4E: Volcanic Smoke (Billboard, Alpha Blend, Gravity Modifier -0.32)
        GameObject l4eObj = new GameObject("L4E_Residual_VolcanicSmoke");
        l4eObj.transform.SetParent(root.transform, false);
        l4eObj.transform.localPosition = new Vector3(0f, 0.35f, 0f);
        ParticleSystem ps4e = l4eObj.AddComponent<ParticleSystem>();
        var main4e = ps4e.main;
        main4e.duration = 2.6f;
        main4e.loop = false;
        main4e.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.6f);
        main4e.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 3.2f);
        main4e.startSize = new ParticleSystem.MinMaxCurve(1.8f, 3.4f);
        main4e.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main4e.startColor = new Color(0.10f, 0.08f, 0.08f, 0.84f);
        main4e.gravityModifier = -0.32f;
        main4e.simulationSpace = ParticleSystemSimulationSpace.World;
        main4e.playOnAwake = true;
        var em4e = ps4e.emission; em4e.rateOverTime = 0f; em4e.SetBursts(new[] { new ParticleSystem.Burst(0.05f, 14) });
        var sh4e = ps4e.shape; sh4e.shapeType = ParticleSystemShapeType.Circle; sh4e.radius = 1.45f; sh4e.rotation = new Vector3(-90f, 0f, 0f);
        var size4e = ps4e.sizeOverLifetime; size4e.enabled = true;
        size4e.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.65f), new Keyframe(0.5f, 1.35f), new Keyframe(1f, 2.10f)));
        var col4e = ps4e.colorOverLifetime; col4e.enabled = true;
        Gradient g4e = new Gradient();
        g4e.SetKeys(
            new[] { new GradientColorKey(new Color(0.18f, 0.11f, 0.09f), 0f), new GradientColorKey(new Color(0.05f, 0.05f, 0.05f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.20f), new GradientAlphaKey(0f, 1f) });
        col4e.color = new ParticleSystem.MinMaxGradient(g4e);
        ps4e.GetComponent<ParticleSystemRenderer>().sharedMaterial = matVolcanicSmoke;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    // =========================================================================
    // PROCEDURAL 3D METEOR MESH (10 VERTICES, 16 TRIANGULAR FACES)
    // =========================================================================

    private static Mesh CreateAndSaveJaggedMeteorMesh(string assetPath)
    {
        Mesh generated = MMOMeteorShowerVFX.CreateJaggedMeteor3DMesh("Mesh_JaggedMeteor3D");
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
        if (existing != null)
        {
            existing.Clear();
            existing.vertices = generated.vertices;
            existing.uv = generated.uv;
            existing.triangles = generated.triangles;
            existing.RecalculateNormals();
            existing.RecalculateBounds();
            Object.DestroyImmediate(generated);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        AssetDatabase.CreateAsset(generated, assetPath);
        return generated;
    }

    // =========================================================================
    // 4 PROCEDURAL TEXTURES
    // =========================================================================

    private static Texture2D CreateAndSaveWarningCircleTexture(string path)
    {
        const int size = 512;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[size * size];

        for (int y = 0; y < size; y++)
        {
            float dy = ((y + 0.5f) / size - 0.5f) * 2f;
            for (int x = 0; x < size; x++)
            {
                float dx = ((x + 0.5f) / size - 0.5f) * 2f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float angle = Mathf.Atan2(dy, dx);

                // Outer & inner concentric warning rings
                float outerRing = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(r - 0.84f) / 0.075f), 2.0f);
                float innerRing = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(r - 0.56f) / 0.055f), 2.0f) * 0.75f;

                // 4 Crosshair targeting ticks
                float tickMask = (r > 0.35f && r < 0.94f) ? 1f : 0f;
                float crossH = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(dy) / 0.032f), 2.2f) * tickMask;
                float crossV = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(dx) / 0.032f), 2.2f) * tickMask;

                // Soft interior danger fill
                float innerFill = Mathf.Clamp01(1f - r / 0.84f) * 0.22f;

                // Segmented notches around outer ring
                float notch = 0.72f + 0.28f * Mathf.Sin(angle * 8f);
                float alpha = Mathf.Clamp01((outerRing * notch + innerRing + (crossH + crossV) * 0.85f + innerFill)) * (r <= 1f ? 1f : 0f);
                pixels[y * size + x] = new Color(1f, 0.90f, 0.78f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return SavePngAndImport(tex, path);
    }

    private static Texture2D CreateAndSaveFlameCloudTexture(string path)
    {
        const int size = 256;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[size * size];

        for (int y = 0; y < size; y++)
        {
            float dy = ((y + 0.5f) / size - 0.5f) * 2f;
            for (int x = 0; x < size; x++)
            {
                float dx = ((x + 0.5f) / size - 0.5f) * 2f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float baseMask = Mathf.Pow(Mathf.Clamp01(1f - r), 1.50f);
                float fbm = Mathf.PerlinNoise(x * 0.035f + 2f, y * 0.035f + 5f) * 0.65f +
                            Mathf.PerlinNoise(x * 0.09f + 8f, y * 0.09f + 1f) * 0.35f;
                float alpha = Mathf.Clamp01(baseMask * (0.45f + fbm * 0.90f));
                pixels[y * size + x] = new Color(1f, 0.94f, 0.86f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return SavePngAndImport(tex, path);
    }

    private static Texture2D CreateAndSaveCoreGlowTexture(string path)
    {
        const int size = 256;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[size * size];

        for (int y = 0; y < size; y++)
        {
            float dy = ((y + 0.5f) / size - 0.5f) * 2f;
            for (int x = 0; x < size; x++)
            {
                float dx = ((x + 0.5f) / size - 0.5f) * 2f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float alpha = Mathf.Pow(Mathf.Clamp01(1f - r), 2.5f);
                pixels[y * size + x] = new Color(1f, 0.96f, 0.88f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return SavePngAndImport(tex, path);
    }

    private static Texture2D CreateAndSaveCraterRingTexture(string path)
    {
        const int size = 512;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[size * size];

        for (int y = 0; y < size; y++)
        {
            float dy = ((y + 0.5f) / size - 0.5f) * 2f;
            for (int x = 0; x < size; x++)
            {
                float dx = ((x + 0.5f) / size - 0.5f) * 2f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float angle = Mathf.Atan2(dy, dx);

                float ring = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(r - 0.74f) / 0.16f), 1.85f);
                float streaks = 0.72f + 0.28f * Mathf.PerlinNoise(Mathf.Cos(angle) * 5f + 4f, Mathf.Sin(angle) * 5f + 4f);
                float alpha = Mathf.Clamp01(ring * streaks) * (r <= 1f ? 1f : 0f);
                pixels[y * size + x] = new Color(1f, 0.90f, 0.74f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return SavePngAndImport(tex, path);
    }

    private static Texture2D SavePngAndImport(Texture2D tex, string assetPath)
    {
        File.WriteAllBytes(assetPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer != null)
        {
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = true;
            importer.SaveAndReimport();
        }

        return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
    }

    // =========================================================================
    // UNITY 6 URP MATERIALS
    // =========================================================================

    private static Material CreateOrUpdateParticleMaterial(string matPath, Texture2D mainTex, bool additive, Color baseColor)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                        ?? Shader.Find("Particles/Standard Unlit")
                        ?? Shader.Find("Sprites/Default");

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else
        {
            mat.shader = shader;
        }

        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", mainTex);
        if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", mainTex);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);

        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", additive ? 2f : 0f);
        if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
        if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
        if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", (int)CullMode.Off);

        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static GameObject BuildSkyDarkCloudPrefab(string prefabPath, Material matDarkCloud, Material matFlameGlow)
    {
        GameObject root = new GameObject("VFX_Meteor_SkyStormClouds");

        // L0A: Giant Dark Storm Clouds in the Sky
        GameObject cloudsObj = new GameObject("L0A_Sky_DarkStormClouds");
        cloudsObj.transform.SetParent(root.transform, false);
        ParticleSystem psC = cloudsObj.AddComponent<ParticleSystem>();
        var mc = psC.main;
        mc.duration = 2.6f; mc.loop = false;
        mc.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 3.5f);
        mc.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.4f);
        mc.startSize = new ParticleSystem.MinMaxCurve(7.5f, 13.5f);
        mc.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        mc.startColor = new Color(0.05f, 0.04f, 0.05f, 0.92f);
        mc.simulationSpace = ParticleSystemSimulationSpace.World;
        mc.playOnAwake = true;
        var emc = psC.emission; emc.rateOverTime = 16f; emc.SetBursts(new[] { new ParticleSystem.Burst(0f, 18) });
        var shc = psC.shape; shc.shapeType = ParticleSystemShapeType.Circle; shc.radius = 7.5f; shc.rotation = new Vector3(90f, 0f, 0f);
        var rotc = psC.rotationOverLifetime; rotc.enabled = true; rotc.z = new ParticleSystem.MinMaxCurve(-0.45f, 0.45f);
        var colc = psC.colorOverLifetime; colc.enabled = true;
        Gradient gc = new Gradient();
        gc.SetKeys(
            new[] { new GradientColorKey(new Color(0.07f, 0.05f, 0.06f), 0f), new GradientColorKey(new Color(0.03f, 0.03f, 0.04f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.92f, 0.18f), new GradientAlphaKey(0.85f, 0.72f), new GradientAlphaKey(0f, 1f) });
        colc.color = new ParticleSystem.MinMaxGradient(gc);
        psC.GetComponent<ParticleSystemRenderer>().sharedMaterial = matDarkCloud;

        // L0B: Red-Orange Apocalyptic Magma Glow beneath the dark clouds
        GameObject riftObj = new GameObject("L0B_Sky_CloudCoreMagmaGlow");
        riftObj.transform.SetParent(root.transform, false);
        riftObj.transform.localPosition = new Vector3(0f, -1.2f, 0f);
        ParticleSystem psR = riftObj.AddComponent<ParticleSystem>();
        var mr = psR.main;
        mr.duration = 2.2f; mr.loop = false;
        mr.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.4f);
        mr.startSpeed = 0.2f;
        mr.startSize = new ParticleSystem.MinMaxCurve(5.5f, 9.5f);
        mr.startColor = new Color(1f * 2.6f, 0.20f * 2.6f, 0.02f, 0.75f);
        mr.playOnAwake = true;
        var emr = psR.emission; emr.rateOverTime = 6f; emr.SetBursts(new[] { new ParticleSystem.Burst(0f, 6) });
        var shr = psR.shape; shr.shapeType = ParticleSystemShapeType.Circle; shr.radius = 4.5f; shr.rotation = new Vector3(90f, 0f, 0f);
        psR.GetComponent<ParticleSystemRenderer>().sharedMaterial = matFlameGlow;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    private static Material CreateOrUpdateMagmaMeteorLitMaterial(string matPath, Texture2D rockAlbedoTex, Texture2D lavaCrackEmissionTex)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else
        {
            mat.shader = shader;
        }

        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", rockAlbedoTex);
        if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", rockAlbedoTex);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.16f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.06f);
        if (mat.HasProperty("_EmissionMap")) mat.SetTexture("_EmissionMap", lavaCrackEmissionTex);
        if (mat.HasProperty("_EmissionColor"))
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", new Color(1f * 3.8f, 0.28f * 3.8f, 0.02f * 3.8f));
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }

        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static GameObject FindDragonUsurperInScene(GameObject currentSelection)
    {
        if (currentSelection != null && currentSelection.scene.IsValid())
        {
            Animator parentAnim = currentSelection.GetComponentInParent<Animator>();
            return parentAnim != null ? parentAnim.gameObject : currentSelection;
        }

        Animator[] animators = Object.FindObjectsByType<Animator>(FindObjectsSortMode.None);
        for (int i = 0; i < animators.Length; i++)
        {
            Animator a = animators[i];
            if (a == null) continue;
            string goName = a.gameObject.name.ToLowerInvariant();
            string ctrlName = a.runtimeAnimatorController != null ? a.runtimeAnimatorController.name.ToLowerInvariant() : "";
            if (ctrlName.Contains("usurper") || goName.Contains("usurper"))
                return a.gameObject;
        }
        return null;
    }

    private static void EnsureDirectories()
    {
        string[] dirs = { RootDir, TexDir, MatDir, MeshDir, PrefabDir };
        for (int i = 0; i < dirs.Length; i++)
        {
            if (!Directory.Exists(dirs[i]))
                Directory.CreateDirectory(dirs[i]);
        }
    }
}
#endif
