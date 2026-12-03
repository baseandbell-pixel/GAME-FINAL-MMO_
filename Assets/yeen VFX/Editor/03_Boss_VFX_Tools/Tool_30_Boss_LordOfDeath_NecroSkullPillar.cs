#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// One-Click AAA VFX Generator for Boss "Lord of the Death":
/// Necromantic Skull Circle &amp; Erupting Light Pillar VFX (4 Layers) synced to "Charge"
/// Menu: VFX Mentor/30. สร้างเอฟเฟกต์วงเวทย์หัวกะโหลกสีเขียว + เสาแสงพุ่งโจมตี (Lord of the Death - Charge)
/// </summary>
public static class VFXLordOfDeathNecroPillarGenerator
{
    private const string RootDir = "Assets/yeen VFX/03_VFX_Prefabs_And_Assets/Generated_VFX/VFX_LordOfDeathNecroPillar";
    private const string TexDir = RootDir + "/Textures";
    private const string MatDir = RootDir + "/Materials";
    private const string MeshDir = RootDir + "/Meshes";
    private const string PrefabPath = RootDir + "/VFX_LordOfDeath_NecroSkullPillar.prefab";

    [MenuItem("VFX Mentor/30. สร้างเอฟเฟกต์วงเวทย์หัวกะโหลกสีเขียว + เสาแสงพุ่งโจมตี (Lord of the Death - Casting Attack)")]
    public static void GenerateLordOfDeathNecroPillarVFX()
    {
        EnsureDirectories();

        // 1. Procedural Textures (5 files including 512x512 8-Skull Magic Circle)
        Texture2D rawSkullTex = MMOLordOfDeathNecroPillarVFX.GenerateNecroSkullMagicCircleTexture(512);
        Texture2D texSkullCircle = SavePngAndImport(rawSkullTex, TexDir + "/T_NecroSkullMagicCircle.png");
        Texture2D texPillarStreaks = CreateAndSavePillarStreaksTexture(TexDir + "/T_NecroPillarStreaks.png");
        Texture2D texShockwaveRing = CreateAndSaveShockwaveRingTexture(TexDir + "/T_NecroShockwaveRing.png");
        Texture2D texSoulSpark = CreateAndSaveSoulSparkTexture(TexDir + "/T_NecroSoulSpark.png");
        Texture2D texCursedMist = CreateAndSaveCursedMistTexture(TexDir + "/T_NecroCursedMist.png");

        // 2. Procedural 3D Light Pillar Mesh (36 segments, 5 rings, height 9.5, Vertex Color Alpha Fade)
        Mesh pillarMesh = CreateAndSaveNecroPillarMesh(MeshDir + "/Mesh_NecroLightPillar3D.asset");

        // 3. Unity 6 URP Materials (Additive HDR Cull=Off & Alpha Blend)
        Material matSkullCircle = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Necro_SkullMagicCircleHDR.mat", texSkullCircle, true, Color.white);
        Material matPillarStreaks = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Necro_LightPillarHDR.mat", texPillarStreaks, true, Color.white);
        Material matShockwaveRing = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Necro_ShockwaveRingHDR.mat", texShockwaveRing, true, Color.white);
        Material matSoulSpark = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Necro_SoulSparkHDR.mat", texSoulSpark, true, Color.white);
        Material matCursedMist = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Necro_CursedMistAlpha.mat", texCursedMist, false, new Color(0.14f, 0.52f, 0.24f, 0.80f));

        // 4. Build 4-Layer Necromantic Skull Circle & Erupting Pillar Prefab
        GameObject prefab = BuildNecroSkullPillarPrefab(
            PrefabPath, pillarMesh,
            matSkullCircle, matPillarStreaks, matSoulSpark, matShockwaveRing, matCursedMist);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 5. Auto-find Lord of the Death (or selected object in Hierarchy) and wire MMOLordOfDeathNecroPillarVFX
        GameObject targetLord = FindLordOfDeathInScene(Selection.activeGameObject);
        string summary;
        if (targetLord != null && targetLord.scene.IsValid())
        {
            MMOLordOfDeathNecroPillarVFX controller = targetLord.GetComponent<MMOLordOfDeathNecroPillarVFX>();
            if (controller == null)
                controller = Undo.AddComponent<MMOLordOfDeathNecroPillarVFX>(targetLord);

            Undo.RecordObject(controller, "Wire Necro Skull Circle & Pillar VFX on Lord of the Death");
            controller.necroSkullPillarPrefab = prefab;
            controller.targetAnimator = targetLord.GetComponent<Animator>() ?? targetLord.GetComponentInChildren<Animator>();
            controller.enableAutoAnimatorSync = true;
            controller.chargeSyncRules = new List<MMOLordOfDeathNecroPillarVFX.ChargeAnimSyncRule>
            {
                new MMOLordOfDeathNecroPillarVFX.ChargeAnimSyncRule
                {
                    animatorStateName = "Casting Attack",
                    layerIndex = 0,
                    triggerNormalizedTime = 0.25f
                }
            };

            EditorUtility.SetDirty(controller);
            summary = $"ติดตั้งบน '{targetLord.name}' สำเร็จ 100%!\nซิงก์ท่า: 'Casting Attack' @ 0.25\n\nกด Play แล้วกดปุ่ม N (หรือเล่นท่า Casting Attack) เพื่อทดสอบเสกวงเวทย์หัวกะโหลกสีเขียวใต้เท้าผู้เล่น + เสาแสงมรณะพุ่งโจมตีทันที!";
        }
        else
        {
            summary = "สร้าง 3D Pillar Mesh, Textures 5 ใบ (รวมวงเวทย์ 8 กะโหลก) และ Prefab ครบแล้ว!\n(คลิกเลือก Lord of the Death ใน Hierarchy แล้วกดเมนูนี้อีกครั้งเพื่อติดตั้งอัตโนมัติ)";
        }

        // Also wire directly onto Lord of the Death.prefab if it exists in the project
        const string lordPrefabPath = "Assets/Organ/Models/Prefab/Enemy/Boss/Lord Of Death/Lord of the Death.prefab";
        if (File.Exists(lordPrefabPath))
        {
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(lordPrefabPath);
            if (prefabRoot != null)
            {
                MMOLordOfDeathNecroPillarVFX prefabCtrl = prefabRoot.GetComponent<MMOLordOfDeathNecroPillarVFX>();
                if (prefabCtrl == null) prefabCtrl = prefabRoot.AddComponent<MMOLordOfDeathNecroPillarVFX>();
                prefabCtrl.necroSkullPillarPrefab = prefab;
                prefabCtrl.targetAnimator = prefabRoot.GetComponent<Animator>() ?? prefabRoot.GetComponentInChildren<Animator>();
                prefabCtrl.enableAutoAnimatorSync = true;
                prefabCtrl.enableScytheBladeTrail = true;
                prefabCtrl.chargeSyncRules = new List<MMOLordOfDeathNecroPillarVFX.ChargeAnimSyncRule>
                {
                    new MMOLordOfDeathNecroPillarVFX.ChargeAnimSyncRule
                    {
                        animatorStateName = "Casting Attack",
                        layerIndex = 0,
                        triggerNormalizedTime = 0.25f
                    }
                };
                PrefabUtility.SaveAsPrefabAsset(prefabRoot, lordPrefabPath);
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        Debug.Log($"[VFXLordOfDeathNecroPillarGenerator] Generated at '{RootDir}'. {summary}");
        EditorUtility.DisplayDialog(
            "Lord of the Death — Necro Skull Circle & Light Pillar VFX",
            $"สร้างเอฟเฟกต์วงเวทย์หัวกะโหลกสีเขียว + เสาแสงมรณะ 4 เลเยอร์สำเร็จ 100%!\n\nPrefab:\n{PrefabPath}\n\n{summary}",
            "ตกลง");
    }

    // =========================================================================
    // 4-LAYER NECROMANTIC SKULL CIRCLE & PILLAR PREFAB
    // =========================================================================

    private static GameObject BuildNecroSkullPillarPrefab(
        string prefabPath,
        Mesh pillarMesh,
        Material matSkullCircle,
        Material matPillarStreaks,
        Material matSoulSpark,
        Material matShockwaveRing,
        Material matCursedMist)
    {
        GameObject root = new GameObject("VFX_LordOfDeath_NecroSkullPillar");

        // ---------------------------------------------------------------------
        // LAYER 1: Anticipation / Green Skull Magic Circle (0.00s - 1.75s)
        // Horizontal Billboard, Size 4.6, Emerald HDR 4.2x, RotY = 75 deg/s, spikes at 0.35
        // ---------------------------------------------------------------------
        GameObject l1 = new GameObject("L1_Anticipation_GreenSkullCircle");
        l1.transform.SetParent(root.transform, false);
        l1.transform.localPosition = new Vector3(0f, 0.05f, 0f);
        ParticleSystem ps1 = l1.AddComponent<ParticleSystem>();
        var m1 = ps1.main;
        m1.duration = 1.80f;
        m1.loop = false;
        m1.startLifetime = 1.75f;
        m1.startSpeed = 0f;
        m1.startSize = 4.6f;
        m1.startColor = new Color(0.16f * 4.2f, 1f * 4.2f, 0.34f * 4.2f, 1f);
        m1.simulationSpace = ParticleSystemSimulationSpace.Local;
        m1.playOnAwake = true;

        var em1 = ps1.emission; em1.rateOverTime = 0f;
        em1.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
        var sh1 = ps1.shape; sh1.enabled = false;

        var rot1 = ps1.rotationOverLifetime;
        rot1.enabled = true; rot1.separateAxes = true;
        float rad75 = 75f * Mathf.Deg2Rad;
        rot1.y = rad75; rot1.z = rad75;

        var sz1 = ps1.sizeOverLifetime; sz1.enabled = true;
        sz1.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.25f),
            new Keyframe(0.14f, 0.96f),
            new Keyframe(0.35f, 1.12f), // Spikes right at pillar eruption (0.60s / 1.75s ~= 0.35)
            new Keyframe(0.85f, 1.05f),
            new Keyframe(1f, 0.90f)));

        var col1 = ps1.colorOverLifetime; col1.enabled = true;
        Gradient g1 = new Gradient();
        g1.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(0.18f, 0.92f, 0.35f), 0f),
                new GradientColorKey(new Color(0.75f, 1f, 0.80f), 0.35f), // Blinding bright flash at eruption!
                new GradientColorKey(new Color(0.10f, 0.85f, 0.28f), 0.72f),
                new GradientColorKey(new Color(0.04f, 0.42f, 0.14f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.92f, 0.10f),
                new GradientAlphaKey(1f, 0.35f),
                new GradientAlphaKey(0.85f, 0.78f),
                new GradientAlphaKey(0f, 1f)
            });
        col1.color = new ParticleSystem.MinMaxGradient(g1);

        var ren1 = ps1.GetComponent<ParticleSystemRenderer>();
        ren1.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        ren1.sharedMaterial = matSkullCircle;

        // ---------------------------------------------------------------------
        // LAYER 2A: Main Action / Outer Necro Light Pillar (0.60s - 1.65s)
        // Mesh, Size 1.55, Burst 1 @ 0.60s, RotY = 180 deg/s, HDR 4.2x, Separate Axes Size
        // ---------------------------------------------------------------------
        GameObject l2a = new GameObject("L2A_Main_OuterNecroPillar");
        l2a.transform.SetParent(root.transform, false);
        ParticleSystem ps2a = l2a.AddComponent<ParticleSystem>();
        var m2a = ps2a.main;
        m2a.duration = 1.70f;
        m2a.loop = false;
        m2a.startLifetime = 1.05f;
        m2a.startSpeed = 0f;
        m2a.startSize = 2.15f;
        m2a.startColor = new Color(0.12f * 5.8f, 1f * 5.8f, 0.30f * 5.8f, 1f);
        m2a.simulationSpace = ParticleSystemSimulationSpace.Local;
        m2a.playOnAwake = true;

        var em2a = ps2a.emission; em2a.rateOverTime = 0f;
        em2a.SetBursts(new[] { new ParticleSystem.Burst(0.60f, 1) });
        var sh2a = ps2a.shape; sh2a.enabled = false;

        var rot2a = ps2a.rotationOverLifetime;
        rot2a.enabled = true; rot2a.separateAxes = true;
        rot2a.y = 320f * Mathf.Deg2Rad;

        var sz2a = ps2a.sizeOverLifetime;
        sz2a.enabled = true; sz2a.separateAxes = true;
        AnimationCurve xzCurveOuter = new AnimationCurve(
            new Keyframe(0f, 0.25f),
            new Keyframe(0.06f, 1.42f),
            new Keyframe(0.65f, 1.05f),
            new Keyframe(1f, 0.08f));
        AnimationCurve yCurveOuter = new AnimationCurve(
            new Keyframe(0f, 0.02f),
            new Keyframe(0.05f, 1.55f),
            new Keyframe(1f, 1.85f));
        sz2a.x = new ParticleSystem.MinMaxCurve(1f, xzCurveOuter);
        sz2a.y = new ParticleSystem.MinMaxCurve(1f, yCurveOuter);
        sz2a.z = new ParticleSystem.MinMaxCurve(1f, xzCurveOuter);

        var col2a = ps2a.colorOverLifetime; col2a.enabled = true;
        Gradient g2a = new Gradient();
        g2a.SetKeys(
            new[] { new GradientColorKey(new Color(0.45f, 1f, 0.58f), 0f), new GradientColorKey(new Color(0.06f, 0.85f, 0.24f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.06f), new GradientAlphaKey(0.88f, 0.68f), new GradientAlphaKey(0f, 1f) });
        col2a.color = new ParticleSystem.MinMaxGradient(g2a);

        var ren2a = ps2a.GetComponent<ParticleSystemRenderer>();
        ren2a.renderMode = ParticleSystemRenderMode.Mesh;
        ren2a.mesh = pillarMesh;
        ren2a.alignment = ParticleSystemRenderSpace.Local;
        ren2a.sharedMaterial = matPillarStreaks;

        // ---------------------------------------------------------------------
        // LAYER 2B: Main Action / Violent Blinding Inner Core Pillar (0.60s - 1.65s)
        // ---------------------------------------------------------------------
        GameObject l2b = new GameObject("L2B_Main_InnerCorePillar");
        l2b.transform.SetParent(root.transform, false);
        ParticleSystem ps2b = l2b.AddComponent<ParticleSystem>();
        var m2b = ps2b.main;
        m2b.duration = 1.70f;
        m2b.loop = false;
        m2b.startLifetime = 1.05f;
        m2b.startSpeed = 0f;
        m2b.startSize = 1.22f;
        m2b.startColor = new Color(0.80f * 6.5f, 1f * 6.5f, 0.85f * 6.5f, 1f);
        m2b.simulationSpace = ParticleSystemSimulationSpace.Local;
        m2b.playOnAwake = true;

        var em2b = ps2b.emission; em2b.rateOverTime = 0f;
        em2b.SetBursts(new[] { new ParticleSystem.Burst(0.60f, 1) });
        var sh2b = ps2b.shape; sh2b.enabled = false;

        var rot2b = ps2b.rotationOverLifetime;
        rot2b.enabled = true; rot2b.separateAxes = true;
        rot2b.y = -420f * Mathf.Deg2Rad;

        var sz2b = ps2b.sizeOverLifetime;
        sz2b.enabled = true; sz2b.separateAxes = true;
        sz2b.x = new ParticleSystem.MinMaxCurve(1f, xzCurveOuter);
        sz2b.y = new ParticleSystem.MinMaxCurve(1f, yCurveOuter);
        sz2b.z = new ParticleSystem.MinMaxCurve(1f, xzCurveOuter);

        var col2b = ps2b.colorOverLifetime; col2b.enabled = true;
        Gradient g2b = new Gradient();
        g2b.SetKeys(
            new[] { new GradientColorKey(new Color(0.92f, 1f, 0.94f), 0f), new GradientColorKey(new Color(0.28f, 1f, 0.45f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.05f), new GradientAlphaKey(0.85f, 0.62f), new GradientAlphaKey(0f, 1f) });
        col2b.color = new ParticleSystem.MinMaxGradient(g2b);

        var ren2b = ps2b.GetComponent<ParticleSystemRenderer>();
        ren2b.renderMode = ParticleSystemRenderMode.Mesh;
        ren2b.mesh = pillarMesh;
        ren2b.alignment = ParticleSystemRenderSpace.Local;
        ren2b.sharedMaterial = matPillarStreaks;

        // ---------------------------------------------------------------------
        // LAYER 2C: Blinding Base Eruption Flash at 0.60s
        // ---------------------------------------------------------------------
        GameObject l2c = new GameObject("L2C_Main_EruptionCoreFlash");
        l2c.transform.SetParent(root.transform, false);
        l2c.transform.localPosition = new Vector3(0f, 0.85f, 0f);
        ParticleSystem ps2c = l2c.AddComponent<ParticleSystem>();
        var m2c = ps2c.main;
        m2c.duration = 1.0f; m2c.loop = false; m2c.startLifetime = 0.30f; m2c.startSpeed = 0f; m2c.startSize = 6.5f;
        m2c.startColor = new Color(0.65f * 6.0f, 1f * 6.0f, 0.72f * 6.0f, 1f);
        m2c.playOnAwake = true;
        var em2c = ps2c.emission; em2c.rateOverTime = 0f; em2c.SetBursts(new[] { new ParticleSystem.Burst(0.60f, 2) });
        var sh2c = ps2c.shape; sh2c.enabled = false;
        ps2c.GetComponent<ParticleSystemRenderer>().sharedMaterial = matSoulSpark;

        // ---------------------------------------------------------------------
        // LAYER 3: Secondary / Violent Spiraling Soul Wisps & Green Sparks (0.60s - 1.65s)
        // ---------------------------------------------------------------------
        GameObject l3 = new GameObject("L3_Secondary_SpiralingSoulWisps");
        l3.transform.SetParent(root.transform, false);
        l3.transform.localPosition = new Vector3(0f, 0.25f, 0f);
        ParticleSystem ps3 = l3.AddComponent<ParticleSystem>();
        var m3 = ps3.main;
        m3.duration = 1.75f;
        m3.loop = false;
        m3.startLifetime = new ParticleSystem.MinMaxCurve(0.50f, 0.85f);
        m3.startSpeed = 0f;
        m3.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.34f);
        m3.startColor = new Color(0.28f * 5.2f, 1f * 5.2f, 0.45f * 5.2f, 1f);
        m3.simulationSpace = ParticleSystemSimulationSpace.World;
        m3.playOnAwake = true;

        var em3 = ps3.emission; em3.rateOverTime = 0f;
        em3.SetBursts(new[] { new ParticleSystem.Burst(0.60f, 68) });

        var sh3 = ps3.shape;
        sh3.shapeType = ParticleSystemShapeType.Circle;
        sh3.radius = 1.45f;
        sh3.rotation = new Vector3(-90f, 0f, 0f);

        var vel3 = ps3.velocityOverLifetime;
        vel3.enabled = true;
        vel3.space = ParticleSystemSimulationSpace.Local;
        vel3.y = new ParticleSystem.MinMaxCurve(22f, 36f);
        vel3.orbitalY = 0f;

        var col3 = ps3.colorOverLifetime; col3.enabled = true;
        Gradient g3 = new Gradient();
        g3.SetKeys(
            new[] { new GradientColorKey(new Color(0.80f, 1f, 0.84f), 0f), new GradientColorKey(new Color(0.10f, 0.90f, 0.28f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0f, 1f) });
        col3.color = new ParticleSystem.MinMaxGradient(g3);

        var ren3 = ps3.GetComponent<ParticleSystemRenderer>();
        ren3.renderMode = ParticleSystemRenderMode.Stretch;
        ren3.velocityScale = 0.065f;
        ren3.lengthScale = 6.2f;
        ren3.sharedMaterial = matSoulSpark;

        // ---------------------------------------------------------------------
        // LAYER 4A: Impact / Ground Eruption Shockwave (Size 9.0, Burst 3 @ 0.60s)
        // ---------------------------------------------------------------------
        GameObject l4a = new GameObject("L4A_Impact_NecroShockwave");
        l4a.transform.SetParent(root.transform, false);
        l4a.transform.localPosition = new Vector3(0f, 0.08f, 0f);
        ParticleSystem ps4a = l4a.AddComponent<ParticleSystem>();
        var m4a = ps4a.main;
        m4a.duration = 1.25f;
        m4a.loop = false;
        m4a.startLifetime = 0.50f;
        m4a.startSpeed = 0f;
        m4a.startSize = 9.0f;
        m4a.startColor = new Color(0.12f * 4.8f, 1f * 4.8f, 0.30f * 4.8f, 1f);
        m4a.playOnAwake = true;

        var em4a = ps4a.emission; em4a.rateOverTime = 0f;
        em4a.SetBursts(new[]
        {
            new ParticleSystem.Burst(0.60f, 1),
            new ParticleSystem.Burst(0.65f, 1),
            new ParticleSystem.Burst(0.70f, 1)
        });
        var sh4a = ps4a.shape; sh4a.enabled = false;

        var sz4a = ps4a.sizeOverLifetime; sz4a.enabled = true;
        sz4a.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.15f),
            new Keyframe(0.38f, 0.92f),
            new Keyframe(1f, 1.48f)));

        var col4a = ps4a.colorOverLifetime; col4a.enabled = true;
        Gradient g4a = new Gradient();
        g4a.SetKeys(
            new[] { new GradientColorKey(new Color(0.55f, 1f, 0.65f), 0f), new GradientColorKey(new Color(0.05f, 0.58f, 0.18f), 1f) },
            new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.75f, 0.45f), new GradientAlphaKey(0f, 1f) });
        col4a.color = new ParticleSystem.MinMaxGradient(g4a);

        var ren4a = ps4a.GetComponent<ParticleSystemRenderer>();
        ren4a.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        ren4a.sharedMaterial = matShockwaveRing;

        // ---------------------------------------------------------------------
        // LAYER 4B: Residual / Cursed Green Mist (Billboard, Alpha Blend, Circle 1.65, Burst 16 @ 0.62s)
        // ---------------------------------------------------------------------
        GameObject l4b = new GameObject("L4B_Residual_CursedGreenMist");
        l4b.transform.SetParent(root.transform, false);
        l4b.transform.localPosition = new Vector3(0f, 0.30f, 0f);
        ParticleSystem ps4b = l4b.AddComponent<ParticleSystem>();
        var m4b = ps4b.main;
        m4b.duration = 2.0f;
        m4b.loop = false;
        m4b.startLifetime = new ParticleSystem.MinMaxCurve(0.95f, 1.35f);
        m4b.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.4f);
        m4b.startSize = new ParticleSystem.MinMaxCurve(1.5f, 2.9f);
        m4b.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m4b.gravityModifier = -0.14f;
        m4b.simulationSpace = ParticleSystemSimulationSpace.World;
        m4b.playOnAwake = true;

        var em4b = ps4b.emission; em4b.rateOverTime = 0f;
        em4b.SetBursts(new[] { new ParticleSystem.Burst(0.62f, 16) });

        var sh4b = ps4b.shape;
        sh4b.shapeType = ParticleSystemShapeType.Circle;
        sh4b.radius = 1.65f;
        sh4b.rotation = new Vector3(-90f, 0f, 0f);

        var col4b = ps4b.colorOverLifetime; col4b.enabled = true;
        Gradient g4b = new Gradient();
        g4b.SetKeys(
            new[] { new GradientColorKey(new Color(0.14f, 0.58f, 0.25f), 0f), new GradientColorKey(new Color(0.04f, 0.18f, 0.08f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.80f, 0.22f), new GradientAlphaKey(0f, 1f) });
        col4b.color = new ParticleSystem.MinMaxGradient(g4b);

        ps4b.GetComponent<ParticleSystemRenderer>().sharedMaterial = matCursedMist;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    // =========================================================================
    // PROCEDURAL 3D MESH & TEXTURES
    // =========================================================================

    private static Mesh CreateAndSaveNecroPillarMesh(string assetPath)
    {
        Mesh generated = MMOLordOfDeathNecroPillarVFX.CreateNecroLightPillar3DMesh("Mesh_NecroLightPillar3D", 36, 24.0f);
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
        if (existing != null)
        {
            existing.Clear();
            existing.vertices = generated.vertices;
            existing.uv = generated.uv;
            existing.colors = generated.colors;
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

    private static Texture2D CreateAndSavePillarStreaksTexture(string path)
    {
        const int sz = 256;
        Texture2D tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        Color[] px = new Color[sz * sz];
        for (int y = 0; y < sz; y++)
        {
            float v = (y + 0.5f) / sz;
            float vFade = Mathf.SmoothStep(0f, 0.16f, v) * Mathf.SmoothStep(1f, 0.82f, v);
            for (int x = 0; x < sz; x++)
            {
                float u = (x + 0.5f) / sz;
                float streak = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(u * Mathf.PI * 14f), 1.6f);
                float n = 0.55f + 0.45f * Mathf.PerlinNoise(u * 10f + 2f, v * 4f + 5f);
                float alpha = Mathf.Clamp01((0.28f + 0.72f * streak) * n * vFade);
                px[y * sz + x] = new Color(0.85f, 1f, 0.88f, alpha);
            }
        }
        tex.SetPixels(px); tex.Apply();
        return SavePngAndImport(tex, path, TextureWrapMode.Repeat);
    }

    private static Texture2D CreateAndSaveShockwaveRingTexture(string path)
    {
        const int sz = 256;
        Texture2D tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        Color[] px = new Color[sz * sz];
        for (int y = 0; y < sz; y++)
        {
            float dy = ((y + 0.5f) / sz - 0.5f) * 2f;
            for (int x = 0; x < sz; x++)
            {
                float dx = ((x + 0.5f) / sz - 0.5f) * 2f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float ring = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(r - 0.78f) / 0.12f), 2.1f);
                float inner = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(r - 0.58f) / 0.10f), 2.0f) * 0.55f;
                px[y * sz + x] = new Color(0.82f, 1f, 0.86f, Mathf.Clamp01(ring + inner) * (r <= 1f ? 1f : 0f));
            }
        }
        tex.SetPixels(px); tex.Apply();
        return SavePngAndImport(tex, path);
    }

    private static Texture2D CreateAndSaveSoulSparkTexture(string path)
    {
        const int sz = 128;
        Texture2D tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        Color[] px = new Color[sz * sz];
        for (int y = 0; y < sz; y++)
        {
            float dy = ((y + 0.5f) / sz - 0.5f) * 2f;
            for (int x = 0; x < sz; x++)
            {
                float dx = ((x + 0.5f) / sz - 0.5f) * 2f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                px[y * sz + x] = new Color(0.88f, 1f, 0.90f, Mathf.Pow(Mathf.Clamp01(1f - r), 2.4f));
            }
        }
        tex.SetPixels(px); tex.Apply();
        return SavePngAndImport(tex, path);
    }

    private static Texture2D CreateAndSaveCursedMistTexture(string path)
    {
        const int sz = 256;
        Texture2D tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        Color[] px = new Color[sz * sz];
        for (int y = 0; y < sz; y++)
        {
            float dy = ((y + 0.5f) / sz - 0.5f) * 2f;
            for (int x = 0; x < sz; x++)
            {
                float dx = ((x + 0.5f) / sz - 0.5f) * 2f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float mask = Mathf.Pow(Mathf.Clamp01(1f - r), 1.55f);
                float fbm = Mathf.PerlinNoise(x * 0.035f + 3f, y * 0.035f + 6f) * 0.65f +
                            Mathf.PerlinNoise(x * 0.09f + 1f, y * 0.09f + 8f) * 0.35f;
                px[y * sz + x] = new Color(0.85f, 1f, 0.88f, Mathf.Clamp01(mask * (0.45f + fbm * 0.85f)));
            }
        }
        tex.SetPixels(px); tex.Apply();
        return SavePngAndImport(tex, path);
    }

    private static Texture2D SavePngAndImport(Texture2D tex, string assetPath, TextureWrapMode wrapMode = TextureWrapMode.Clamp)
    {
        File.WriteAllBytes(assetPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        TextureImporter imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (imp != null) { imp.alphaIsTransparency = true; imp.wrapMode = wrapMode; imp.mipmapEnabled = true; imp.SaveAndReimport(); }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
    }

    // =========================================================================
    // URP MATERIALS & SCENE HELPERS
    // =========================================================================

    private static Material CreateOrUpdateParticleMaterial(string matPath, Texture2D mainTex, bool additive, Color baseColor)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit") ?? Shader.Find("Sprites/Default");
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, matPath); }
        else mat.shader = shader;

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

    private static GameObject FindLordOfDeathInScene(GameObject currentSelection)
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
            if (goName.Contains("lord") || goName.Contains("necromancer") || ctrlName == "lord")
                return a.gameObject;
        }
        return null;
    }

    private static void EnsureDirectories()
    {
        string[] dirs = { RootDir, TexDir, MatDir, MeshDir };
        for (int i = 0; i < dirs.Length; i++)
            if (!Directory.Exists(dirs[i])) Directory.CreateDirectory(dirs[i]);
    }
}
#endif
