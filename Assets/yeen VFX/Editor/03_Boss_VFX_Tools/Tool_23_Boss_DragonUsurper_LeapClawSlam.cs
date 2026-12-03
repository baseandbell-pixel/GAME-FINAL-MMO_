#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// One-Click AAA VFX Generator for Dragon Usurper Red:
/// System 1 — Leap Claw Slam &amp; Bouncing 3D Ground Rocks (4 Layers)
/// Menu: VFX Mentor/23. สร้างเอฟเฟกต์กระโดดข่วนกระแทกพื้น + หินกระเด้ง 4 เลเยอร์ (Leap Claw Rock Slam)
/// </summary>
public static class VFXLeapClawRockGenerator
{
    private const string RootDir = "Assets/yeen VFX/03_VFX_Prefabs_And_Assets/DragonLeapClawRock";
    private const string TexDir = RootDir + "/Textures";
    private const string MatDir = RootDir + "/Materials";
    private const string MeshDir = RootDir + "/Meshes";
    private const string PrefabDir = RootDir + "/Prefabs";

    [MenuItem("VFX Mentor/23. สร้างเอฟเฟกต์กระโดดข่วนกระแทกพื้น + หินกระเด้ง 4 เลเยอร์ (Leap Claw Rock Slam)")]
    public static void GenerateLeapClawRockSlamVFX()
    {
        EnsureDirectories();

        // 1. Procedural Textures
        Texture2D texWindStreak = CreateAndSaveWindStreakTexture(TexDir + "/TEX_Dragon_LeapWindStreak.png");
        Texture2D texClawSlash = CreateAndSaveThreeClawSlashTexture(TexDir + "/TEX_Dragon_3ClawSlash.png");
        Texture2D texRockAlbedo = CreateAndSaveJaggedRockTexture(TexDir + "/TEX_Dragon_JaggedRockAlbedo.png");
        Texture2D texShockwave = CreateAndSaveShockwaveRingTexture(TexDir + "/TEX_Dragon_ShockwaveRing.png");
        Texture2D texDustCloud = CreateAndSaveDustCloudTexture(TexDir + "/TEX_Dragon_DustCloud.png");

        // 2. Procedural 3D Meshes
        Mesh rockMesh = CreateAndSaveJaggedGroundRockMesh(MeshDir + "/Mesh_JaggedGroundRock.asset");
        Mesh quadMesh = CreateAndSaveUnitQuadMesh(MeshDir + "/Mesh_DragonClawQuad.asset");

        // 3. URP Materials
        Material matLeapWind = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Dragon_LeapCrimsonWind.mat", texWindStreak, true, new Color(1f, 0.35f, 0.15f, 1f));
        Material matClawSlash = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Dragon_3ClawSlash.mat", texClawSlash, true, new Color(1f, 0.48f, 0.18f, 1f));
        Material matRock3D = CreateOrUpdateLitRockMaterial(
            MatDir + "/MAT_Dragon_JaggedGroundRock.mat", texRockAlbedo);
        Material matShockwave = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Dragon_ShockwaveRing.mat", texShockwave, true, new Color(1f, 0.65f, 0.22f, 1f));
        Material matDustCloud = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Dragon_DustCloud.mat", texDustCloud, false, new Color(0.55f, 0.48f, 0.42f, 0.85f));

        // 4. Build Prefabs
        GameObject leapWindPrefab = BuildLeapWindTrailPrefab(
            PrefabDir + "/VFX_Dragon_LeapWindTrail.prefab", matLeapWind);
        GameObject impactPrefab = BuildClawRockSlamImpactPrefab(
            PrefabDir + "/VFX_Dragon_ClawRockSlamImpact.prefab",
            quadMesh, rockMesh, matClawSlash, matRock3D, matShockwave, matDustCloud);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 5. Auto-install on selected Dragon Usurper Red (or auto-find Dragon in active scene)
        GameObject selected = FindTargetDragonInScene(Selection.activeGameObject);
        string installSummary;
        if (selected != null && selected.scene.IsValid())
        {
            MMOLeapClawRockSlamVFX controller = selected.GetComponent<MMOLeapClawRockSlamVFX>();
            if (controller == null)
                controller = Undo.AddComponent<MMOLeapClawRockSlamVFX>(selected);

            Undo.RecordObject(controller, "Wire Dragon Leap Claw Rock Slam VFX");
            controller.leapWindTrailPrefab = leapWindPrefab;
            controller.clawRockSlamImpactPrefab = impactPrefab;
            controller.targetAnimator = selected.GetComponent<Animator>() ?? selected.GetComponentInChildren<Animator>();
            controller.autoSyncRules = new System.Collections.Generic.List<MMOLeapClawRockSlamVFX.AutoAnimSyncRule>
            {
                new MMOLeapClawRockSlamVFX.AutoAnimSyncRule
                {
                    stateName = "Claw Attack",
                    layerIndex = 0,
                    triggerNormalizedTime = 0.42f,
                    action = MMOLeapClawRockSlamVFX.LeapClawSyncAction.TriggerClawSlamImpact
                }
            };

            Transform pivot = selected.transform.Find("Pivot_LeapCrimsonWind");
            if (pivot == null)
            {
                GameObject pivotGo = new GameObject("Pivot_LeapCrimsonWind");
                Undo.RegisterCreatedObjectUndo(pivotGo, "Create Leap Wind Pivot");
                pivotGo.transform.SetParent(selected.transform, false);
                pivotGo.transform.localPosition = new Vector3(0f, 1.8f, 0.2f);
                pivot = pivotGo.transform;
            }
            controller.leapWindPivot = pivot;

            EditorUtility.SetDirty(controller);
            installSummary = $"ติดตั้งและเชื่อม Prefab บน '{selected.name}' เรียบร้อยแล้ว!\nกด Play แล้วกดปุ่ม K เพื่อทดสอบทันที";
        }
        else
        {
            installSummary = "สร้าง Prefabs และ Assets ครบแล้ว!\n(หากต้องการติดตั้งอัตโนมัติ ให้คลิกเลือก Dragon Usurper Red ใน Hierarchy แล้วกดเมนูนี้อีกครั้ง)";
        }

        Debug.Log($"[VFXLeapClawRockGenerator] Generated all 4-layer assets at '{RootDir}'. {installSummary}");
        EditorUtility.DisplayDialog(
            "Dragon Leap Claw Rock Slam VFX (4 Layers)",
            $"สร้างระบบเอฟเฟกต์กระโดดข่วน + หินกระเด้ง 3 มิติ สำเร็จ 100%!\n\nโฟลเดอร์ไฟล์:\n{RootDir}\n\n{installSummary}",
            "ตกลง");
    }

    // =========================================================================
    // PREFAB BUILDERS
    // =========================================================================

    private static GameObject BuildLeapWindTrailPrefab(string prefabPath, Material matLeapWind)
    {
        GameObject root = new GameObject("VFX_Dragon_LeapWindTrail");

        // Layer 1: Anticipation / Leap Crimson Wind Trail
        GameObject l1Obj = new GameObject("L1_Anticipation_LeapCrimsonWind");
        l1Obj.transform.SetParent(root.transform, false);

        ParticleSystem ps = l1Obj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.duration = 1.2f;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.20f, 0.34f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(8f, 14f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.42f);
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(1f * 4.4f, 0.16f * 4.4f, 0.06f * 4.4f, 1f),
            new Color(1f * 4.4f, 0.42f * 4.4f, 0.08f * 4.4f, 1f));
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 180;
        main.playOnAwake = false;

        var emission = ps.emission;
        emission.rateOverTime = 65f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 22f;
        shape.radius = 0.95f;
        shape.rotation = new Vector3(0f, 180f, 0f); // Streams backward behind dragon

        var colOverLife = ps.colorOverLifetime;
        colOverLife.enabled = true;
        Gradient grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.45f, 0.15f), 0f), new GradientColorKey(new Color(0.95f, 0.08f, 0.02f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
        colOverLife.color = new ParticleSystem.MinMaxGradient(grad);

        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.velocityScale = 0.05f;
        renderer.lengthScale = 4.5f;
        renderer.sharedMaterial = matLeapWind;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    private static GameObject BuildClawRockSlamImpactPrefab(
        string prefabPath,
        Mesh quadMesh,
        Mesh rockMesh,
        Material matClawSlash,
        Material matRock3D,
        Material matShockwave,
        Material matDustCloud)
    {
        GameObject root = new GameObject("VFX_Dragon_ClawRockSlamImpact");

        // ---------------------------------------------------------------------
        // LAYER 2: Main Action / Downward 3-Claw Slam Slash (Mesh Quad, Local)
        // ---------------------------------------------------------------------
        GameObject l2Obj = new GameObject("L2_Main_Downward3ClawSlash");
        l2Obj.transform.SetParent(root.transform, false);
        l2Obj.transform.localPosition = new Vector3(0f, 1.15f, 0f);
        l2Obj.transform.localRotation = Quaternion.Euler(32f, 0f, -18f); // Diagonal downward slash

        ParticleSystem ps2 = l2Obj.AddComponent<ParticleSystem>();
        var main2 = ps2.main;
        main2.duration = 0.45f;
        main2.loop = false;
        main2.startLifetime = 0.30f;
        main2.startSpeed = 0f;
        main2.startSize = 2.6f;
        main2.startColor = new Color(1f * 4.4f, 0.32f * 4.4f, 0.06f * 4.4f, 1f);
        main2.simulationSpace = ParticleSystemSimulationSpace.Local;
        main2.playOnAwake = true;

        var emission2 = ps2.emission;
        emission2.rateOverTime = 0f;
        emission2.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });

        var shape2 = ps2.shape;
        shape2.enabled = false;

        var size2 = ps2.sizeOverLifetime;
        size2.enabled = true;
        AnimationCurve clawCurve = new AnimationCurve(
            new Keyframe(0f, 0.55f),
            new Keyframe(0.18f, 1.15f),
            new Keyframe(1f, 1.30f));
        size2.size = new ParticleSystem.MinMaxCurve(1f, clawCurve);

        var col2 = ps2.colorOverLifetime;
        col2.enabled = true;
        Gradient clawGrad = new Gradient();
        clawGrad.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1f, 0.78f, 0.32f), 0f),
                new GradientColorKey(new Color(1f, 0.25f, 0.05f), 0.45f),
                new GradientColorKey(new Color(0.7f, 0.04f, 0.02f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(1f, 0.12f),
                new GradientAlphaKey(0.85f, 0.55f),
                new GradientAlphaKey(0f, 1f)
            });
        col2.color = new ParticleSystem.MinMaxGradient(clawGrad);

        var ren2 = ps2.GetComponent<ParticleSystemRenderer>();
        ren2.renderMode = ParticleSystemRenderMode.Mesh;
        ren2.mesh = quadMesh;
        ren2.alignment = ParticleSystemRenderSpace.Local;
        ren2.sharedMaterial = matClawSlash;

        // ---------------------------------------------------------------------
        // LAYER 3: Secondary Elements / Bouncing 3D Ground Rocks (20 Rocks, Collision3D)
        // ---------------------------------------------------------------------
        GameObject l3Obj = new GameObject("L3_Secondary_Bouncing3DRocks");
        l3Obj.transform.SetParent(root.transform, false);
        l3Obj.transform.localPosition = new Vector3(0f, 0.18f, 0f);

        ParticleSystem ps3 = l3Obj.AddComponent<ParticleSystem>();
        var main3 = ps3.main;
        main3.duration = 2.8f;
        main3.loop = false;
        main3.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 2.8f);
        main3.startSpeed = new ParticleSystem.MinMaxCurve(6.8f, 13.5f);
        main3.startSize = new ParticleSystem.MinMaxCurve(0.24f, 0.62f);
        main3.startRotation3D = true;
        main3.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main3.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main3.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main3.gravityModifier = 2.2f;
        main3.simulationSpace = ParticleSystemSimulationSpace.World;
        main3.maxParticles = 40;
        main3.playOnAwake = true;

        var emission3 = ps3.emission;
        emission3.rateOverTime = 0f;
        emission3.SetBursts(new[] { new ParticleSystem.Burst(0.02f, 20) });

        var shape3 = ps3.shape;
        shape3.shapeType = ParticleSystemShapeType.Cone;
        shape3.angle = 48f;
        shape3.radius = 0.65f;
        shape3.rotation = new Vector3(-90f, 0f, 0f); // Cone opens upward

        var collision3 = ps3.collision;
        collision3.enabled = true;
        collision3.type = ParticleSystemCollisionType.World;
        collision3.mode = ParticleSystemCollisionMode.Collision3D;
        collision3.bounce = new ParticleSystem.MinMaxCurve(0.45f, 0.68f);
        collision3.dampen = new ParticleSystem.MinMaxCurve(0.15f, 0.30f);
        collision3.radiusScale = 0.85f;
        collision3.collidesWith = ~(1 << 2);

        var rot3 = ps3.rotationOverLifetime;
        rot3.enabled = true;
        rot3.separateAxes = true;
        rot3.x = new ParticleSystem.MinMaxCurve(-6.5f, 6.5f);
        rot3.y = new ParticleSystem.MinMaxCurve(-6.5f, 6.5f);
        rot3.z = new ParticleSystem.MinMaxCurve(-6.5f, 6.5f);

        var size3 = ps3.sizeOverLifetime;
        size3.enabled = true;
        AnimationCurve rockShrinkCurve = new AnimationCurve(
            new Keyframe(0f, 1f),
            new Keyframe(0.78f, 1f),
            new Keyframe(1f, 0f));
        size3.size = new ParticleSystem.MinMaxCurve(1f, rockShrinkCurve);

        var ren3 = ps3.GetComponent<ParticleSystemRenderer>();
        ren3.renderMode = ParticleSystemRenderMode.Mesh;
        ren3.mesh = rockMesh;
        ren3.sharedMaterial = matRock3D;
        ren3.shadowCastingMode = ShadowCastingMode.On;
        ren3.receiveShadows = true;

        // ---------------------------------------------------------------------
        // LAYER 4A: Impact / Ground Shockwave Ring (Horizontal Billboard, Size 3.8)
        // ---------------------------------------------------------------------
        GameObject l4aObj = new GameObject("L4A_Impact_GroundShockwaveRing");
        l4aObj.transform.SetParent(root.transform, false);
        l4aObj.transform.localPosition = new Vector3(0f, 0.08f, 0f);

        ParticleSystem ps4a = l4aObj.AddComponent<ParticleSystem>();
        var main4a = ps4a.main;
        main4a.duration = 0.6f;
        main4a.loop = false;
        main4a.startLifetime = 0.45f;
        main4a.startSpeed = 0f;
        main4a.startSize = 3.8f;
        main4a.startColor = new Color(1f * 3.8f, 0.56f * 3.8f, 0.12f * 3.8f, 1f);
        main4a.simulationSpace = ParticleSystemSimulationSpace.Local;
        main4a.playOnAwake = true;

        var emission4a = ps4a.emission;
        emission4a.rateOverTime = 0f;
        emission4a.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });

        var shape4a = ps4a.shape;
        shape4a.enabled = false;

        var size4a = ps4a.sizeOverLifetime;
        size4a.enabled = true;
        AnimationCurve ringCurve = new AnimationCurve(
            new Keyframe(0f, 0.15f),
            new Keyframe(0.35f, 0.92f),
            new Keyframe(1f, 1.55f));
        size4a.size = new ParticleSystem.MinMaxCurve(1f, ringCurve);

        var col4a = ps4a.colorOverLifetime;
        col4a.enabled = true;
        Gradient ringGrad = new Gradient();
        ringGrad.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.85f, 0.35f), 0f), new GradientColorKey(new Color(1f, 0.35f, 0.06f), 1f) },
            new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.75f, 0.4f), new GradientAlphaKey(0f, 1f) });
        col4a.color = new ParticleSystem.MinMaxGradient(ringGrad);

        var ren4a = ps4a.GetComponent<ParticleSystemRenderer>();
        ren4a.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        ren4a.sharedMaterial = matShockwave;

        // ---------------------------------------------------------------------
        // LAYER 4B: Residual / Dust Cloud (Alpha Blend)
        // ---------------------------------------------------------------------
        GameObject l4bObj = new GameObject("L4B_Residual_DustCloud");
        l4bObj.transform.SetParent(root.transform, false);
        l4bObj.transform.localPosition = new Vector3(0f, 0.22f, 0f);

        ParticleSystem ps4b = l4bObj.AddComponent<ParticleSystem>();
        var main4b = ps4b.main;
        main4b.duration = 1.6f;
        main4b.loop = false;
        main4b.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.45f);
        main4b.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5.2f);
        main4b.startSize = new ParticleSystem.MinMaxCurve(1.1f, 2.3f);
        main4b.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main4b.startColor = new Color(0.58f, 0.49f, 0.40f, 0.72f);
        main4b.gravityModifier = -0.08f;
        main4b.simulationSpace = ParticleSystemSimulationSpace.World;
        main4b.playOnAwake = true;

        var emission4b = ps4b.emission;
        emission4b.rateOverTime = 0f;
        emission4b.SetBursts(new[] { new ParticleSystem.Burst(0.02f, 18) });

        var shape4b = ps4b.shape;
        shape4b.shapeType = ParticleSystemShapeType.Circle;
        shape4b.radius = 0.9f;
        shape4b.rotation = new Vector3(-90f, 0f, 0f);

        var limitVel4b = ps4b.limitVelocityOverLifetime;
        limitVel4b.enabled = true;
        limitVel4b.dampen = 0.28f;
        limitVel4b.limit = 1.2f;

        var size4b = ps4b.sizeOverLifetime;
        size4b.enabled = true;
        size4b.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.55f),
            new Keyframe(0.4f, 1.15f),
            new Keyframe(1f, 1.65f)));

        var col4b = ps4b.colorOverLifetime;
        col4b.enabled = true;
        Gradient dustGrad = new Gradient();
        dustGrad.SetKeys(
            new[] { new GradientColorKey(new Color(0.65f, 0.55f, 0.44f), 0f), new GradientColorKey(new Color(0.38f, 0.33f, 0.29f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.75f, 0.18f), new GradientAlphaKey(0f, 1f) });
        col4b.color = new ParticleSystem.MinMaxGradient(dustGrad);

        var ren4b = ps4b.GetComponent<ParticleSystemRenderer>();
        ren4b.renderMode = ParticleSystemRenderMode.Billboard;
        ren4b.sharedMaterial = matDustCloud;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    // =========================================================================
    // PROCEDURAL 3D MESHES (12-FACE JAGGED ROCK + UNIT QUAD)
    // =========================================================================

    private static Mesh CreateAndSaveJaggedGroundRockMesh(string assetPath)
    {
        // Exact 12-face jagged 3D polygonal rock (8 vertices, 12 triangles = 12 crisp faceted faces)
        Vector3[] baseVerts = new Vector3[]
        {
            new Vector3( 0.04f,  0.58f,  0.02f), // 0 top apex
            new Vector3( 0.54f,  0.14f,  0.16f), // 1 upper ring
            new Vector3( 0.16f,  0.08f,  0.56f), // 2
            new Vector3(-0.50f,  0.22f,  0.20f), // 3
            new Vector3(-0.38f,  0.12f, -0.46f), // 4
            new Vector3( 0.36f,  0.20f, -0.42f), // 5
            new Vector3(-0.04f, -0.52f, -0.06f), // 6 bottom apex
            new Vector3( 0.28f, -0.34f,  0.34f)  // 7 lower bevel
        };

        int[] faceIndices = new int[]
        {
            0, 2, 1,
            0, 3, 2,
            0, 4, 3,
            0, 5, 4,
            0, 1, 5,
            1, 2, 7,
            2, 3, 7,
            3, 4, 6,
            4, 5, 6,
            5, 1, 6,
            1, 7, 6,
            3, 6, 7
        };

        // Split vertices per triangle for sharp flat-shaded rock facets (12 faces * 3 = 36 verts)
        Vector3[] verts = new Vector3[faceIndices.Length];
        Vector2[] uvs = new Vector2[faceIndices.Length];
        int[] tris = new int[faceIndices.Length];

        for (int f = 0; f < 12; f++)
        {
            int i0 = f * 3;
            int i1 = i0 + 1;
            int i2 = i0 + 2;

            verts[i0] = baseVerts[faceIndices[i0]];
            verts[i1] = baseVerts[faceIndices[i1]];
            verts[i2] = baseVerts[faceIndices[i2]];

            uvs[i0] = new Vector2(0.1f, 0.1f);
            uvs[i1] = new Vector2(0.9f, 0.2f);
            uvs[i2] = new Vector2(0.5f, 0.9f);

            tris[i0] = i0;
            tris[i1] = i1;
            tris[i2] = i2;
        }

        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
        Mesh mesh = existing != null ? existing : new Mesh();
        mesh.Clear();
        mesh.name = "Mesh_JaggedGroundRock";
        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();

        if (existing == null)
            AssetDatabase.CreateAsset(mesh, assetPath);
        else
            EditorUtility.SetDirty(mesh);

        return mesh;
    }

    private static Mesh CreateAndSaveUnitQuadMesh(string assetPath)
    {
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
        Mesh mesh = existing != null ? existing : new Mesh();
        mesh.Clear();
        mesh.name = "Mesh_DragonClawQuad";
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

    private static Texture2D CreateAndSaveWindStreakTexture(string path)
    {
        const int w = 256, h = 64;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[w * h];

        for (int y = 0; y < h; y++)
        {
            float v = (y + 0.5f) / h;
            float dy = Mathf.Abs(v - 0.5f) * 2f;
            float coreY = Mathf.Pow(Mathf.Clamp01(1f - dy), 2.4f);

            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w;
                float headFade = Mathf.SmoothStep(0f, 0.14f, u);
                float tailFade = Mathf.Pow(Mathf.Clamp01(1f - u), 1.4f);
                float noise = 0.78f + 0.22f * Mathf.PerlinNoise(u * 9f, v * 5f);
                float alpha = Mathf.Clamp01(coreY * headFade * tailFade * noise * 1.45f);
                pixels[y * w + x] = new Color(1f, 0.92f, 0.85f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return SavePngAndImport(tex, path);
    }

    private static Texture2D CreateAndSaveThreeClawSlashTexture(string path)
    {
        const int size = 512;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[size * size];

        float[] clawOffsets = { -0.22f, 0.0f, 0.22f };
        float[] clawThickness = { 0.045f, 0.062f, 0.045f };

        for (int y = 0; y < size; y++)
        {
            float v = (y + 0.5f) / size; // 0..1 bottom to top
            float ny = (v - 0.5f) * 2f;  // -1..1

            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size;
                float nx = (u - 0.5f) * 2f;

                float bestCore = 0f;
                float bestGlow = 0f;

                for (int c = 0; c < 3; c++)
                {
                    // Parabolic curved claw mark from top-left to bottom-right
                    float curveX = clawOffsets[c] + 0.28f * (ny * ny) - 0.12f * ny;
                    float dist = Mathf.Abs(nx - curveX);
                    float taper = Mathf.Sin(Mathf.Clamp01(v) * Mathf.PI);
                    taper = Mathf.Pow(Mathf.Clamp01(taper), 0.75f);

                    float width = clawThickness[c] * Mathf.Max(0.15f, taper);
                    float core = Mathf.Clamp01(1f - (dist / width));
                    core = Mathf.Pow(core, 1.8f) * taper;

                    float glow = Mathf.Clamp01(1f - (dist / (width * 2.8f)));
                    glow = Mathf.Pow(glow, 2.2f) * taper * 0.65f;

                    if (core > bestCore) bestCore = core;
                    if (glow > bestGlow) bestGlow = glow;
                }

                float n = 0.85f + 0.15f * Mathf.PerlinNoise(u * 14f, v * 14f);
                float alpha = Mathf.Clamp01((bestCore + bestGlow) * n);
                Color col = Color.Lerp(new Color(1f, 0.25f, 0.04f, alpha), new Color(1f, 0.95f, 0.75f, alpha), bestCore);
                pixels[y * size + x] = col;
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return SavePngAndImport(tex, path);
    }

    private static Texture2D CreateAndSaveJaggedRockTexture(string path)
    {
        const int size = 256;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[size * size];

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size;
                float v = (float)y / size;
                float n1 = Mathf.PerlinNoise(u * 6f, v * 6f);
                float n2 = Mathf.PerlinNoise(u * 18f + 3.1f, v * 18f + 7.4f);
                float shade = Mathf.Clamp01(0.24f + n1 * 0.26f + n2 * 0.12f);
                pixels[y * size + x] = new Color(shade * 1.05f, shade * 0.95f, shade * 0.86f, 1f);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return SavePngAndImport(tex, path);
    }

    private static Texture2D CreateAndSaveShockwaveRingTexture(string path)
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

                float ringDist = Mathf.Abs(r - 0.72f);
                float ring = Mathf.Clamp01(1f - ringDist / 0.16f);
                ring = Mathf.Pow(ring, 1.8f);

                float rays = 0.75f + 0.25f * Mathf.PerlinNoise(Mathf.Cos(angle) * 4f + 5f, Mathf.Sin(angle) * 4f + 5f);
                float innerGlow = Mathf.Clamp01(1f - Mathf.Abs(r - 0.56f) / 0.22f) * 0.35f;
                float alpha = Mathf.Clamp01((ring + innerGlow) * rays) * (r <= 1f ? 1f : 0f);

                pixels[y * size + x] = new Color(1f, 0.92f, 0.75f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return SavePngAndImport(tex, path);
    }

    private static Texture2D CreateAndSaveDustCloudTexture(string path)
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
                float falloff = Mathf.Pow(Mathf.Clamp01(1f - r), 1.65f);
                float fbm = Mathf.PerlinNoise(x * 0.03f + 2f, y * 0.03f + 5f) * 0.65f +
                            Mathf.PerlinNoise(x * 0.08f + 9f, y * 0.08f + 1f) * 0.35f;
                float alpha = Mathf.Clamp01(falloff * (0.45f + fbm * 0.85f));
                pixels[y * size + x] = new Color(0.92f, 0.88f, 0.84f, alpha);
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

        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f); // Transparent
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", additive ? 2f : 0f); // 2 = Additive, 0 = Alpha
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

    private static Material CreateOrUpdateLitRockMaterial(string matPath, Texture2D albedoTex)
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

        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", albedoTex);
        if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", albedoTex);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.75f, 0.68f, 0.62f, 1f));
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.14f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.05f);

        EditorUtility.SetDirty(mat);
        return mat;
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
