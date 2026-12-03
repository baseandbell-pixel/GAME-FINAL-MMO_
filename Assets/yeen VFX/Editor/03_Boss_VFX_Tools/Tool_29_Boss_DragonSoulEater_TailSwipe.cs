#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// One-Click AAA VFX Generator for DragonSoulEater:
/// Celestial Rose-Quartz &amp; Copper-Gold Tail Swipe VFX (4 Layers) synced to "Tail Attack"
/// Menu: VFX Mentor/29. สร้างเอฟเฟกต์สะบัดหางสวย 4 เลเยอร์ (DragonSoulEater - Tail Attack)
/// </summary>
public static class VFXDragonSoulEaterTailGenerator
{
    private const string RootDir = "Assets/yeen VFX/03_VFX_Prefabs_And_Assets/Generated_VFX/VFX_SoulEaterTailSwipe";
    private const string TexDir = RootDir + "/Textures";
    private const string MatDir = RootDir + "/Materials";
    private const string MeshDir = RootDir + "/Meshes";
    private const string WavePrefabPath = RootDir + "/VFX_SoulEater_TailSwipeWave.prefab";

    [MenuItem("VFX Mentor/29. สร้างเอฟเฟกต์สะบัดหางสวย 4 เลเยอร์ (DragonSoulEater - Tail Attack)")]
    public static void GenerateSoulEaterTailSwipeVFX()
    {
        EnsureDirectories();

        // 1. Procedural Textures (4 files)
        Texture2D texMultiRibbon = CreateAndSaveTailSlashMultiRibbonTexture(TexDir + "/T_TailSlashMultiRibbon.png");
        Texture2D texChargeVortex = CreateAndSaveTailChargeVortexTexture(TexDir + "/T_TailChargeVortex.png");
        Texture2D texCosmicSpark = CreateAndSaveTailCosmicSparkTexture(TexDir + "/T_TailCosmicSpark.png");
        Texture2D texShimmerMist = CreateAndSaveTailShimmerMistTexture(TexDir + "/T_TailShimmerMist.png");

        // 2. Procedural 3D Meshes (44-seg 165-deg Crescent Arc + Hex Crystal)
        Mesh tailArcMesh = CreateAndSaveTailSlashArcMesh(MeshDir + "/Mesh_SoulEaterTailSlashArc.asset");
        Mesh crystalMesh = CreateAndSaveTailCrystalMesh(MeshDir + "/Mesh_SoulEaterTailCrystal.asset");

        // 3. Unity 6 URP Materials (Additive HDR Cull=Off, Alpha Blend, URP Lit + Emission)
        Material matMultiRibbon = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_TailSwipe_MultiRibbonHDR.mat", texMultiRibbon, true, Color.white);
        Material matChargeVortex = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_TailSwipe_ChargeVortexHDR.mat", texChargeVortex, true, Color.white);
        Material matCosmicSpark = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_TailSwipe_CosmicSparkHDR.mat", texCosmicSpark, true, Color.white);
        Material matShimmerMist = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_TailSwipe_ShimmerMistAlpha.mat", texShimmerMist, false, new Color(1f, 0.66f, 0.78f, 0.78f));
        Material matCrystal3D = CreateOrUpdateCrystalLitMaterial(
            MatDir + "/MAT_TailSwipe_RoseQuartzCrystal3D.mat");

        // 4. Build Tail Swipe Wave Prefab (Layers 2B, 3A, 3B, 4A, 4B)
        GameObject wavePrefab = BuildTailSwipeWavePrefab(
            WavePrefabPath, tailArcMesh, crystalMesh,
            matMultiRibbon, matCosmicSpark, matCrystal3D, matChargeVortex, matShimmerMist);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 5. Auto-find DragonSoulEater in scene and install all components + Layer 1 & Layer 2A mounted on tail tip
        GameObject targetDragon = FindDragonSoulEaterInScene(Selection.activeGameObject);
        string summary;
        if (targetDragon != null && targetDragon.scene.IsValid())
        {
            CleanupOldTailSetup(targetDragon);

            MMODragonSoulEaterTailVFX controller = Undo.AddComponent<MMODragonSoulEaterTailVFX>(targetDragon);
            Undo.RecordObject(controller, "Wire DragonSoulEater Celestial Tail Swipe VFX");

            controller.targetAnimator = targetDragon.GetComponent<Animator>() ?? targetDragon.GetComponentInChildren<Animator>();
            controller.tailSwipeWavePrefab = wavePrefab;
            controller.tailSyncRules = new List<MMODragonSoulEaterTailVFX.TailSwipeSyncRule>
            {
                new MMODragonSoulEaterTailVFX.TailSwipeSyncRule
                {
                    animatorStateName = "Tail Attack",
                    layerIndex = 0,
                    chargeNormalizedTime = 0.12f,
                    slashNormalizedTime = 0.38f
                },
                new MMODragonSoulEaterTailVFX.TailSwipeSyncRule
                {
                    animatorStateName = "TailAttack",
                    layerIndex = 0,
                    chargeNormalizedTime = 0.12f,
                    slashNormalizedTime = 0.38f
                }
            };

            controller.AutoFindSoulEaterTailBones();
            controller.tailTipChargeVortex = BuildMountedLayer1TailCharge(targetDragon.transform, matChargeVortex);
            controller.liveTailTipRibbon = BuildMountedLayer2ALiveRibbon(targetDragon.transform, matMultiRibbon);

            EditorUtility.SetDirty(controller);
            string tipName = controller.tailTipBone != null ? controller.tailTipBone.name : "Root";
            string midName = controller.tailMidBone != null ? controller.tailMidBone.name : "Root";
            summary = $"ติดตั้งบน '{targetDragon.name}' สำเร็จ 100%!\nกระดูกปลายหาง: '{tipName}' | กลางหาง: '{midName}'\nซิงก์ท่า: Tail Attack (ชาร์จ 0.12 -> สะบัด 0.38)\n\nกด Play แล้วกดปุ่ม B เพื่อทดสอบทันที!";
        }
        else
        {
            summary = "สร้าง 3D Meshes, Textures 4 ใบ, Materials และ Prefab ครบแล้ว!\n(คลิกเลือก DragonSoulEater ใน Hierarchy แล้วกดเมนูนี้อีกครั้งเพื่อติดตั้งอัตโนมัติ)";
        }

        Debug.Log($"[VFXDragonSoulEaterTailGenerator] Generated at '{RootDir}'. {summary}");
        EditorUtility.DisplayDialog(
            "DragonSoulEater — Celestial Tail Swipe VFX (4 Layers)",
            $"สร้างเอฟเฟกต์สะบัดหางสายลมคริสตัล 4 เลเยอร์สำเร็จ 100%!\n\nPrefab:\n{WavePrefabPath}\n\n{summary}",
            "ตกลง");
    }

    // =========================================================================
    // MOUNTED TAIL-TIP LAYERS (LAYER 1 & LAYER 2A)
    // =========================================================================

    private static ParticleSystem BuildMountedLayer1TailCharge(Transform parent, Material matChargeVortex)
    {
        GameObject go = new GameObject("L1_Anticipation_TailTipCharge");
        Undo.RegisterCreatedObjectUndo(go, "Create L1 Tail Tip Charge");
        go.transform.SetParent(parent, false);

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.duration = 0.42f;
        main.loop = false;
        main.startLifetime = 0.42f;
        main.startSpeed = 0f;
        main.startSize = 1.65f;
        main.startColor = new Color(1f * 4.0f, 0.40f * 4.0f, 0.78f * 4.0f, 1f);
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.playOnAwake = false;

        var em = ps.emission;
        em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, 2) });

        var sh = ps.shape;
        sh.enabled = false;

        var rot = ps.rotationOverLifetime;
        rot.enabled = true;
        rot.z = 320f * Mathf.Deg2Rad;

        var sz = ps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.35f),
            new Keyframe(0.45f, 1.10f),
            new Keyframe(1f, 0.15f)));

        var col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.78f, 0.92f), 0f), new GradientColorKey(new Color(1f, 0.22f, 0.65f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(g);

        var ren = ps.GetComponent<ParticleSystemRenderer>();
        ren.renderMode = ParticleSystemRenderMode.Billboard;
        ren.sharedMaterial = matChargeVortex;

        return ps;
    }

    private static TrailRenderer BuildMountedLayer2ALiveRibbon(Transform parent, Material matMultiRibbon)
    {
        GameObject go = new GameObject("L2A_Main_LiveTailTipRibbon");
        Undo.RegisterCreatedObjectUndo(go, "Create L2A Live Tail Tip Ribbon");
        go.transform.SetParent(parent, false);

        TrailRenderer tr = go.AddComponent<TrailRenderer>();
        tr.time = 0.28f;
        tr.minVertexDistance = 0.08f;
        tr.emitting = false;
        tr.widthCurve = new AnimationCurve(
            new Keyframe(0f, 0.85f),
            new Keyframe(0.50f, 0.35f),
            new Keyframe(1f, 0f));

        Gradient g = new Gradient();
        g.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1f, 0.90f, 0.94f), 0f),   // Rose-gold white
                new GradientColorKey(new Color(1f, 0.36f, 0.74f), 0.45f), // Crystal pink
                new GradientColorKey(new Color(0.86f, 0.44f, 0.18f), 1f)  // Metallic copper
            },
            new[]
            {
                new GradientAlphaKey(1f, 0f),
                new GradientAlphaKey(0.82f, 0.55f),
                new GradientAlphaKey(0f, 1f)
            });
        tr.colorGradient = g;
        tr.sharedMaterial = matMultiRibbon;

        return tr;
    }

    // =========================================================================
    // TAIL SWIPE WAVE PREFAB (LAYERS 2B, 3A, 3B, 4A, 4B)
    // =========================================================================

    private static GameObject BuildTailSwipeWavePrefab(
        string prefabPath,
        Mesh tailArcMesh,
        Mesh crystalMesh,
        Material matMultiRibbon,
        Material matCosmicSpark,
        Material matCrystal3D,
        Material matChargeVortex,
        Material matShimmerMist)
    {
        GameObject root = new GameObject("VFX_SoulEater_TailSwipeWave");

        // Layer 2B: 3D Curved Crescent Tail Slash Arc (Size 2.35, RotY 420 deg/s, Burst 2 @ 0.00s & 0.04s)
        GameObject l2b = new GameObject("L2B_Main_3DTailSlashArc");
        l2b.transform.SetParent(root.transform, false);
        l2b.transform.localPosition = new Vector3(0f, 0.85f, 0f);
        ParticleSystem ps2b = l2b.AddComponent<ParticleSystem>();
        var m2b = ps2b.main;
        m2b.duration = 0.50f;
        m2b.loop = false;
        m2b.startLifetime = 0.36f;
        m2b.startSpeed = 0f;
        m2b.startSize = 2.35f;
        m2b.startColor = new Color(1f * 4.2f, 0.44f * 4.2f, 0.80f * 4.2f, 1f);
        m2b.simulationSpace = ParticleSystemSimulationSpace.Local;
        m2b.playOnAwake = true;

        var em2b = ps2b.emission;
        em2b.rateOverTime = 0f;
        em2b.SetBursts(new[]
        {
            new ParticleSystem.Burst(0.00f, 1),
            new ParticleSystem.Burst(0.04f, 1)
        });

        var sh2b = ps2b.shape; sh2b.enabled = false;
        var rot2b = ps2b.rotationOverLifetime;
        rot2b.enabled = true; rot2b.separateAxes = true;
        rot2b.y = 420f * Mathf.Deg2Rad;

        var col2b = ps2b.colorOverLifetime; col2b.enabled = true;
        Gradient g2b = new Gradient();
        g2b.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1f, 0.90f, 0.94f), 0f),
                new GradientColorKey(new Color(1f, 0.34f, 0.74f), 0.48f),
                new GradientColorKey(new Color(0.90f, 0.46f, 0.18f), 1f)
            },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.14f), new GradientAlphaKey(0f, 1f) });
        col2b.color = new ParticleSystem.MinMaxGradient(g2b);

        var ren2b = ps2b.GetComponent<ParticleSystemRenderer>();
        ren2b.renderMode = ParticleSystemRenderMode.Mesh;
        ren2b.mesh = tailArcMesh;
        ren2b.alignment = ParticleSystemRenderSpace.Local;
        ren2b.sharedMaterial = matMultiRibbon;

        // Layer 3A: Cosmic Rose-Gold Sparks (Stretched Billboard, Circle Radius 2.6, Arc 165, Vel 0.055, Len 4.2, Burst 38)
        GameObject l3a = new GameObject("L3A_Secondary_CosmicSparks");
        l3a.transform.SetParent(root.transform, false);
        l3a.transform.localPosition = new Vector3(0f, 0.55f, 0f);
        ParticleSystem ps3a = l3a.AddComponent<ParticleSystem>();
        var m3a = ps3a.main;
        m3a.duration = 0.85f;
        m3a.loop = false;
        m3a.startLifetime = new ParticleSystem.MinMaxCurve(0.38f, 0.78f);
        m3a.startSpeed = new ParticleSystem.MinMaxCurve(6.5f, 13.5f);
        m3a.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.28f);
        m3a.startColor = new Color(1f * 4.4f, 0.72f * 4.4f, 0.82f * 4.4f, 1f);
        m3a.gravityModifier = 0.45f;
        m3a.simulationSpace = ParticleSystemSimulationSpace.World;
        m3a.playOnAwake = true;

        var em3a = ps3a.emission; em3a.rateOverTime = 0f;
        em3a.SetBursts(new[] { new ParticleSystem.Burst(0.01f, 38) });

        var sh3a = ps3a.shape;
        sh3a.shapeType = ParticleSystemShapeType.Circle;
        sh3a.radius = 2.6f;
        sh3a.arc = 165f;
        sh3a.rotation = new Vector3(-90f, -82.5f, 0f);

        var ren3a = ps3a.GetComponent<ParticleSystemRenderer>();
        ren3a.renderMode = ParticleSystemRenderMode.Stretch;
        ren3a.velocityScale = 0.055f;
        ren3a.lengthScale = 4.2f;
        ren3a.sharedMaterial = matCosmicSpark;

        // Layer 3B: Bouncing 3D Ground Rocks (Mesh, World, Gravity 2.1, Burst 18, Collision3D Bounce 0.55 / Dampen 0.22)
        GameObject l3b = new GameObject("L3B_Secondary_BouncingGroundRocks");
        l3b.transform.SetParent(root.transform, false);
        l3b.transform.localPosition = new Vector3(0f, 0.25f, 0f);
        ParticleSystem ps3b = l3b.AddComponent<ParticleSystem>();
        var m3b = ps3b.main;
        m3b.duration = 1.9f;
        m3b.loop = false;
        m3b.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 1.85f);
        m3b.startSpeed = new ParticleSystem.MinMaxCurve(6.0f, 12.2f);
        m3b.startSize = new ParticleSystem.MinMaxCurve(0.24f, 0.56f);
        m3b.startRotation3D = true;
        m3b.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m3b.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m3b.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m3b.gravityModifier = 2.1f;
        m3b.simulationSpace = ParticleSystemSimulationSpace.World;
        m3b.playOnAwake = true;

        var em3b = ps3b.emission; em3b.rateOverTime = 0f;
        em3b.SetBursts(new[] { new ParticleSystem.Burst(0.02f, 18) });

        var sh3b = ps3b.shape;
        sh3b.shapeType = ParticleSystemShapeType.Cone;
        sh3b.angle = 52f;
        sh3b.radius = 1.4f;
        sh3b.rotation = new Vector3(-90f, 0f, 0f);

        var col3b = ps3b.collision;
        col3b.enabled = true;
        col3b.type = ParticleSystemCollisionType.World;
        col3b.mode = ParticleSystemCollisionMode.Collision3D;
        col3b.bounce = 0.55f;
        col3b.dampen = 0.22f;
        col3b.radiusScale = 0.85f;
        col3b.collidesWith = ~(1 << 2);

        var rot3b = ps3b.rotationOverLifetime;
        rot3b.enabled = true; rot3b.separateAxes = true;
        rot3b.x = new ParticleSystem.MinMaxCurve(-6.5f, 6.5f);
        rot3b.y = new ParticleSystem.MinMaxCurve(-6.5f, 6.5f);
        rot3b.z = new ParticleSystem.MinMaxCurve(-6.5f, 6.5f);

        var sz3b = ps3b.sizeOverLifetime; sz3b.enabled = true;
        sz3b.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.78f, 1f), new Keyframe(1f, 0f)));

        var ren3b = ps3b.GetComponent<ParticleSystemRenderer>();
        ren3b.renderMode = ParticleSystemRenderMode.Mesh;
        ren3b.mesh = crystalMesh;
        ren3b.sharedMaterial = matCrystal3D;
        ren3b.shadowCastingMode = ShadowCastingMode.On;

        // Layer 4A: Ground Sweep Shockwave (Horizontal Billboard, Copper-Gold, Start Size 6.2)
        GameObject l4a = new GameObject("L4A_Impact_GroundSweepWave");
        l4a.transform.SetParent(root.transform, false);
        l4a.transform.localPosition = new Vector3(0f, 0.08f, 0f);
        ParticleSystem ps4a = l4a.AddComponent<ParticleSystem>();
        var m4a = ps4a.main;
        m4a.duration = 0.55f;
        m4a.loop = false;
        m4a.startLifetime = 0.45f;
        m4a.startSpeed = 0f;
        m4a.startSize = 6.2f;
        m4a.startColor = new Color(1f * 4.0f, 0.56f * 4.0f, 0.24f * 4.0f, 1f);
        m4a.playOnAwake = true;
        var em4a = ps4a.emission; em4a.rateOverTime = 0f; em4a.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
        var sh4a = ps4a.shape; sh4a.enabled = false;
        var sz4a = ps4a.sizeOverLifetime; sz4a.enabled = true;
        sz4a.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.15f), new Keyframe(0.38f, 0.92f), new Keyframe(1f, 1.45f)));
        var col4a = ps4a.colorOverLifetime; col4a.enabled = true;
        Gradient g4a = new Gradient();
        g4a.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.85f, 0.65f), 0f), new GradientColorKey(new Color(0.88f, 0.36f, 0.14f), 1f) },
            new[] { new GradientAlphaKey(0.92f, 0f), new GradientAlphaKey(0.70f, 0.45f), new GradientAlphaKey(0f, 1f) });
        col4a.color = new ParticleSystem.MinMaxGradient(g4a);
        var ren4a = ps4a.GetComponent<ParticleSystemRenderer>();
        ren4a.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        ren4a.sharedMaterial = matChargeVortex;

        // Layer 4B: Residual Rose Shimmer Mist (Billboard, Alpha Blend, Circle Radius 2.4, Burst 20)
        GameObject l4b = new GameObject("L4B_Residual_RoseShimmerMist");
        l4b.transform.SetParent(root.transform, false);
        l4b.transform.localPosition = new Vector3(0f, 0.30f, 0f);
        ParticleSystem ps4b = l4b.AddComponent<ParticleSystem>();
        var m4b = ps4b.main;
        m4b.duration = 1.5f;
        m4b.loop = false;
        m4b.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.45f);
        m4b.startSpeed = new ParticleSystem.MinMaxCurve(1.6f, 3.8f);
        m4b.startSize = new ParticleSystem.MinMaxCurve(1.3f, 2.5f);
        m4b.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m4b.gravityModifier = -0.10f;
        m4b.simulationSpace = ParticleSystemSimulationSpace.World;
        m4b.playOnAwake = true;
        var em4b = ps4b.emission; em4b.rateOverTime = 0f; em4b.SetBursts(new[] { new ParticleSystem.Burst(0.03f, 20) });
        var sh4b = ps4b.shape; sh4b.shapeType = ParticleSystemShapeType.Circle; sh4b.radius = 2.4f; sh4b.rotation = new Vector3(-90f, 0f, 0f);
        var col4b = ps4b.colorOverLifetime; col4b.enabled = true;
        Gradient g4b = new Gradient();
        g4b.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.65f, 0.84f), 0f), new GradientColorKey(new Color(0.82f, 0.45f, 0.28f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.72f, 0.20f), new GradientAlphaKey(0f, 1f) });
        col4b.color = new ParticleSystem.MinMaxGradient(g4b);
        ps4b.GetComponent<ParticleSystemRenderer>().sharedMaterial = matShimmerMist;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    // =========================================================================
    // PROCEDURAL 3D MESHES & 4 TEXTURES
    // =========================================================================

    private static Mesh CreateAndSaveTailSlashArcMesh(string assetPath)
    {
        Mesh generated = MMODragonSoulEaterTailVFX.CreateTailSlashArcMesh("Mesh_SoulEaterTailSlashArc", 44, 165f);
        return SaveOrUpdateMeshAsset(generated, assetPath);
    }

    private static Mesh CreateAndSaveTailCrystalMesh(string assetPath)
    {
        Mesh generated = MMODragonSoulEaterTailVFX.CreateTailCrystalMesh("Mesh_SoulEaterTailCrystal");
        return SaveOrUpdateMeshAsset(generated, assetPath);
    }

    private static Mesh SaveOrUpdateMeshAsset(Mesh generated, string assetPath)
    {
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

    private static Texture2D CreateAndSaveTailSlashMultiRibbonTexture(string path)
    {
        const int w = 512, h = 256;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        Color[] px = new Color[w * h];

        float[] bandCenters = { 0.28f, 0.54f, 0.78f };
        float[] bandWidths = { 0.08f, 0.12f, 0.09f };

        for (int y = 0; y < h; y++)
        {
            float v = (y + 0.5f) / h;
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w;
                float uFade = Mathf.SmoothStep(0f, 0.14f, u) * Mathf.SmoothStep(1f, 0.84f, u);
                float waveShift = 0.04f * Mathf.Sin(u * 12f);

                float best = 0f;
                for (int b = 0; b < 3; b++)
                {
                    float d = Mathf.Abs(v - (bandCenters[b] + waveShift * (b - 1)));
                    float ribbon = Mathf.Pow(Mathf.Clamp01(1f - d / bandWidths[b]), 1.9f);
                    if (ribbon > best) best = ribbon;
                }

                float n = 0.78f + 0.22f * Mathf.PerlinNoise(u * 14f, v * 8f);
                px[y * w + x] = new Color(1f, 0.92f, 0.96f, Mathf.Clamp01(best * uFade * n));
            }
        }

        tex.SetPixels(px); tex.Apply();
        return SavePngAndImport(tex, path);
    }

    private static Texture2D CreateAndSaveTailChargeVortexTexture(string path)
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
                float a = Mathf.Atan2(dy, dx);
                float spiral = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(a * 3f + r * 10f), 1.6f);
                float ring = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(r - 0.74f) / 0.14f), 1.9f);
                float mask = Mathf.Pow(Mathf.Clamp01(1f - r), 1.3f);
                px[y * sz + x] = new Color(1f, 0.92f, 0.96f, Mathf.Clamp01((ring + mask * spiral * 0.85f)) * (r <= 1f ? 1f : 0f));
            }
        }
        tex.SetPixels(px); tex.Apply();
        return SavePngAndImport(tex, path);
    }

    private static Texture2D CreateAndSaveTailCosmicSparkTexture(string path)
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
                float core = Mathf.Pow(Mathf.Clamp01(1f - r), 2.5f);
                float star = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(dx * 5f)), 2f) * Mathf.Clamp01(1f - r) +
                             Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(dy * 5f)), 2f) * Mathf.Clamp01(1f - r);
                px[y * sz + x] = new Color(1f, 0.96f, 0.98f, Mathf.Clamp01(core + star * 0.45f));
            }
        }
        tex.SetPixels(px); tex.Apply();
        return SavePngAndImport(tex, path);
    }

    private static Texture2D CreateAndSaveTailShimmerMistTexture(string path)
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
                float fbm = Mathf.PerlinNoise(x * 0.035f + 2f, y * 0.035f + 5f) * 0.65f +
                            Mathf.PerlinNoise(x * 0.09f + 8f, y * 0.09f + 1f) * 0.35f;
                px[y * sz + x] = new Color(1f, 0.94f, 0.96f, Mathf.Clamp01(mask * (0.45f + fbm * 0.85f)));
            }
        }
        tex.SetPixels(px); tex.Apply();
        return SavePngAndImport(tex, path);
    }

    private static Texture2D SavePngAndImport(Texture2D tex, string assetPath)
    {
        File.WriteAllBytes(assetPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        TextureImporter imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (imp != null) { imp.alphaIsTransparency = true; imp.wrapMode = TextureWrapMode.Clamp; imp.mipmapEnabled = true; imp.SaveAndReimport(); }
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

    private static Material CreateOrUpdateCrystalLitMaterial(string matPath)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, matPath); }
        else mat.shader = shader;

        // Natural dark volcanic/earth stone material (no crystal pink glow)
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.36f, 0.30f, 0.25f, 1f));
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", new Color(0.36f, 0.30f, 0.25f, 1f));
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.14f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.05f);
        mat.DisableKeyword("_EMISSION");
        if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", Color.black);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static GameObject FindDragonSoulEaterInScene(GameObject currentSelection)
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
            if (ctrlName.Contains("souleater") || goName.Contains("souleater"))
                return a.gameObject;
        }
        return null;
    }

    private static void CleanupOldTailSetup(GameObject target)
    {
        MMODragonSoulEaterTailVFX[] old = target.GetComponents<MMODragonSoulEaterTailVFX>();
        for (int i = 0; i < old.Length; i++)
            Undo.DestroyObjectImmediate(old[i]);

        Transform oldL1 = target.transform.Find("L1_Anticipation_TailTipCharge");
        if (oldL1 != null) Undo.DestroyObjectImmediate(oldL1.gameObject);

        Transform oldL2A = target.transform.Find("L2A_Main_LiveTailTipRibbon");
        if (oldL2A != null) Undo.DestroyObjectImmediate(oldL2A.gameObject);
    }

    private static void EnsureDirectories()
    {
        string[] dirs = { RootDir, TexDir, MatDir, MeshDir };
        for (int i = 0; i < dirs.Length; i++)
            if (!Directory.Exists(dirs[i])) Directory.CreateDirectory(dirs[i]);
    }
}
#endif
