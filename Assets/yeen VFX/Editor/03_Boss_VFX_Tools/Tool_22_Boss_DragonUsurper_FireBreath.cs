#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// One-Click AAA VFX Generator for Dragon Usurper Red:
/// System 2 — Head-Tracked Torrential Dragon Breath (4 Layers)
/// Menu: VFX Mentor/22. สร้างเอฟเฟกต์พ่นไฟมังกร 4 เลเยอร์ (Dragon Breath VFX)
/// </summary>
public static class VFXDragonBreathGenerator
{
    private const string RootDir = "Assets/yeen VFX/03_VFX_Prefabs_And_Assets/DragonBreath";
    private const string TexDir = RootDir + "/Textures";
    private const string MatDir = RootDir + "/Materials";
    private const string MeshDir = RootDir + "/Meshes";
    private const string PrefabDir = RootDir + "/Prefabs";

    [MenuItem("VFX Mentor/22. สร้างเอฟเฟกต์พ่นไฟมังกร 4 เลเยอร์ (Dragon Breath VFX)")]
    public static void GenerateDragonBreathVFX()
    {
        EnsureDirectories();

        // 1. Procedural Textures
        Texture2D texMagmaFlash = CreateAndSaveMagmaChargeTexture(TexDir + "/TEX_DragonBreath_MagmaCharge.png");
        Texture2D texFlameBlob = CreateAndSaveTurbulentFlameTexture(TexDir + "/TEX_DragonBreath_FlamePlume.png");
        Texture2D texFlameTongue = CreateAndSaveFlameTongueTexture(TexDir + "/TEX_DragonBreath_FlameTongue.png");
        Texture2D texFireStreak = CreateAndSaveFireStreakTexture(TexDir + "/TEX_DragonBreath_FireStreak.png");
        Texture2D texPressureRing = CreateAndSavePressureRingTexture(TexDir + "/TEX_DragonBreath_PressureRing.png");
        Texture2D texBlackSmoke = CreateAndSaveThickSmokeTexture(TexDir + "/TEX_DragonBreath_ThickSmoke.png");

        // 2. Procedural Mesh (Quad for Pressure Rings)
        Mesh ringQuadMesh = CreateAndSaveRingQuadMesh(MeshDir + "/Mesh_DragonBreathRingQuad.asset");

        // 3. URP Particle Materials (Pure White Base so Particle HDR Fiery Red shines without desaturation)
        Material matMagmaCharge = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_DragonBreath_ThroatCharge.mat", texMagmaFlash, true, Color.white);
        Material matCoreFlame = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_DragonBreath_CoreFlame.mat", texFlameBlob, true, Color.white);
        Material matOuterFlame = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_DragonBreath_OuterFlame.mat", texFlameTongue, true, Color.white);
        Material matFireStreak = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_DragonBreath_FireStreak.mat", texFireStreak, true, Color.white);
        Material matPressureRing = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_DragonBreath_PressureRing.mat", texPressureRing, true, Color.white);
        Material matBlackSmoke = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_DragonBreath_ThickBlackSmoke.mat", texBlackSmoke, false, new Color(0.11f, 0.09f, 0.09f, 0.88f));

        // 4. Build Prefabs
        GameObject mouthStreamPrefab = BuildBreathMouthStreamPrefab(
            PrefabDir + "/VFX_DragonBreath_MouthStream.prefab",
            ringQuadMesh, matMagmaCharge, matCoreFlame, matOuterFlame, matFireStreak, matPressureRing);

        GameObject groundImpactPrefab = BuildBreathGroundImpactPrefab(
            PrefabDir + "/VFX_DragonBreath_GroundScorchImpact.prefab",
            matOuterFlame, matBlackSmoke);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 5. Auto-install on selected Dragon Usurper Red (or auto-find Dragon in active scene)
        GameObject selected = FindTargetDragonInScene(Selection.activeGameObject);
        string installSummary;
        if (selected != null && selected.scene.IsValid())
        {
            MMODragonBreathVFX controller = selected.GetComponent<MMODragonBreathVFX>();
            if (controller == null)
                controller = Undo.AddComponent<MMODragonBreathVFX>(selected);

            Undo.RecordObject(controller, "Wire Dragon Breath VFX");
            controller.breathMouthStreamPrefab = mouthStreamPrefab;
            controller.breathGroundImpactPrefab = groundImpactPrefab;
            controller.targetAnimator = selected.GetComponent<Animator>() ?? selected.GetComponentInChildren<Animator>();

            Transform detectedBone = MMODragonBreathVFX.AutoFindDragonMouthOrHeadBone(selected.transform);
            controller.dragonHeadOrMouthBone = detectedBone;

            Transform[] allBones = selected.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < allBones.Length; i++)
            {
                string lower = allBones[i].name.ToLowerInvariant();
                if (controller.dragonUpperMouthBone == null && (lower.Contains("uppermouth01") || lower.Contains("mouth01")))
                    controller.dragonUpperMouthBone = allBones[i];
                if (controller.dragonLowerJawBone == null && (lower.Contains("jaw01") || lower == "jaw"))
                    controller.dragonLowerJawBone = allBones[i];
            }

            Transform mouthPivot = selected.transform.Find("Pivot_DragonMouthOrigin");
            if (mouthPivot == null)
            {
                GameObject mp = new GameObject("Pivot_DragonMouthOrigin");
                Undo.RegisterCreatedObjectUndo(mp, "Create Dragon Mouth Pivot");
                mp.transform.SetParent(selected.transform, false);
                mouthPivot = mp.transform;
            }
            controller.pivotDragonMouthOrigin = mouthPivot;

            Transform impactPivot = selected.transform.Find("Pivot_DragonBreathImpact");
            if (impactPivot == null)
            {
                GameObject ip = new GameObject("Pivot_DragonBreathImpact");
                Undo.RegisterCreatedObjectUndo(ip, "Create Dragon Breath Impact Pivot");
                ip.transform.SetParent(selected.transform, false);
                impactPivot = ip.transform;
            }
            controller.pivotDragonBreathImpact = impactPivot;

            EditorUtility.SetDirty(controller);
            string boneName = detectedBone != null ? detectedBone.name : "ไม่พบ (ใช้ Root)";
            installSummary = $"ติดตั้งบน '{selected.name}' สำเร็จ!\nกระดูกหลัก: '{boneName}'\n\nกด Play แล้วกด T ค้างเพื่อพ่นไฟ และกด Q/E เพื่อหันหัวซ้าย-ขวา";
        }
        else
        {
            installSummary = "สร้าง Prefabs และ Assets ครบแล้ว!\n(หากต้องการติดตั้งอัตโนมัติ ให้คลิกเลือก Dragon Usurper Red ใน Hierarchy แล้วกดเมนูนี้อีกครั้ง)";
        }

        Debug.Log($"[VFXDragonBreathGenerator] Generated all 4-layer assets at '{RootDir}'. {installSummary}");
        EditorUtility.DisplayDialog(
            "Dragon Breath VFX (4 Layers — Head Tracked)",
            $"สร้างระบบเอฟเฟกต์พ่นไฟมังกรติดปาก 4 เลเยอร์ สำเร็จ 100%!\n\nโฟลเดอร์ไฟล์:\n{RootDir}\n\n{installSummary}",
            "ตกลง");
    }

    // =========================================================================
    // PREFAB 1: MOUTH STREAM (LAYERS 1, 2, 3)
    // =========================================================================

    private static GameObject BuildBreathMouthStreamPrefab(
        string prefabPath,
        Mesh ringQuadMesh,
        Material matMagmaCharge,
        Material matCoreFlame,
        Material matOuterFlame,
        Material matFireStreak,
        Material matPressureRing)
    {
        GameObject root = new GameObject("VFX_DragonBreath_MouthStream");

        // ---------------------------------------------------------------------
        // LAYER 1: Anticipation / Throat Magma Charge (Billboard, Local, 1.6, HDR 4.8x)
        // ---------------------------------------------------------------------
        GameObject l1Obj = new GameObject("L1_Anticipation_ThroatCharge");
        l1Obj.transform.SetParent(root.transform, false);

        ParticleSystem ps1 = l1Obj.AddComponent<ParticleSystem>();
        var main1 = ps1.main;
        main1.duration = 1f;
        main1.loop = true;
        main1.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.28f);
        main1.startSpeed = 0f;
        main1.startSize = 1.6f;
        main1.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main1.startColor = new Color(1f * 3.6f, 0.14f * 3.6f, 0.004f, 1f);
        main1.simulationSpace = ParticleSystemSimulationSpace.Local;
        main1.playOnAwake = false;

        var em1 = ps1.emission;
        em1.rateOverTime = 14f;
        em1.SetBursts(new[] { new ParticleSystem.Burst(0f, 2) });

        var sh1 = ps1.shape;
        sh1.enabled = false;

        var size1 = ps1.sizeOverLifetime;
        size1.enabled = true;
        size1.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.55f),
            new Keyframe(0.35f, 1.1f),
            new Keyframe(1f, 0.35f)));

        var col1 = ps1.colorOverLifetime;
        col1.enabled = true;
        Gradient g1 = new Gradient();
        g1.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.22f, 0.01f), 0f), new GradientColorKey(new Color(0.92f, 0.03f, 0f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0f, 1f) });
        col1.color = new ParticleSystem.MinMaxGradient(g1);

        var ren1 = ps1.GetComponent<ParticleSystemRenderer>();
        ren1.renderMode = ParticleSystemRenderMode.Billboard;
        ren1.sharedMaterial = matMagmaCharge;

        // ---------------------------------------------------------------------
        // LAYER 2A: Main Action / Mouth-Locked Core (Billboard, LOCAL, Speed 12, Life 0.14, Rate 50)
        // ---------------------------------------------------------------------
        GameObject l2aObj = new GameObject("L2A_Main_MouthLockedCore");
        l2aObj.transform.SetParent(root.transform, false);

        ParticleSystem ps2a = l2aObj.AddComponent<ParticleSystem>();
        var main2a = ps2a.main;
        main2a.duration = 1f;
        main2a.loop = true;
        main2a.startLifetime = 0.14f;
        main2a.startSpeed = 12f;
        main2a.startSize = new ParticleSystem.MinMaxCurve(0.65f, 1.15f);
        main2a.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main2a.startColor = new Color(1f * 3.5f, 0.13f * 3.5f, 0.004f, 1f);
        main2a.simulationSpace = ParticleSystemSimulationSpace.Local; // Glued to dragon's mouth!
        main2a.maxParticles = 120;
        main2a.playOnAwake = false;

        var em2a = ps2a.emission;
        em2a.rateOverTime = 50f;

        var sh2a = ps2a.shape;
        sh2a.shapeType = ParticleSystemShapeType.Cone;
        sh2a.angle = 7f;
        sh2a.radius = 0.16f;

        var size2a = ps2a.sizeOverLifetime;
        size2a.enabled = true;
        size2a.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.45f),
            new Keyframe(0.5f, 1.0f),
            new Keyframe(1f, 1.35f)));

        var col2a = ps2a.colorOverLifetime;
        col2a.enabled = true;
        Gradient g2a = new Gradient();
        g2a.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.20f, 0.01f), 0f), new GradientColorKey(new Color(0.92f, 0.02f, 0f), 1f) },
            new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.85f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col2a.color = new ParticleSystem.MinMaxGradient(g2a);

        var ren2a = ps2a.GetComponent<ParticleSystemRenderer>();
        ren2a.renderMode = ParticleSystemRenderMode.Billboard;
        ren2a.sharedMaterial = matCoreFlame;

        // ---------------------------------------------------------------------
        // LAYER 2B: Main Action / Superheated Core Jet (World, Cone, Noise 0.95)
        // ---------------------------------------------------------------------
        GameObject l2bObj = new GameObject("L2B_Main_SuperheatedCoreJet");
        l2bObj.transform.SetParent(root.transform, false);

        ParticleSystem ps2b = l2bObj.AddComponent<ParticleSystem>();
        var main2b = ps2b.main;
        main2b.duration = 1f;
        main2b.loop = true;
        main2b.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.52f);
        main2b.startSpeed = new ParticleSystem.MinMaxCurve(22f, 30f);
        main2b.startSize = new ParticleSystem.MinMaxCurve(0.60f, 1.25f);
        main2b.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main2b.startColor = new Color(1f * 3.4f, 0.12f * 3.4f, 0.002f, 1f);
        main2b.simulationSpace = ParticleSystemSimulationSpace.World;
        main2b.maxParticles = 240;
        main2b.playOnAwake = false;

        var em2b = ps2b.emission;
        em2b.rateOverTime = 70f;

        var sh2b = ps2b.shape;
        sh2b.shapeType = ParticleSystemShapeType.Cone;
        sh2b.angle = 9f;
        sh2b.radius = 0.22f;

        var noise2b = ps2b.noise;
        noise2b.enabled = true;
        noise2b.strength = 0.95f;
        noise2b.frequency = 1.6f;
        noise2b.scrollSpeed = 2.5f;

        var size2b = ps2b.sizeOverLifetime;
        size2b.enabled = true;
        size2b.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.45f),
            new Keyframe(0.55f, 1.35f),
            new Keyframe(1f, 1.85f)));

        var col2b = ps2b.colorOverLifetime;
        col2b.enabled = true;
        Gradient g2b = new Gradient();
        g2b.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1f, 0.20f, 0.01f), 0f),
                new GradientColorKey(new Color(0.98f, 0.06f, 0f), 0.5f),
                new GradientColorKey(new Color(0.68f, 0.01f, 0f), 1f)
            },
            new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.85f, 0.65f), new GradientAlphaKey(0f, 1f) });
        col2b.color = new ParticleSystem.MinMaxGradient(g2b);

        var ren2b = ps2b.GetComponent<ParticleSystemRenderer>();
        ren2b.renderMode = ParticleSystemRenderMode.Billboard;
        ren2b.sharedMaterial = matCoreFlame;

        // ---------------------------------------------------------------------
        // LAYER 2C: Main Action / Outer Dragon Flames (World, Cone, Noise 0.95)
        // ---------------------------------------------------------------------
        GameObject l2cObj = new GameObject("L2C_Main_OuterDragonFlames");
        l2cObj.transform.SetParent(root.transform, false);

        ParticleSystem ps2c = l2cObj.AddComponent<ParticleSystem>();
        var main2c = ps2c.main;
        main2c.duration = 1f;
        main2c.loop = true;
        main2c.startLifetime = new ParticleSystem.MinMaxCurve(0.48f, 0.82f);
        main2c.startSpeed = new ParticleSystem.MinMaxCurve(18f, 27f);
        main2c.startSize = new ParticleSystem.MinMaxCurve(0.95f, 2.25f);
        main2c.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main2c.startColor = new Color(1f * 3.0f, 0.05f * 3.0f, 0f, 1f);
        main2c.simulationSpace = ParticleSystemSimulationSpace.World;
        main2c.maxParticles = 320;
        main2c.playOnAwake = false;

        var em2c = ps2c.emission;
        em2c.rateOverTime = 85f;

        var sh2c = ps2c.shape;
        sh2c.shapeType = ParticleSystemShapeType.Cone;
        sh2c.angle = 14.5f;
        sh2c.radius = 0.30f;

        var noise2c = ps2c.noise;
        noise2c.enabled = true;
        noise2c.strength = 0.95f;
        noise2c.frequency = 1.25f;
        noise2c.scrollSpeed = 2.0f;

        var rot2c = ps2c.rotationOverLifetime;
        rot2c.enabled = true;
        rot2c.z = new ParticleSystem.MinMaxCurve(-2.8f, 2.8f);

        var size2c = ps2c.sizeOverLifetime;
        size2c.enabled = true;
        size2c.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.40f),
            new Keyframe(0.45f, 1.45f),
            new Keyframe(1f, 2.35f)));

        var col2c = ps2c.colorOverLifetime;
        col2c.enabled = true;
        Gradient g2c = new Gradient();
        g2c.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1f, 0.12f, 0.01f), 0f),
                new GradientColorKey(new Color(0.90f, 0.03f, 0f), 0.55f),
                new GradientColorKey(new Color(0.42f, 0.01f, 0f), 1f)
            },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.92f, 0.14f), new GradientAlphaKey(0.65f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col2c.color = new ParticleSystem.MinMaxGradient(g2c);

        var ren2c = ps2c.GetComponent<ParticleSystemRenderer>();
        ren2c.renderMode = ParticleSystemRenderMode.Billboard;
        ren2c.sharedMaterial = matOuterFlame;

        // ---------------------------------------------------------------------
        // LAYER 3A: Secondary / High-Speed Fire Streaks (Stretched Billboard)
        // ---------------------------------------------------------------------
        GameObject l3aObj = new GameObject("L3A_Secondary_FireStreaks");
        l3aObj.transform.SetParent(root.transform, false);

        ParticleSystem ps3a = l3aObj.AddComponent<ParticleSystem>();
        var main3a = ps3a.main;
        main3a.duration = 1f;
        main3a.loop = true;
        main3a.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.52f);
        main3a.startSpeed = new ParticleSystem.MinMaxCurve(28f, 40f);
        main3a.startSize = new ParticleSystem.MinMaxCurve(0.16f, 0.34f);
        main3a.startColor = new Color(1f * 3.5f, 0.10f * 3.5f, 0f, 1f);
        main3a.simulationSpace = ParticleSystemSimulationSpace.World;
        main3a.maxParticles = 200;
        main3a.playOnAwake = false;

        var em3a = ps3a.emission;
        em3a.rateOverTime = 60f;

        var sh3a = ps3a.shape;
        sh3a.shapeType = ParticleSystemShapeType.Cone;
        sh3a.angle = 13f;
        sh3a.radius = 0.28f;

        var col3a = ps3a.colorOverLifetime;
        col3a.enabled = true;
        Gradient g3a = new Gradient();
        g3a.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.16f, 0.01f), 0f), new GradientColorKey(new Color(0.90f, 0.02f, 0f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.18f), new GradientAlphaKey(0f, 1f) });
        col3a.color = new ParticleSystem.MinMaxGradient(g3a);

        var ren3a = ps3a.GetComponent<ParticleSystemRenderer>();
        ren3a.renderMode = ParticleSystemRenderMode.Stretch;
        ren3a.velocityScale = 0.04f;
        ren3a.lengthScale = 3.8f;
        ren3a.sharedMaterial = matFireStreak;

        // ---------------------------------------------------------------------
        // LAYER 3B: Secondary / Pressure Rings (Mesh Quad, Alignment = Velocity)
        // ---------------------------------------------------------------------
        GameObject l3bObj = new GameObject("L3B_Secondary_PressureRings");
        l3bObj.transform.SetParent(root.transform, false);

        ParticleSystem ps3b = l3bObj.AddComponent<ParticleSystem>();
        var main3b = ps3b.main;
        main3b.duration = 1f;
        main3b.loop = true;
        main3b.startLifetime = 0.42f;
        main3b.startSpeed = 24f;
        main3b.startSize = 0.85f;
        main3b.startColor = new Color(1f * 3.2f, 0.08f * 3.2f, 0f, 1f);
        main3b.simulationSpace = ParticleSystemSimulationSpace.World;
        main3b.maxParticles = 40;
        main3b.playOnAwake = false;

        var em3b = ps3b.emission;
        em3b.rateOverTime = 11f;

        var sh3b = ps3b.shape;
        sh3b.shapeType = ParticleSystemShapeType.Cone;
        sh3b.angle = 2f;
        sh3b.radius = 0.08f;

        var size3b = ps3b.sizeOverLifetime;
        size3b.enabled = true;
        size3b.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.45f),
            new Keyframe(0.5f, 1.75f),
            new Keyframe(1f, 2.85f)));

        var col3b = ps3b.colorOverLifetime;
        col3b.enabled = true;
        Gradient g3b = new Gradient();
        g3b.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.14f, 0.01f), 0f), new GradientColorKey(new Color(0.85f, 0.01f, 0f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.15f), new GradientAlphaKey(0f, 1f) });
        col3b.color = new ParticleSystem.MinMaxGradient(g3b);

        var ren3b = ps3b.GetComponent<ParticleSystemRenderer>();
        ren3b.renderMode = ParticleSystemRenderMode.Mesh;
        ren3b.mesh = ringQuadMesh;
        ren3b.alignment = ParticleSystemRenderSpace.Velocity;
        ren3b.sharedMaterial = matPressureRing;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    // =========================================================================
    // PREFAB 2: DYNAMIC SWEEPING GROUND IMPACT (LAYER 4A & 4B)
    // =========================================================================

    private static GameObject BuildBreathGroundImpactPrefab(
        string prefabPath,
        Material matOuterFlame,
        Material matBlackSmoke)
    {
        GameObject root = new GameObject("VFX_DragonBreath_GroundScorchImpact");

        // ---------------------------------------------------------------------
        // LAYER 4A: Impact / Ground Scorch Fire
        // ---------------------------------------------------------------------
        GameObject l4aObj = new GameObject("L4A_Impact_GroundScorchFire");
        l4aObj.transform.SetParent(root.transform, false);

        ParticleSystem ps4a = l4aObj.AddComponent<ParticleSystem>();
        var main4a = ps4a.main;
        main4a.duration = 1f;
        main4a.loop = true;
        main4a.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.15f);
        main4a.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.8f);
        main4a.startSize = new ParticleSystem.MinMaxCurve(1.1f, 2.2f);
        main4a.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main4a.startColor = new Color(1f * 4.2f, 0.08f * 4.2f, 0.02f * 4.2f, 1f);
        main4a.gravityModifier = -0.22f;
        main4a.simulationSpace = ParticleSystemSimulationSpace.World;
        main4a.maxParticles = 240;
        main4a.playOnAwake = false;

        var em4a = ps4a.emission;
        em4a.rateOverTime = 42f;

        var sh4a = ps4a.shape;
        sh4a.shapeType = ParticleSystemShapeType.Circle;
        sh4a.radius = 1.35f;
        sh4a.rotation = new Vector3(-90f, 0f, 0f);

        var col4a = ps4a.colorOverLifetime;
        col4a.enabled = true;
        Gradient g4a = new Gradient();
        g4a.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.22f, 0.08f), 0f), new GradientColorKey(new Color(0.85f, 0.02f, 0.01f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.95f, 0.16f), new GradientAlphaKey(0f, 1f) });
        col4a.color = new ParticleSystem.MinMaxGradient(g4a);

        var ren4a = ps4a.GetComponent<ParticleSystemRenderer>();
        ren4a.renderMode = ParticleSystemRenderMode.Billboard;
        ren4a.sharedMaterial = matOuterFlame;

        // ---------------------------------------------------------------------
        // LAYER 4B: Residual / Thick Black Smoke (Gravity Modifier = -0.35, Alpha Blend)
        // ---------------------------------------------------------------------
        GameObject l4bObj = new GameObject("L4B_Residual_ThickBlackSmoke");
        l4bObj.transform.SetParent(root.transform, false);
        l4bObj.transform.localPosition = new Vector3(0f, 0.35f, 0f);

        ParticleSystem ps4b = l4bObj.AddComponent<ParticleSystem>();
        var main4b = ps4b.main;
        main4b.duration = 1f;
        main4b.loop = true;
        main4b.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
        main4b.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.1f);
        main4b.startSize = new ParticleSystem.MinMaxCurve(1.4f, 2.8f);
        main4b.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main4b.startColor = new Color(0.10f, 0.08f, 0.08f, 0.84f);
        main4b.gravityModifier = -0.35f;
        main4b.simulationSpace = ParticleSystemSimulationSpace.World;
        main4b.maxParticles = 180;
        main4b.playOnAwake = false;

        var em4b = ps4b.emission;
        em4b.rateOverTime = 24f;

        var sh4b = ps4b.shape;
        sh4b.shapeType = ParticleSystemShapeType.Circle;
        sh4b.radius = 1.45f;
        sh4b.rotation = new Vector3(-90f, 0f, 0f);

        var rot4b = ps4b.rotationOverLifetime;
        rot4b.enabled = true;
        rot4b.z = new ParticleSystem.MinMaxCurve(-1.2f, 1.2f);

        var size4b = ps4b.sizeOverLifetime;
        size4b.enabled = true;
        size4b.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.65f),
            new Keyframe(0.5f, 1.35f),
            new Keyframe(1f, 2.15f)));

        var col4b = ps4b.colorOverLifetime;
        col4b.enabled = true;
        Gradient g4b = new Gradient();
        g4b.SetKeys(
            new[] { new GradientColorKey(new Color(0.14f, 0.10f, 0.09f), 0f), new GradientColorKey(new Color(0.05f, 0.05f, 0.05f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.22f), new GradientAlphaKey(0f, 1f) });
        col4b.color = new ParticleSystem.MinMaxGradient(g4b);

        var ren4b = ps4b.GetComponent<ParticleSystemRenderer>();
        ren4b.renderMode = ParticleSystemRenderMode.Billboard;
        ren4b.sharedMaterial = matBlackSmoke;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    // =========================================================================
    // PROCEDURAL MESH (RING QUAD ORIENTED FOR VELOCITY ALIGNMENT)
    // =========================================================================

    private static Mesh CreateAndSaveRingQuadMesh(string assetPath)
    {
        // Quad lying on XY plane (normal along Z) so Alignment = Velocity faces the travel axis
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
        Mesh mesh = existing != null ? existing : new Mesh();
        mesh.Clear();
        mesh.name = "Mesh_DragonBreathRingQuad";
        mesh.vertices = new[]
        {
            new Vector3(-0.5f, -0.5f, 0f),
            new Vector3( 0.5f, -0.5f, 0f),
            new Vector3( 0.5f,  0.5f, 0f),
            new Vector3(-0.5f,  0.5f, 0f)
        };
        mesh.uv = new[]
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(1f, 1f),
            new Vector2(0f, 1f)
        };
        mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        if (existing == null)
            AssetDatabase.CreateAsset(mesh, assetPath);
        else
            EditorUtility.SetDirty(mesh);

        return mesh;
    }

    // =========================================================================
    // PROCEDURAL TEXTURES
    // =========================================================================

    private static Texture2D CreateAndSaveMagmaChargeTexture(string path)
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
                float core = Mathf.Pow(Mathf.Clamp01(1f - r), 2.8f);
                float rays = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(dx * 3.5f)), 2f) * Mathf.Clamp01(1f - r) +
                             Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(dy * 3.5f)), 2f) * Mathf.Clamp01(1f - r);
                float alpha = Mathf.Clamp01(core * 1.15f + rays * 0.42f);
                pixels[y * size + x] = new Color(1f, 0.96f, 0.85f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return SavePngAndImport(tex, path);
    }

    private static Texture2D CreateAndSaveFlameTongueTexture(string path)
    {
        const int size = 256;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[size * size];

        for (int y = 0; y < size; y++)
        {
            float v = (y + 0.5f) / size; // 0 base -> 1 licking flame tip
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size;
                float lick = 0.11f * Mathf.Sin(v * 8.5f) * v;
                float dx = Mathf.Abs((u - 0.5f) + lick) * 2f;
                float width = Mathf.Lerp(0.68f, 0.05f, Mathf.Pow(v, 0.68f)) * Mathf.SmoothStep(0f, 0.16f, v);
                float body = Mathf.Clamp01(1f - dx / Mathf.Max(0.02f, width));
                float turb = Mathf.PerlinNoise(u * 6.5f + 2.1f, v * 6.5f + 5.3f);
                float alpha = Mathf.Clamp01(Mathf.Pow(body, 1.35f) * (0.55f + 0.80f * turb) * (1f - v * 0.55f));
                pixels[y * size + x] = new Color(1f, 0.96f, 0.88f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return SavePngAndImport(tex, path);
    }

    private static Texture2D CreateAndSaveTurbulentFlameTexture(string path)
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
                float baseMask = Mathf.Pow(Mathf.Clamp01(1f - r), 1.45f);
                float n1 = Mathf.PerlinNoise(x * 0.035f + 1.3f, y * 0.035f + 4.7f);
                float n2 = Mathf.PerlinNoise(x * 0.09f + 8.1f, y * 0.09f + 2.2f);
                float wisps = Mathf.Clamp01(baseMask * (0.45f + n1 * 0.65f + n2 * 0.35f));
                pixels[y * size + x] = new Color(1f, 0.95f, 0.86f, wisps);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return SavePngAndImport(tex, path);
    }

    private static Texture2D CreateAndSaveFireStreakTexture(string path)
    {
        const int w = 256, h = 64;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[w * h];

        for (int y = 0; y < h; y++)
        {
            float dy = Mathf.Abs(((y + 0.5f) / h) - 0.5f) * 2f;
            float coreY = Mathf.Pow(Mathf.Clamp01(1f - dy), 2.5f);
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w;
                float lengthMask = Mathf.SmoothStep(0f, 0.15f, u) * Mathf.Pow(Mathf.Clamp01(1f - u), 1.3f);
                float alpha = Mathf.Clamp01(coreY * lengthMask * 1.4f);
                pixels[y * w + x] = new Color(1f, 0.92f, 0.72f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return SavePngAndImport(tex, path);
    }

    private static Texture2D CreateAndSavePressureRingTexture(string path)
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
                float ring = Mathf.Clamp01(1f - Mathf.Abs(r - 0.74f) / 0.14f);
                ring = Mathf.Pow(ring, 1.85f);
                float n = 0.75f + 0.25f * Mathf.PerlinNoise(x * 0.06f + 3f, y * 0.06f + 6f);
                float alpha = Mathf.Clamp01(ring * n) * (r <= 1f ? 1f : 0f);
                pixels[y * size + x] = new Color(1f, 0.92f, 0.72f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return SavePngAndImport(tex, path);
    }

    private static Texture2D CreateAndSaveThickSmokeTexture(string path)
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
                float mask = Mathf.Pow(Mathf.Clamp01(1f - r), 1.55f);
                float fbm = Mathf.PerlinNoise(x * 0.03f + 5f, y * 0.03f + 2f) * 0.65f +
                            Mathf.PerlinNoise(x * 0.08f + 1f, y * 0.08f + 9f) * 0.35f;
                float alpha = Mathf.Clamp01(mask * (0.5f + fbm * 0.85f));
                pixels[y * size + x] = new Color(0.85f, 0.85f, 0.85f, alpha);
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
    // URP MATERIALS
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

    private static GameObject FindTargetDragonInScene(GameObject currentSelection)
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
            if (ctrlName.Contains("usurper") || ctrlName.Contains("souleater") || ctrlName.Contains("dragon") || goName.Contains("usurper") || goName.Contains("dragon"))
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
