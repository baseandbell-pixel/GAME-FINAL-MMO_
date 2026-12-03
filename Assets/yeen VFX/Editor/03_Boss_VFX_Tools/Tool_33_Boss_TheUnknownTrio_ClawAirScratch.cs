#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// One-Click AAA VFX Generator for Boss "The Unknown Trio":
/// Claw-Attached Razor Air Scratch VFX (No Blood — Clean High-Impact Energy Edition)
/// Menu: VFX Mentor/33. สร้างเอฟเฟกต์ข่วนติดกรงเล็บพลังงาน 4 เลเยอร์ (The Unknown Trio - Attack)
/// </summary>
public static class VFXUnknownTrioClawBloodGenerator
{
    private const string RootDir = "Assets/yeen VFX/03_VFX_Prefabs_And_Assets/Generated_VFX/VFX_ClawScratchAndBlood";
    private const string TexDir = RootDir + "/Textures";
    private const string MatDir = RootDir + "/Materials";
    private const string MeshDir = RootDir + "/Meshes";
    private const string WavePrefabPath = RootDir + "/VFX_AirScratch_WaveBurst.prefab";
    private const string SparkPrefabPath = RootDir + "/VFX_ClawAirHit_SparkBurst.prefab";
    private const string RigRootName = "VFX_ClawScratchBlood_Root";

    [MenuItem("VFX Mentor/33. สร้างเอฟเฟกต์ข่วนติดกรงเล็บพลังงาน 4 เลเยอร์ (The Unknown Trio - Attack)")]
    public static void GenerateAndInstallClawBloodVFX()
    {
        EnsureDirectories();

        // 1. Procedural AAA Textures (Razor Energy Claw, 4-Point Star Glint, Silky Trail Glow)
        Texture2D texScratch = SavePngAndImport(MMOUnknownTrioClawBloodVFX.GenerateTripleClawScratchTexture(512, 256), TexDir + "/T_TripleClawScratch.png");
        Texture2D texStarGlint = SavePngAndImport(MMOUnknownTrioClawBloodVFX.GenerateStarGlintTexture(256), TexDir + "/T_ClawStarGlint.png");
        Texture2D texTrailGlow = SavePngAndImport(MMOUnknownTrioClawBloodVFX.GenerateClawTrailGlowTexture(128), TexDir + "/T_ClawTrailGlow.png");

        // 2. Procedural 3D Curved Crescent Claw Arc Mesh (36 segments, tapered razor tips)
        Mesh clawArcMesh = SaveMeshAsset(
            MMOUnknownTrioClawBloodVFX.CreateCurvedClawArc3DMesh("Mesh_CurvedClawArc3D", 36, 155f),
            MeshDir + "/Mesh_CurvedClawArc3D.asset");

        // 3. Unity 6 URP Additive HDR Materials (Crimson-Rose / Magenta / White-Gold Core, Cull = Off)
        Material matClawGlint = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Claw_StarGlintHDR.mat", texStarGlint,
            new Color(1f * 4.8f, 0.25f * 4.8f, 0.48f * 4.8f, 1f));
        Material matClawTrail = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Claw_FingerTrailHDR.mat", texTrailGlow,
            new Color(1f * 4.8f, 0.22f * 4.8f, 0.42f * 4.8f, 1f));
        Material matAirWave = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Claw_AirWaveHDR.mat", texScratch,
            new Color(1f * 4.6f, 0.24f * 4.6f, 0.44f * 4.6f, 1f));
        Material matAirStreaks = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Claw_AirStreaksHDR.mat", texTrailGlow,
            new Color(1f * 4.0f, 0.56f * 4.0f, 0.70f * 4.0f, 1f));
        Material matImpactFlash = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Claw_ImpactFlashHDR.mat", texStarGlint,
            new Color(1f * 5.2f, 0.72f * 5.2f, 0.58f * 5.2f, 1f));

        // 4. Build & Save Prefab 1 (3D Curved Air Scratch Wave) & Prefab 2 (Clean Impact Spark Burst — No Blood)
        GameObject wavePrefab = BuildAirScratchWavePrefab(WavePrefabPath, clawArcMesh, matAirWave, matAirStreaks);
        GameObject sparkPrefab = BuildCleanImpactSparkPrefab(SparkPrefabPath, matImpactFlash, matAirStreaks);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 5. Install onto selected GameObject or auto-find "The Unknown Trio" in active scene
        GameObject target = FindUnknownTrioOrSelection(Selection.activeGameObject);
        string summary;

        if (target != null && target.scene.IsValid())
        {
            InstallClawRigOnTarget(
                target, matClawGlint, matClawTrail, matAirStreaks,
                wavePrefab, sparkPrefab, true, out Transform lBone, out Transform rBone);
            Selection.activeGameObject = target;
            string lName = lBone != null ? lBone.name : "None";
            string rName = rBone != null ? rBone.name : "None";
            summary = $"ติดตั้งบน '{target.name}' ในฉากสำเร็จ 100%!\nกระดูกกรงเล็บที่ล็อกไว้: L='{lName}' | R='{rName}'\n(ลบรอยข่วนเลือดออกและอัปเกรดเป็นคลื่นกรงเล็บพลังงาน 3 มิติ + ประกายแสงคมกริบเรียบร้อยแล้ว)\n\nกด Play แล้วกดปุ่ม [J] (หรือเล่นท่า attack1..4) เพื่อชมเอฟเฟกต์ทันที!";
        }
        else
        {
            summary = "สร้าง 3D Curved Claw Arc Mesh, Textures และ Prefabs ครบแล้ว!\n(คลิกเลือก The Unknown Trio ใน Hierarchy แล้วกดเมนู 33 อีกครั้งเพื่อติดตั้งอัตโนมัติ)";
        }

        // 6. Also wire directly onto TheUnknownType1..3.prefab if present
        string[] unknownPrefabs =
        {
            "Assets/Organ/Models/Prefab/Enemy/Boss/The Unknown/TheUnknownType1.prefab",
            "Assets/Organ/Models/Prefab/Enemy/Boss/The Unknown/TheUnknownType2.prefab",
            "Assets/Organ/Models/Prefab/Enemy/Boss/The Unknown/TheUnknownType3.prefab"
        };

        for (int i = 0; i < unknownPrefabs.Length; i++)
        {
            if (!File.Exists(unknownPrefabs[i])) continue;
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(unknownPrefabs[i]);
            if (prefabRoot != null)
            {
                InstallClawRigOnTarget(
                    prefabRoot, matClawGlint, matClawTrail, matAirStreaks,
                    wavePrefab, sparkPrefab, false, out _, out _);
                PrefabUtility.SaveAsPrefabAsset(prefabRoot, unknownPrefabs[i]);
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        Debug.Log($"[VFXUnknownTrioClawBloodGenerator] Completed at '{RootDir}'. {summary}");
        EditorUtility.DisplayDialog(
            "The Unknown Trio — Razor Claw Air Scratch VFX",
            $"อัปเกรดเอฟเฟกต์ข่วนติดกรงเล็บพลังงาน 3 มิติ (ลบรอยเลือดออก) สำเร็จ 100%!\n\nPrefabs:\n- {WavePrefabPath}\n- {SparkPrefabPath}\n\n{summary}",
            "ตกลง");
    }

    // =========================================================================
    // PREFAB 1: VFX_AirScratch_WaveBurst.prefab (3D Curved Crescent Triple-Claw Arc)
    // =========================================================================

    private static GameObject BuildAirScratchWavePrefab(string path, Mesh clawArcMesh, Material matAirWave, Material matSparks)
    {
        GameObject root = new GameObject("VFX_AirScratch_WaveBurst");

        // Primary 3D curved razor claw arc
        ParticleSystem ps = CreateChildPS(root.transform, "L2B_Main_AirClawWave");
        var m = ps.main;
        m.duration = 0.34f; m.loop = false; m.playOnAwake = true;
        m.startLifetime = 0.28f; m.startSpeed = 4.2f; m.startSize = 2.15f;
        m.simulationSpace = ParticleSystemSimulationSpace.World;

        var em = ps.emission; em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
        var sh = ps.shape; sh.enabled = false;

        var rot = ps.rotationOverLifetime;
        rot.enabled = true; rot.separateAxes = true;
        rot.y = -480f * Mathf.Deg2Rad;

        var sz = ps.sizeOverLifetime; sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.72f), new Keyframe(0.32f, 1.08f), new Keyframe(1f, 1.24f)));

        var col = ps.colorOverLifetime; col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1f, 0.90f, 0.95f), 0f),
                new GradientColorKey(new Color(1f, 0.18f, 0.40f), 0.38f),
                new GradientColorKey(new Color(0.55f, 0.05f, 0.42f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(1f, 0.10f),
                new GradientAlphaKey(0.85f, 0.55f),
                new GradientAlphaKey(0f, 1f)
            });
        col.color = new ParticleSystem.MinMaxGradient(g);

        var ren = ps.GetComponent<ParticleSystemRenderer>();
        ren.renderMode = ParticleSystemRenderMode.Mesh;
        ren.mesh = clawArcMesh;
        ren.alignment = ParticleSystemRenderSpace.Local;
        ren.sharedMaterial = matAirWave;
        ren.shadowCastingMode = ShadowCastingMode.Off;

        // Luminous trailing plasma embers bursting along the slash arc
        ParticleSystem embers = CreateChildPS(root.transform, "L2B_Sub_PlasmaEmbers");
        var me = embers.main;
        me.duration = 0.45f; me.loop = false; me.playOnAwake = true;
        me.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.42f);
        me.startSpeed = new ParticleSystem.MinMaxCurve(5.5f, 11.5f);
        me.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.11f);
        me.simulationSpace = ParticleSystemSimulationSpace.World;
        var eme = embers.emission; eme.rateOverTime = 0f; eme.SetBursts(new[] { new ParticleSystem.Burst(0f, 18) });
        var she = embers.shape; she.enabled = true; she.shapeType = ParticleSystemShapeType.Cone; she.angle = 35f; she.radius = 0.45f;
        var rene = embers.GetComponent<ParticleSystemRenderer>();
        rene.renderMode = ParticleSystemRenderMode.Stretch; rene.velocityScale = 0.05f; rene.lengthScale = 3.8f;
        rene.sharedMaterial = matSparks; rene.shadowCastingMode = ShadowCastingMode.Off;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return saved;
    }

    // =========================================================================
    // PREFAB 2: VFX_ClawAirHit_SparkBurst.prefab (Clean Impact Flash + Sparks, No Blood)
    // =========================================================================

    private static GameObject BuildCleanImpactSparkPrefab(string path, Material matFlash, Material matSparks)
    {
        GameObject root = new GameObject("VFX_ClawAirHit_SparkBurst");

        // Crisp 4-point star impact flash
        ParticleSystem psFlash = CreateChildPS(root.transform, "L4A_Impact_RazorStarFlash");
        var mf = psFlash.main;
        mf.duration = 0.25f; mf.loop = false; mf.playOnAwake = true;
        mf.startLifetime = 0.22f; mf.startSpeed = 0f; mf.startSize = 2.1f;
        mf.startRotation = new ParticleSystem.MinMaxCurve(-25f * Mathf.Deg2Rad, 25f * Mathf.Deg2Rad);
        mf.simulationSpace = ParticleSystemSimulationSpace.World;
        var emf = psFlash.emission; emf.rateOverTime = 0f; emf.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
        var shf = psFlash.shape; shf.enabled = false;
        var szf = psFlash.sizeOverLifetime; szf.enabled = true;
        szf.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.25f), new Keyframe(0.28f, 1.15f), new Keyframe(1f, 0f)));
        var renf = psFlash.GetComponent<ParticleSystemRenderer>();
        renf.renderMode = ParticleSystemRenderMode.Billboard;
        renf.sharedMaterial = matFlash; renf.shadowCastingMode = ShadowCastingMode.Off;

        // High-speed crimson-gold impact sparks
        ParticleSystem psSparks = CreateChildPS(root.transform, "L4B_Impact_CrimsonGoldSparks");
        var ms = psSparks.main;
        ms.duration = 0.55f; ms.loop = false; ms.playOnAwake = true;
        ms.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.50f);
        ms.startSpeed = new ParticleSystem.MinMaxCurve(6.5f, 14.5f);
        ms.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.13f);
        ms.gravityModifier = 0.55f;
        ms.simulationSpace = ParticleSystemSimulationSpace.World;
        var ems = psSparks.emission; ems.rateOverTime = 0f; ems.SetBursts(new[] { new ParticleSystem.Burst(0f, 26) });
        var shs = psSparks.shape; shs.enabled = true; shs.shapeType = ParticleSystemShapeType.Cone; shs.angle = 50f; shs.radius = 0.14f;
        var cols = psSparks.colorOverLifetime; cols.enabled = true;
        Gradient gs = new Gradient();
        gs.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.92f, 0.72f), 0f), new GradientColorKey(new Color(1f, 0.20f, 0.45f), 0.55f), new GradientColorKey(new Color(0.55f, 0.06f, 0.42f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        cols.color = new ParticleSystem.MinMaxGradient(gs);
        var rens = psSparks.GetComponent<ParticleSystemRenderer>();
        rens.renderMode = ParticleSystemRenderMode.Stretch;
        rens.velocityScale = 0.055f; rens.lengthScale = 4.2f;
        rens.sharedMaterial = matSparks; rens.shadowCastingMode = ShadowCastingMode.Off;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return saved;
    }

    // =========================================================================
    // INSTALL LEFT & RIGHT CLAW RIGS ON THE UNKNOWN TRIO
    // =========================================================================

    private static void InstallClawRigOnTarget(
        GameObject target,
        Material matGlint,
        Material matTrail,
        Material matStreaks,
        GameObject wavePrefab,
        GameObject sparkPrefab,
        bool recordUndo,
        out Transform leftBone,
        out Transform rightBone)
    {
        Transform oldRig = target.transform.Find(RigRootName);
        if (oldRig != null)
        {
            if (recordUndo) Undo.DestroyObjectImmediate(oldRig.gameObject);
            else Object.DestroyImmediate(oldRig.gameObject);
        }

        GameObject rigRoot = new GameObject(RigRootName);
        if (recordUndo) Undo.RegisterCreatedObjectUndo(rigRoot, "Create Claw Air Scratch Rig");
        rigRoot.transform.SetParent(target.transform, false);

        BuildHandClawRig(rigRoot.transform, "LeftClawRig", matGlint, matTrail, matStreaks,
            out Transform leftRig, out ParticleSystem leftGlint, out TrailRenderer[] leftTrails, out ParticleSystem leftStreaks);
        BuildHandClawRig(rigRoot.transform, "RightClawRig", matGlint, matTrail, matStreaks,
            out Transform rightRig, out ParticleSystem rightGlint, out TrailRenderer[] rightTrails, out ParticleSystem rightStreaks);

        MMOUnknownTrioClawBloodVFX ctrl = target.GetComponent<MMOUnknownTrioClawBloodVFX>();
        if (ctrl == null)
            ctrl = recordUndo ? Undo.AddComponent<MMOUnknownTrioClawBloodVFX>(target) : target.AddComponent<MMOUnknownTrioClawBloodVFX>();

        if (recordUndo) Undo.RecordObject(ctrl, "Wire Razor Claw Air Scratch VFX");
        Animator anim = target.GetComponent<Animator>() ?? target.GetComponentInChildren<Animator>();
        leftBone = null;
        rightBone = null;
        MMOUnknownTrioClawBloodVFX.AutoFindClawBones(target.transform, anim, ref leftBone, ref rightBone);

        ctrl.targetAnimator = anim;
        ctrl.leftClawBone = leftBone;
        ctrl.rightClawBone = rightBone;
        ctrl.leftClawRig = leftRig;
        ctrl.rightClawRig = rightRig;
        ctrl.leftLayer1Glint = leftGlint;
        ctrl.rightLayer1Glint = rightGlint;
        ctrl.leftClawTrails = leftTrails;
        ctrl.rightClawTrails = rightTrails;
        ctrl.leftLayer3AirStreaks = leftStreaks;
        ctrl.rightLayer3AirStreaks = rightStreaks;
        ctrl.airScratchWaveBurstPrefab = wavePrefab;
        ctrl.clawHitSparkBurstPrefab = sparkPrefab;
        ctrl.enableAutoAnimatorSync = true;

        if (recordUndo) EditorUtility.SetDirty(ctrl);
    }

    private static void BuildHandClawRig(
        Transform parent, string name, Material matGlint, Material matTrail, Material matStreaks,
        out Transform rigTr, out ParticleSystem glintPs, out TrailRenderer[] trails, out ParticleSystem streaksPs)
    {
        GameObject rigGo = new GameObject(name);
        rigGo.transform.SetParent(parent, false);
        rigTr = rigGo.transform;

        // Layer 1: 4-Point Crimson-Rose Star Glint
        glintPs = CreateChildPS(rigTr, "L1_Anticipation_ClawCrimsonGlint");
        var m1 = glintPs.main;
        m1.duration = 0.26f; m1.loop = false; m1.playOnAwake = false;
        m1.startLifetime = 0.24f; m1.startSpeed = 0f; m1.startSize = 0.95f;
        m1.simulationSpace = ParticleSystemSimulationSpace.Local;
        var em1 = glintPs.emission; em1.rateOverTime = 0f; em1.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
        var sh1 = glintPs.shape; sh1.enabled = false;
        var rot1 = glintPs.rotationOverLifetime; rot1.enabled = true; rot1.z = 120f * Mathf.Deg2Rad;
        var sz1 = glintPs.sizeOverLifetime; sz1.enabled = true;
        sz1.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.2f), new Keyframe(0.32f, 1.18f), new Keyframe(1f, 0f)));
        var ren1 = glintPs.GetComponent<ParticleSystemRenderer>();
        ren1.renderMode = ParticleSystemRenderMode.Billboard;
        ren1.sharedMaterial = matGlint; ren1.shadowCastingMode = ShadowCastingMode.Off;

        // Layer 2A: 3 Silky-Smooth Parallel Razor Claw Trails (-0.14, 0.0, +0.14)
        float[] fingerOffsets = { -0.14f, 0.0f, 0.14f };
        trails = new TrailRenderer[3];
        AnimationCurve wCurve = new AnimationCurve(
            new Keyframe(0f, 0.16f), new Keyframe(0.35f, 0.09f), new Keyframe(0.75f, 0.025f), new Keyframe(1f, 0f));
        Gradient tg = new Gradient();
        tg.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1f, 0.92f, 0.96f), 0f),
                new GradientColorKey(new Color(1f, 0.18f, 0.40f), 0.42f),
                new GradientColorKey(new Color(0.48f, 0.05f, 0.36f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(1f, 0f),
                new GradientAlphaKey(0.80f, 0.50f),
                new GradientAlphaKey(0f, 1f)
            });

        for (int i = 0; i < 3; i++)
        {
            GameObject tGo = new GameObject($"ClawFingerTrail_{i + 1}");
            tGo.transform.SetParent(rigTr, false);
            tGo.transform.localPosition = new Vector3(fingerOffsets[i], 0f, 0f);
            TrailRenderer tr = tGo.AddComponent<TrailRenderer>();
            tr.time = 0.24f;
            tr.minVertexDistance = 0.025f;
            tr.numCornerVertices = 4;
            tr.numCapVertices = 4;
            tr.widthCurve = wCurve;
            tr.colorGradient = tg;
            tr.sharedMaterial = matTrail;
            tr.shadowCastingMode = ShadowCastingMode.Off;
            tr.receiveShadows = false;
            tr.emitting = false;
            trails[i] = tr;
        }

        // Layer 3: Luminous Air-Tear Wind Streaks
        streaksPs = CreateChildPS(rigTr, "L3_Secondary_AirTearWindStreaks");
        var m3 = streaksPs.main;
        m3.duration = 1.0f; m3.loop = true; m3.playOnAwake = false;
        m3.startLifetime = new ParticleSystem.MinMaxCurve(0.20f, 0.38f);
        m3.startSpeed = new ParticleSystem.MinMaxCurve(4.0f, 8.5f);
        m3.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.12f);
        m3.simulationSpace = ParticleSystemSimulationSpace.World;
        var em3 = streaksPs.emission; em3.rateOverTime = 60f;
        var sh3 = streaksPs.shape; sh3.enabled = true; sh3.shapeType = ParticleSystemShapeType.Sphere; sh3.radius = 0.22f;
        var col3 = streaksPs.colorOverLifetime; col3.enabled = true;
        Gradient g3 = new Gradient();
        g3.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.90f, 0.94f), 0f), new GradientColorKey(new Color(1f, 0.18f, 0.42f), 0.55f), new GradientColorKey(new Color(0.55f, 0.06f, 0.42f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        col3.color = new ParticleSystem.MinMaxGradient(g3);
        var ren3 = streaksPs.GetComponent<ParticleSystemRenderer>();
        ren3.renderMode = ParticleSystemRenderMode.Stretch;
        ren3.velocityScale = 0.05f;
        ren3.lengthScale = 4.2f;
        ren3.sharedMaterial = matStreaks;
        ren3.shadowCastingMode = ShadowCastingMode.Off;
    }

    // =========================================================================
    // HELPERS
    // =========================================================================

    private static GameObject FindUnknownTrioOrSelection(GameObject selected)
    {
        if (selected != null && selected.scene.IsValid())
            return selected;

        Animator[] anims = Object.FindObjectsByType<Animator>(FindObjectsSortMode.None);
        for (int i = 0; i < anims.Length; i++)
        {
            if (anims[i] == null) continue;
            string n = anims[i].gameObject.name.ToLowerInvariant();
            string c = anims[i].runtimeAnimatorController != null ? anims[i].runtimeAnimatorController.name.ToLowerInvariant() : string.Empty;
            if (n.Contains("unknown") || n.Contains("demonboss4") || c.Contains("demonboss4"))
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

    private static Material CreateOrUpdateParticleMaterial(string assetPath, Texture2D tex, Color baseColor)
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
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 2f);
        if (mat.HasProperty("_ColorMode")) mat.SetFloat("_ColorMode", 0f);
        if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)BlendMode.One);
        if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
        if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", (int)CullMode.Off);

        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.EnableKeyword("_BLENDMODE_ADD");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.DisableKeyword("_ALPHATEST_ON");
        mat.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(mat);
        return mat;
    }
}
#endif
