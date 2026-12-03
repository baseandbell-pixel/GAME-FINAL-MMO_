#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// One-Click AAA VFX Generator: Orbiting Necro-Green Scythes VFX (4 Layers) synced to "Casting Attack"
/// Menu: VFX Mentor/31. สร้างเอฟเฟกต์เคียวสีเขียวหมุนรอบตัว 4 เลเยอร์ (Casting Attack)
/// </summary>
public static class VFXOrbitingGreenScythesGenerator
{
    private const string RootDir = "Assets/yeen VFX/03_VFX_Prefabs_And_Assets/Generated_VFX/VFX_OrbitingGreenScythes";
    private const string TexDir = RootDir + "/Textures";
    private const string MatDir = RootDir + "/Materials";
    private const string MeshDir = RootDir + "/Meshes";
    private const string RigRootName = "VFX_OrbitingGreenScythes_Root";

    [MenuItem("VFX Mentor/31. สร้างเอฟเฟกต์เคียวสีเขียวหมุนรอบตัว 4 เลเยอร์ (Casting Attack)")]
    public static void GenerateAndInstallOrbitingGreenScythes()
    {
        EnsureDirectories();

        // 1. Procedural Textures (4 PNG assets)
        Texture2D texBlade = SavePngAndImport(MMOOrbitingGreenScythesVFX.GenerateScytheBladeTexture(256, 128), TexDir + "/T_GreenScytheBlade.png");
        Texture2D texRing = SavePngAndImport(MMOOrbitingGreenScythesVFX.GenerateSummonRingTexture(512), TexDir + "/T_GreenSummonRing.png");
        Texture2D texSpark = SavePngAndImport(MMOOrbitingGreenScythesVFX.GenerateScytheSparkTexture(128), TexDir + "/T_GreenScytheSpark.png");
        Texture2D texMist = SavePngAndImport(MMOOrbitingGreenScythesVFX.GenerateScytheMistTexture(256), TexDir + "/T_GreenScytheMist.png");

        // 2. Procedural 3D Curved Energy Scythe Mesh (32 segments, 3 vertex rows, Vertex Color Alpha Fade)
        Mesh scytheMesh = SaveMeshAsset(
            MMOOrbitingGreenScythesVFX.CreateCurvedEnergyScythe3DMesh("Mesh_GreenEnergyScythe3D", 32),
            MeshDir + "/Mesh_GreenEnergyScythe3D.asset");

        // 3. Unity 6 URP Materials (Additive HDR Cull=Off & Alpha Blend)
        Material matBlade = CreateOrUpdateMaterial(
            MatDir + "/M_GreenScytheBlade.mat", texBlade, true,
            new Color(0.16f * 4.4f, 1f * 4.4f, 0.36f * 4.4f, 1f));
        Material matSpark = CreateOrUpdateMaterial(
            MatDir + "/M_GreenScytheSpark.mat", texSpark, true,
            new Color(0.84f * 5.0f, 1f * 5.0f, 0.88f * 5.0f, 1f));
        Material matRing = CreateOrUpdateMaterial(
            MatDir + "/M_GreenSummonRing.mat", texRing, true,
            new Color(0.16f * 4.2f, 1f * 4.2f, 0.36f * 4.2f, 1f));
        Material matTrail = CreateOrUpdateMaterial(
            MatDir + "/M_GreenScytheTrail.mat", texSpark, true,
            new Color(0.35f * 4.8f, 1f * 4.8f, 0.52f * 4.8f, 1f));
        Material matMist = CreateOrUpdateMaterial(
            MatDir + "/M_GreenScytheMist.mat", texMist, false,
            new Color(0.10f, 0.44f, 0.18f, 0.76f));

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 4. Find selected GameObject in Hierarchy or auto-find Lord of the Death
        GameObject target = FindTargetBossOrSelection(Selection.activeGameObject);
        string summary;

        if (target != null && target.scene.IsValid())
        {
            InstallRigOnTarget(target, scytheMesh, matBlade, matSpark, matRing, matTrail, matMist, true);
            Selection.activeGameObject = target;
            summary = $"ติดตั้งบน '{target.name}' ในฉากสำเร็จ 100%!\nซิงก์ท่า: 'Casting Attack' / 'CastingAttack' (0.05 - 0.92)\n\nกด Play แล้วกดปุ่ม [H] ค้างไว้ หรือสั่งเล่นท่า Casting Attack เพื่อชมเคียวพลังงานสีเขียว 3 เล่มหมุนรอบตัวทันที!";
        }
        else
        {
            summary = "สร้าง 3D Scythe Mesh, Textures 4 ใบ และ Materials ครบแล้ว!\n(คลิกเลือกตัวละครหรือ Lord of the Death ใน Hierarchy แล้วกดเมนู 31 อีกครั้งเพื่อติดตั้งอัตโนมัติ)";
        }

        // 5. Also wire directly onto Lord of the Death.prefab if present in project
        const string lordPrefabPath = "Assets/Organ/Models/Prefab/Enemy/Boss/Lord Of Death/Lord of the Death.prefab";
        if (File.Exists(lordPrefabPath))
        {
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(lordPrefabPath);
            if (prefabRoot != null)
            {
                InstallRigOnTarget(prefabRoot, scytheMesh, matBlade, matSpark, matRing, matTrail, matMist, false);
                PrefabUtility.SaveAsPrefabAsset(prefabRoot, lordPrefabPath);
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        Debug.Log($"[VFXOrbitingGreenScythesGenerator] Completed at '{RootDir}'. {summary}");
        EditorUtility.DisplayDialog(
            "Orbiting Necro-Green Scythes VFX (4 Layers)",
            $"สร้างเอฟเฟกต์เคียวพลังงานสีเขียวหมุนรอบตัว 4 เลเยอร์สำเร็จ 100%!\n\nโฟลเดอร์ไฟล์:\n{RootDir}\n\n{summary}",
            "ตกลง");
    }

    // =========================================================================
    // INSTALL 4-LAYER HIERARCHY ON CHARACTER / BOSS
    // =========================================================================

    private static void InstallRigOnTarget(
        GameObject target,
        Mesh scytheMesh,
        Material matBlade,
        Material matSpark,
        Material matRing,
        Material matTrail,
        Material matMist,
        bool recordUndo)
    {
        // Clear any previous orbiting scythes rig cleanly
        Transform oldRig = target.transform.Find(RigRootName);
        if (oldRig != null)
        {
            if (recordUndo) Undo.DestroyObjectImmediate(oldRig.gameObject);
            else Object.DestroyImmediate(oldRig.gameObject);
        }

        GameObject rigRoot = new GameObject(RigRootName);
        if (recordUndo) Undo.RegisterCreatedObjectUndo(rigRoot, "Create Orbiting Green Scythes Rig");
        rigRoot.transform.SetParent(target.transform, false);
        rigRoot.transform.localPosition = new Vector3(0f, 1.15f, 0f);
        rigRoot.transform.localRotation = Quaternion.identity;
        rigRoot.transform.localScale = Vector3.one;

        // ---------------------------------------------------------------------
        // LAYER 1: Anticipation / Emerald Summoning Ring (0.00s - 0.42s)
        // Horizontal Billboard, Local, Start Size 3.8, HDR 4.2x, Rot Y = 180 deg/s
        // ---------------------------------------------------------------------
        ParticleSystem ps1 = CreateChildPS(rigRoot.transform, "L1_Anticipation_EmeraldSummoningRing");
        var m1 = ps1.main;
        m1.duration = 0.45f;
        m1.loop = false;
        m1.playOnAwake = false;
        m1.startLifetime = 0.42f;
        m1.startSpeed = 0f;
        m1.startSize = 3.8f;
        m1.startColor = new Color(0.16f * 4.2f, 1f * 4.2f, 0.36f * 4.2f, 1f);
        m1.simulationSpace = ParticleSystemSimulationSpace.Local;

        var em1 = ps1.emission; em1.rateOverTime = 0f;
        em1.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
        var sh1 = ps1.shape; sh1.enabled = false;

        var rot1 = ps1.rotationOverLifetime;
        rot1.enabled = true; rot1.separateAxes = true;
        rot1.y = 180f * Mathf.Deg2Rad;
        rot1.z = 180f * Mathf.Deg2Rad;

        var sz1 = ps1.sizeOverLifetime; sz1.enabled = true;
        sz1.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.22f),
            new Keyframe(0.45f, 1.05f),
            new Keyframe(1f, 1.18f)));

        var col1 = ps1.colorOverLifetime; col1.enabled = true;
        Gradient g1 = new Gradient();
        g1.SetKeys(
            new[] { new GradientColorKey(new Color(0.55f, 1f, 0.68f), 0f), new GradientColorKey(new Color(0.10f, 0.90f, 0.30f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.20f), new GradientAlphaKey(0.85f, 0.72f), new GradientAlphaKey(0f, 1f) });
        col1.color = new ParticleSystem.MinMaxGradient(g1);

        var ren1 = ps1.GetComponent<ParticleSystemRenderer>();
        ren1.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        ren1.sharedMaterial = matRing;
        ren1.shadowCastingMode = ShadowCastingMode.Off;
        ren1.receiveShadows = false;

        // ---------------------------------------------------------------------
        // LAYER 2A: Main Action / 3D Orbiting Green Energy Scythes Pivot
        // 3 Scythes @ 120 deg intervals, Radius 1.65, Euler(14, -angleDeg, -18)
        // Outer Blade (M_GreenScytheBlade) + InnerCore (M_GreenScytheSpark) + TrailRenderer
        // ---------------------------------------------------------------------
        GameObject pivot2A = new GameObject("L2A_Main_OrbitingScythesPivot");
        pivot2A.transform.SetParent(rigRoot.transform, false);
        pivot2A.transform.localPosition = Vector3.zero;
        pivot2A.transform.localRotation = Quaternion.identity;

        TrailRenderer[] trails = new TrailRenderer[3];
        const float radius = 1.65f;

        Gradient trailGrad = new Gradient();
        trailGrad.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(0.86f, 1f, 0.90f), 0f),
                new GradientColorKey(new Color(0.18f, 0.96f, 0.40f), 0.45f),
                new GradientColorKey(new Color(0.03f, 0.48f, 0.16f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(1f, 0f),
                new GradientAlphaKey(0.70f, 0.50f),
                new GradientAlphaKey(0f, 1f)
            });

        AnimationCurve trailWidth = new AnimationCurve(
            new Keyframe(0f, 0.55f),
            new Keyframe(0.45f, 0.22f),
            new Keyframe(1f, 0f));

        for (int i = 0; i < 3; i++)
        {
            float angleDeg = i * 120f;
            float angleRad = angleDeg * Mathf.Deg2Rad;

            GameObject bladeGo = new GameObject($"ScytheBlade_{i + 1}");
            bladeGo.transform.SetParent(pivot2A.transform, false);
            bladeGo.transform.localPosition = new Vector3(Mathf.Cos(angleRad) * radius, 0f, Mathf.Sin(angleRad) * radius);
            bladeGo.transform.localRotation = Quaternion.Euler(14f, -angleDeg, -18f);
            bladeGo.transform.localScale = Vector3.one;

            MeshFilter mf = bladeGo.AddComponent<MeshFilter>();
            mf.sharedMesh = scytheMesh;
            MeshRenderer mr = bladeGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = matBlade;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            // Inner bright white-green core
            GameObject coreGo = new GameObject("InnerCore");
            coreGo.transform.SetParent(bladeGo.transform, false);
            coreGo.transform.localPosition = Vector3.zero;
            coreGo.transform.localRotation = Quaternion.identity;
            coreGo.transform.localScale = new Vector3(0.92f, 0.85f, 0.92f);

            MeshFilter cmf = coreGo.AddComponent<MeshFilter>();
            cmf.sharedMesh = scytheMesh;
            MeshRenderer cmr = coreGo.AddComponent<MeshRenderer>();
            cmr.sharedMaterial = matSpark;
            cmr.shadowCastingMode = ShadowCastingMode.Off;
            cmr.receiveShadows = false;

            // Blade-tip TrailRenderer (Time = 0.22s, Width Curve: 0.55 -> 0.22 -> 0.0)
            GameObject trailGo = new GameObject("BladeTipTrail");
            trailGo.transform.SetParent(bladeGo.transform, false);
            trailGo.transform.localPosition = new Vector3(0.24f, 0.04f, 0.96f);

            TrailRenderer tr = trailGo.AddComponent<TrailRenderer>();
            tr.time = 0.22f;
            tr.minVertexDistance = 0.05f;
            tr.widthCurve = trailWidth;
            tr.colorGradient = trailGrad;
            tr.sharedMaterial = matTrail;
            tr.shadowCastingMode = ShadowCastingMode.Off;
            tr.receiveShadows = false;
            tr.emitting = false;
            trails[i] = tr;
        }

        // ---------------------------------------------------------------------
        // LAYER 2B: Main Action / Swirling Wind Ring
        // Horizontal Billboard, Local, Size 3.55, Rate 8, Rot Y = 480 deg/s
        // ---------------------------------------------------------------------
        ParticleSystem ps2b = CreateChildPS(rigRoot.transform, "L2B_Main_SwirlingWindRing");
        var m2b = ps2b.main;
        m2b.duration = 1.0f;
        m2b.loop = true;
        m2b.playOnAwake = false;
        m2b.startLifetime = 0.45f;
        m2b.startSpeed = 0f;
        m2b.startSize = 3.55f;
        m2b.startColor = new Color(0.08f * 3.0f, 0.82f * 3.0f, 0.22f * 3.0f, 0.85f);
        m2b.simulationSpace = ParticleSystemSimulationSpace.Local;

        var em2b = ps2b.emission; em2b.rateOverTime = 8f;
        var sh2b = ps2b.shape; sh2b.enabled = false;

        var rot2b = ps2b.rotationOverLifetime;
        rot2b.enabled = true; rot2b.separateAxes = true;
        rot2b.y = 480f * Mathf.Deg2Rad;
        rot2b.z = 480f * Mathf.Deg2Rad;

        var col2b = ps2b.colorOverLifetime; col2b.enabled = true;
        Gradient g2b = new Gradient();
        g2b.SetKeys(
            new[] { new GradientColorKey(new Color(0.18f, 0.92f, 0.34f), 0f), new GradientColorKey(new Color(0.04f, 0.55f, 0.16f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.82f, 0.25f), new GradientAlphaKey(0f, 1f) });
        col2b.color = new ParticleSystem.MinMaxGradient(g2b);

        var ren2b = ps2b.GetComponent<ParticleSystemRenderer>();
        ren2b.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        ren2b.sharedMaterial = matRing;
        ren2b.shadowCastingMode = ShadowCastingMode.Off;
        ren2b.receiveShadows = false;

        // ---------------------------------------------------------------------
        // LAYER 3: Secondary Elements / Orbital Soul Sparks
        // Stretched Billboard, Local, Donut 1.65 / 0.25, Rate 55, VelScale 0.05, LenScale 3.8, Orbital Y = 7.5
        // ---------------------------------------------------------------------
        ParticleSystem ps3 = CreateChildPS(rigRoot.transform, "L3_Secondary_OrbitalSoulSparks");
        var m3 = ps3.main;
        m3.duration = 1.0f;
        m3.loop = true;
        m3.playOnAwake = false;
        m3.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.65f);
        m3.startSpeed = 0.25f;
        m3.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
        m3.startColor = new Color(0.76f * 4.6f, 1f * 4.6f, 0.84f * 4.6f, 1f);
        m3.simulationSpace = ParticleSystemSimulationSpace.Local;
        m3.maxParticles = 140;

        var em3 = ps3.emission; em3.rateOverTime = 55f;

        var sh3 = ps3.shape;
        sh3.enabled = true;
        sh3.shapeType = ParticleSystemShapeType.Donut;
        sh3.radius = 1.65f;
        sh3.donutRadius = 0.25f;
        sh3.rotation = new Vector3(-90f, 0f, 0f);

        var vel3 = ps3.velocityOverLifetime;
        vel3.enabled = true;
        vel3.space = ParticleSystemSimulationSpace.Local;
        vel3.orbitalY = 7.5f;

        var col3 = ps3.colorOverLifetime; col3.enabled = true;
        Gradient g3 = new Gradient();
        g3.SetKeys(
            new[] { new GradientColorKey(new Color(0.88f, 1f, 0.92f), 0f), new GradientColorKey(new Color(0.14f, 0.92f, 0.35f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.18f), new GradientAlphaKey(0f, 1f) });
        col3.color = new ParticleSystem.MinMaxGradient(g3);

        var ren3 = ps3.GetComponent<ParticleSystemRenderer>();
        ren3.renderMode = ParticleSystemRenderMode.Stretch;
        ren3.velocityScale = 0.05f;
        ren3.lengthScale = 3.8f;
        ren3.sharedMaterial = matSpark;
        ren3.shadowCastingMode = ShadowCastingMode.Off;
        ren3.receiveShadows = false;

        // ---------------------------------------------------------------------
        // LAYER 4A: Impact & Residual / Dispersal Shockwave (On End)
        // Horizontal Billboard, World, Start Size 5.2, Burst 2
        // ---------------------------------------------------------------------
        ParticleSystem ps4a = CreateChildPS(rigRoot.transform, "L4A_Residual_DispersalShockwave");
        var m4a = ps4a.main;
        m4a.duration = 0.55f;
        m4a.loop = false;
        m4a.playOnAwake = false;
        m4a.startLifetime = 0.45f;
        m4a.startSpeed = 0f;
        m4a.startSize = 5.2f;
        m4a.startColor = new Color(0.22f * 4.5f, 1f * 4.5f, 0.42f * 4.5f, 1f);
        m4a.simulationSpace = ParticleSystemSimulationSpace.World;

        var em4a = ps4a.emission; em4a.rateOverTime = 0f;
        em4a.SetBursts(new[]
        {
            new ParticleSystem.Burst(0.00f, 1),
            new ParticleSystem.Burst(0.08f, 1)
        });
        var sh4a = ps4a.shape; sh4a.enabled = false;

        var sz4a = ps4a.sizeOverLifetime; sz4a.enabled = true;
        sz4a.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.30f),
            new Keyframe(0.50f, 1.05f),
            new Keyframe(1f, 1.38f)));

        var col4a = ps4a.colorOverLifetime; col4a.enabled = true;
        Gradient g4a = new Gradient();
        g4a.SetKeys(
            new[] { new GradientColorKey(new Color(0.75f, 1f, 0.80f), 0f), new GradientColorKey(new Color(0.10f, 0.88f, 0.28f), 1f) },
            new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.65f, 0.45f), new GradientAlphaKey(0f, 1f) });
        col4a.color = new ParticleSystem.MinMaxGradient(g4a);

        var ren4a = ps4a.GetComponent<ParticleSystemRenderer>();
        ren4a.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        ren4a.sharedMaterial = matRing;
        ren4a.shadowCastingMode = ShadowCastingMode.Off;
        ren4a.receiveShadows = false;

        // ---------------------------------------------------------------------
        // LAYER 4B: Impact & Residual / Cursed Mist (On End)
        // Billboard, Alpha Blend, Circle Radius 1.65, Burst 14
        // ---------------------------------------------------------------------
        ParticleSystem ps4b = CreateChildPS(rigRoot.transform, "L4B_Residual_CursedMist");
        var m4b = ps4b.main;
        m4b.duration = 1.30f;
        m4b.loop = false;
        m4b.playOnAwake = false;
        m4b.startLifetime = new ParticleSystem.MinMaxCurve(0.75f, 1.25f);
        m4b.startSpeed = new ParticleSystem.MinMaxCurve(0.9f, 2.4f);
        m4b.startSize = new ParticleSystem.MinMaxCurve(1.1f, 2.0f);
        m4b.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m4b.startColor = new Color(0.08f, 0.42f, 0.16f, 0.72f);
        m4b.simulationSpace = ParticleSystemSimulationSpace.World;

        var em4b = ps4b.emission; em4b.rateOverTime = 0f;
        em4b.SetBursts(new[] { new ParticleSystem.Burst(0f, 14) });

        var sh4b = ps4b.shape;
        sh4b.enabled = true;
        sh4b.shapeType = ParticleSystemShapeType.Circle;
        sh4b.radius = 1.65f;
        sh4b.rotation = new Vector3(-90f, 0f, 0f);

        var col4b = ps4b.colorOverLifetime; col4b.enabled = true;
        Gradient g4b = new Gradient();
        g4b.SetKeys(
            new[] { new GradientColorKey(new Color(0.12f, 0.48f, 0.20f), 0f), new GradientColorKey(new Color(0.03f, 0.18f, 0.08f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.72f, 0.22f), new GradientAlphaKey(0f, 1f) });
        col4b.color = new ParticleSystem.MinMaxGradient(g4b);

        var ren4b = ps4b.GetComponent<ParticleSystemRenderer>();
        ren4b.renderMode = ParticleSystemRenderMode.Billboard;
        ren4b.sharedMaterial = matMist;
        ren4b.shadowCastingMode = ShadowCastingMode.Off;
        ren4b.receiveShadows = false;

        // Wire MMOOrbitingGreenScythesVFX component
        MMOOrbitingGreenScythesVFX ctrl = target.GetComponent<MMOOrbitingGreenScythesVFX>();
        if (ctrl == null)
            ctrl = recordUndo ? Undo.AddComponent<MMOOrbitingGreenScythesVFX>(target) : target.AddComponent<MMOOrbitingGreenScythesVFX>();

        if (recordUndo) Undo.RecordObject(ctrl, "Wire Orbiting Green Scythes VFX");
        ctrl.targetAnimator = target.GetComponent<Animator>() ?? target.GetComponentInChildren<Animator>();
        ctrl.enableAutoAnimatorSync = true;
        ctrl.castingStateName = "Casting Attack";
        ctrl.alternateCastingStateName = "CastingAttack";
        ctrl.startNormalizedTime = 0.05f;
        ctrl.stopNormalizedTime = 0.92f;
        ctrl.vfxRootPivot = rigRoot.transform;
        ctrl.layer1SummoningRing = ps1;
        ctrl.layer2AOrbitingScythesPivot = pivot2A.transform;
        ctrl.scytheBladeTrails = trails;
        ctrl.layer2BSwirlingWindRing = ps2b;
        ctrl.layer3OrbitalSoulSparks = ps3;
        ctrl.layer4ADispersalShockwave = ps4a;
        ctrl.layer4BCursedMist = ps4b;
        ctrl.orbitSpeedDegPerSec = 520f;
        ctrl.scalePopSpeed = 12f;
        ctrl.orbitRadius = 1.65f;
        ctrl.waistHeightOffset = 1.15f;

        if (recordUndo) EditorUtility.SetDirty(ctrl);
    }

    // =========================================================================
    // HELPERS: TARGET FINDER, ASSET SAVERS & URP MATERIALS
    // =========================================================================

    private static GameObject FindTargetBossOrSelection(GameObject selected)
    {
        if (selected != null && selected.scene.IsValid())
            return selected;

        Animator[] anims = Object.FindObjectsByType<Animator>(FindObjectsSortMode.None);
        for (int i = 0; i < anims.Length; i++)
        {
            if (anims[i] == null) continue;
            string n = anims[i].gameObject.name.ToLowerInvariant();
            if (n.Contains("lord") || n.Contains("necromancer"))
                return anims[i].gameObject;
        }
        return null;
    }

    private static ParticleSystem CreateChildPS(Transform parent, string name)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        return ps;
    }

    private static void EnsureDirectories()
    {
        Directory.CreateDirectory(RootDir);
        Directory.CreateDirectory(TexDir);
        Directory.CreateDirectory(MatDir);
        Directory.CreateDirectory(MeshDir);
    }

    private static Texture2D SavePngAndImport(Texture2D rawTex, string assetPath)
    {
        byte[] png = rawTex.EncodeToPNG();
        File.WriteAllBytes(assetPath, png);
        Object.DestroyImmediate(rawTex);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer != null)
        {
            importer.textureType = TextureImporterType.Default;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = true;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
    }

    private static Mesh SaveMeshAsset(Mesh mesh, string assetPath)
    {
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
        if (existing != null)
        {
            EditorUtility.CopySerialized(mesh, existing);
            Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(existing);
            return existing;
        }
        AssetDatabase.CreateAsset(mesh, assetPath);
        return mesh;
    }

    private static Material CreateOrUpdateMaterial(string assetPath, Texture2D tex, bool additive, Color baseColor)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                        ?? Shader.Find("Particles/Standard Unlit")
                        ?? Shader.Find("Sprites/Default");

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, assetPath);
        }
        else
        {
            mat.shader = shader;
        }

        if (tex != null)
        {
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
        }
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", additive ? 2f : 0f);
        if (mat.HasProperty("_ColorMode")) mat.SetFloat("_ColorMode", 0f);
        if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
        if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
        if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", (int)CullMode.Off);

        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        if (additive) mat.EnableKeyword("_BLENDMODE_ADD");
        else mat.DisableKeyword("_BLENDMODE_ADD");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.DisableKeyword("_ALPHATEST_ON");
        mat.renderQueue = (int)RenderQueue.Transparent;

        EditorUtility.SetDirty(mat);
        return mat;
    }
}
#endif
