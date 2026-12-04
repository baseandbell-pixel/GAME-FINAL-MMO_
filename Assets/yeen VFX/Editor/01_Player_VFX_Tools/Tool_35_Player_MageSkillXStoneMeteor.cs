#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// One-Click AAA VFX Generator for Mage Skill X:
/// Celestial Stone Meteor Coalesce &amp; Wind-Plunge VFX (1 Giant + 4 Orbiting Satellites, 4 Prefabs)
/// Menu: VFX Mentor/35. สร้างเอฟเฟกต์จอมเวทย์สกิล X รวบเศษหินบนฟ้าเป็นอุกกาบาตยักษ์ 1+4 ลูก (Mage Skill X Stone Meteor)
/// </summary>
public static class VFXMageSkillXStoneMeteorGenerator
{
    private const string RootDir = "Assets/yeen VFX/03_VFX_Prefabs_And_Assets/Generated_VFX/VFX_MageSkillXStoneMeteor";
    private const string TexDir = RootDir + "/Textures";
    private const string MatDir = RootDir + "/Materials";
    private const string MeshDir = RootDir + "/Meshes";

    private const string PrefabWarningPath = RootDir + "/VFX_SkillX_GroundWarning.prefab";
    private const string PrefabGatherPath  = RootDir + "/VFX_SkillX_SkyDebrisGather.prefab";
    private const string PrefabClusterPath = RootDir + "/VFX_SkillX_StoneMeteorCluster.prefab";
    private const string PrefabImpactPath  = RootDir + "/VFX_SkillX_StoneCraterImpact.prefab";

    [MenuItem("VFX Mentor/35. สร้างเอฟเฟกต์จอมเวทย์สกิล X รวบเศษหินบนฟ้าเป็นอุกกาบาตยักษ์ 1+4 ลูก (Mage Skill X Stone Meteor)")]
    public static void GenerateAndInstallMageSkillXStoneMeteor()
    {
        EnsureDirectories();

        // 1. Procedural Textures (512x512 Voronoi Granite + Normal Map + 5 VFX Textures)
        Texture2D rawGranite = MMOMageSkillXStoneMeteorVFX.GenerateNaturalGraniteStoneTexture(512);
        Texture2D rawGraniteNormal = MMOMageSkillXStoneMeteorVFX.GenerateGraniteNormalMapFromAlbedo(rawGranite, 3.6f);
        Texture2D texGranite = SavePngAndImport(rawGranite, TexDir + "/T_NaturalGraniteStone.png", false);
        Texture2D texGraniteNormal = SavePngAndImport(rawGraniteNormal, TexDir + "/T_NaturalGraniteStone_Normal.png", true);
        Texture2D texWarning = SavePngAndImport(MMOMageSkillXStoneMeteorVFX.GenerateStoneWarningCircleTexture(512), TexDir + "/T_StoneWarningCircle.png", false);
        Texture2D texWindStreaks = SavePngAndImport(MMOMageSkillXStoneMeteorVFX.GenerateWindRushStreaksTexture(256), TexDir + "/T_WindRushStreaks.png", false);
        Texture2D texShock = SavePngAndImport(MMOMageSkillXStoneMeteorVFX.GenerateSeismicShockRingTexture(256), TexDir + "/T_SeismicShockRing.png", false);
        Texture2D texDust = SavePngAndImport(MMOMageSkillXStoneMeteorVFX.GenerateStoneDustCloudTexture(256), TexDir + "/T_StoneDustCloud.png", false);
        Texture2D texTrailGlow = SavePngAndImport(MMOMageSkillXStoneMeteorVFX.GenerateWindTrailGlowTexture(128), TexDir + "/T_WindTrailGlow.png", false);

        // 2. Procedural 3D Meshes (Sculpted Faceted Stone Meteor + 32-seg Wind Cone with Vertex Alpha Fade)
        Mesh stoneMesh = SaveMeshAsset(
            MMOMageSkillXStoneMeteorVFX.CreateNaturalStoneMeteor3DMesh("Mesh_NaturalStoneMeteor3D"),
            MeshDir + "/Mesh_NaturalStoneMeteor3D.asset");
        Mesh windConeMesh = SaveMeshAsset(
            MMOMageSkillXStoneMeteorVFX.CreatePlungeWindCone3DMesh("Mesh_StonePlungeWindCone3D", 32),
            MeshDir + "/Mesh_StonePlungeWindCone3D.asset");

        // 3. Unity 6 URP Materials (URP Lit Natural Granite + Normal Map, Additive HDR Cull=Off, Alpha Blend Dust)
        Material matStoneLit = CreateOrUpdateNaturalStoneLitMaterial(MatDir + "/M_NaturalStoneMeteor.mat", texGranite, texGraniteNormal);
        Material matWarning = CreateOrUpdateParticleMaterial(MatDir + "/M_StoneWarningCircleHDR.mat", texWarning, true, new Color(0.96f * 3.0f, 0.78f * 3.0f, 0.42f * 3.0f, 1f));
        Material matWindCone = CreateOrUpdateParticleMaterial(MatDir + "/M_PlungeWindConeHDR.mat", texWindStreaks, true, new Color(0.92f * 2.6f, 0.95f * 2.6f, 1f * 2.6f, 0.85f));
        Material matWindTrail = CreateOrUpdateParticleMaterial(MatDir + "/M_WindTrailHDR.mat", texTrailGlow, true, new Color(0.94f * 2.8f, 0.96f * 2.8f, 1f * 2.8f, 0.88f));
        Material matSeismic = CreateOrUpdateParticleMaterial(MatDir + "/M_SeismicShockwaveHDR.mat", texShock, true, new Color(0.95f * 3.4f, 0.82f * 3.4f, 0.56f * 3.4f, 1f));
        Material matDust = CreateOrUpdateParticleMaterial(MatDir + "/M_StoneDustAlpha.mat", texDust, false, new Color(0.52f, 0.46f, 0.40f, 0.72f));

        // 4. Build & Save all 4 Prefabs
        GameObject prefabWarning = BuildGroundWarningPrefab(PrefabWarningPath, matWarning);
        GameObject prefabGather  = BuildSkyDebrisGatherPrefab(PrefabGatherPath, stoneMesh, matStoneLit, matSeismic);
        GameObject prefabCluster = BuildMeteorClusterPrefab(PrefabClusterPath, stoneMesh, windConeMesh, matStoneLit, matWindTrail, matWindCone);
        GameObject prefabImpact  = BuildCraterImpactPrefab(PrefabImpactPath, stoneMesh, matStoneLit, matSeismic, matDust);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 5. Auto-find selected GameObject or Tag "Player" and wire MMOMageSkillXStoneMeteorVFX
        GameObject target = FindMageOrPlayerSelection(Selection.activeGameObject);
        string summary;

        if (target != null && target.scene.IsValid())
        {
            MMOMageSkillXStoneMeteorVFX ctrl = target.GetComponent<MMOMageSkillXStoneMeteorVFX>();
            if (ctrl == null) ctrl = Undo.AddComponent<MMOMageSkillXStoneMeteorVFX>(target);

            Undo.RecordObject(ctrl, "Wire Mage Skill X Stone Meteor VFX");
            ctrl.groundWarningPrefab = prefabWarning;
            ctrl.skyDebrisGatherPrefab = prefabGather;
            ctrl.stoneMeteorClusterPrefab = prefabCluster;
            ctrl.stoneCraterImpactPrefab = prefabImpact;
            ctrl.targetAnimator = target.GetComponent<Animator>() ?? target.GetComponentInChildren<Animator>();
            EditorUtility.SetDirty(ctrl);

            Selection.activeGameObject = target;
            summary = $"ติดตั้งบน '{target.name}' ในฉากสำเร็จ 100%!\nกด Play แล้วกดปุ่ม [X] เพื่อชมการรวบเศษหินบนฟ้าเป็นอุกกาบาตหินยักษ์ 1+4 ลูกพุ่งชนพื้นทันที!";
        }
        else
        {
            summary = "สร้าง 3D Stone Mesh, 3D Wind Cone Mesh, Textures 6 ใบ และ Prefabs ทั้ง 4 ชิ้นครบแล้ว!\n(คลิกเลือกตัวละครจอมเวทย์ใน Hierarchy แล้วกดเมนู 35 อีกครั้งเพื่อติดตั้งอัตโนมัติ)";
        }

        Debug.Log($"[VFXMageSkillXStoneMeteorGenerator] Completed at '{RootDir}'. {summary}");
        EditorUtility.DisplayDialog(
            "Mage Skill X — Celestial Stone Meteor VFX (1+4 Meteors)",
            $"สร้างเอฟเฟกต์จอมเวทย์สกิล X รวบเศษหินบนฟ้าเป็นอุกกาบาตยักษ์ 1+4 ลูกสำเร็จ 100%!\n\nโฟลเดอร์:\n{RootDir}\n\n{summary}",
            "ตกลง");
    }

    // =========================================================================
    // PREFAB 1: VFX_SkillX_GroundWarning.prefab
    // =========================================================================

    private static GameObject BuildGroundWarningPrefab(string path, Material matWarning)
    {
        GameObject root = new GameObject("VFX_SkillX_GroundWarning");
        ParticleSystem ps = CreateChildPS(root.transform, "L1A_Anticipation_GroundTarget");
        var m = ps.main;
        m.duration = 1.6f; m.loop = false; m.playOnAwake = true;
        m.startLifetime = 1.45f; m.startSpeed = 0f; m.startSize = 6.2f;
        var em = ps.emission; em.rateOverTime = 0f; em.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
        var sh = ps.shape; sh.enabled = false;
        var rot = ps.rotationOverLifetime; rot.enabled = true; rot.separateAxes = true;
        rot.y = 95f * Mathf.Deg2Rad; rot.z = 95f * Mathf.Deg2Rad;
        var col = ps.colorOverLifetime; col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(0.96f, 0.80f, 0.45f), 0f), new GradientColorKey(new Color(1f, 0.90f, 0.62f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.92f, 0.14f), new GradientAlphaKey(0.85f, 0.82f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(g);
        var ren = ps.GetComponent<ParticleSystemRenderer>();
        ren.renderMode = ParticleSystemRenderMode.HorizontalBillboard; ren.sharedMaterial = matWarning; ren.shadowCastingMode = ShadowCastingMode.Off;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return saved;
    }

    // =========================================================================
    // PREFAB 2: VFX_SkillX_SkyDebrisGather.prefab
    // =========================================================================

    private static GameObject BuildSkyDebrisGatherPrefab(string path, Mesh stoneMesh, Material matStoneLit, Material matRing)
    {
        GameObject root = new GameObject("VFX_SkillX_SkyDebrisGather");

        // L1B: Shrinking Sky Gravity Wind Ring (Size 7.5, Curve 1.25 -> 0.35 -> 0.05)
        ParticleSystem psRing = CreateChildPS(root.transform, "L1B_SkyGravityWindRing");
        var mr = psRing.main; mr.duration = 1.25f; mr.loop = false; mr.playOnAwake = true; mr.startLifetime = 1.15f; mr.startSpeed = 0f; mr.startSize = 7.5f;
        var emr = psRing.emission; emr.rateOverTime = 0f; emr.SetBursts(new[] { new ParticleSystem.Burst(0f, 1), new ParticleSystem.Burst(0.28f, 1) });
        var sh = psRing.shape; sh.enabled = false;
        var szr = psRing.sizeOverLifetime; szr.enabled = true;
        szr.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 1.25f), new Keyframe(0.55f, 0.35f), new Keyframe(1f, 0.05f)));
        var rotr = psRing.rotationOverLifetime; rotr.enabled = true; rotr.separateAxes = true; rotr.y = 260f * Mathf.Deg2Rad; rotr.z = 260f * Mathf.Deg2Rad;
        var renr = psRing.GetComponent<ParticleSystemRenderer>();
        renr.renderMode = ParticleSystemRenderMode.HorizontalBillboard; renr.sharedMaterial = matRing; renr.shadowCastingMode = ShadowCastingMode.Off;

        // L1B: Coalescing Stone Chunks (Sphere R=5.5, Start Speed = -6.8 inward suction!)
        ParticleSystem psChunks = CreateChildPS(root.transform, "L1B_CoalescingStoneChunks");
        var mc = psChunks.main; mc.duration = 1.15f; mc.loop = false; mc.playOnAwake = true;
        mc.startLifetime = 0.85f; mc.startSpeed = -6.8f; mc.startSize = new ParticleSystem.MinMaxCurve(0.45f, 1.05f);
        mc.startRotation3D = true;
        mc.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        mc.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        mc.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        var emc = psChunks.emission; emc.rateOverTime = 28f;
        var shc = psChunks.shape; shc.enabled = true; shc.shapeType = ParticleSystemShapeType.Sphere; shc.radius = 5.5f;
        var renc = psChunks.GetComponent<ParticleSystemRenderer>();
        renc.renderMode = ParticleSystemRenderMode.Mesh; renc.mesh = stoneMesh; renc.sharedMaterial = matStoneLit;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return saved;
    }

    // =========================================================================
    // PREFAB 3: VFX_SkillX_StoneMeteorCluster.prefab (1 Giant + 4 Satellites + Wind Cone & Trails)
    // =========================================================================

    private static GameObject BuildMeteorClusterPrefab(
        string path, Mesh stoneMesh, Mesh windConeMesh, Material matStoneLit, Material matWindTrail, Material matWindCone)
    {
        GameObject root = new GameObject("VFX_SkillX_StoneMeteorCluster");

        // L2A: Giant Stone Meteor (Scale 2.35)
        GameObject giant = new GameObject("L2A_Main_GiantStoneMeteor");
        giant.transform.SetParent(root.transform, false);
        giant.transform.localScale = Vector3.one * 2.35f;
        giant.AddComponent<MeshFilter>().sharedMesh = stoneMesh;
        giant.AddComponent<MeshRenderer>().sharedMaterial = matStoneLit;

        TrailRenderer[] allTrails = new TrailRenderer[5];
        allTrails[0] = CreateWindTrail(giant.transform, "L3A_GiantMeteorWindTrail", 1.85f, matWindTrail);

        // L2B: 4 Orbiting Satellite Stone Meteors (Scale 0.92, R=2.65, 90 deg apart)
        GameObject orbitRing = new GameObject("L2B_Main_SatelliteOrbitRing");
        orbitRing.transform.SetParent(root.transform, false);
        Transform[] satTransforms = new Transform[4];

        for (int i = 0; i < 4; i++)
        {
            float ang = i * 90f * Mathf.Deg2Rad;
            GameObject sat = new GameObject($"SatelliteStoneMeteor_{i + 1}");
            sat.transform.SetParent(orbitRing.transform, false);
            sat.transform.localPosition = new Vector3(Mathf.Cos(ang) * 2.65f, 0f, Mathf.Sin(ang) * 2.65f);
            sat.transform.localScale = Vector3.one * 0.92f;
            sat.AddComponent<MeshFilter>().sharedMesh = stoneMesh;
            sat.AddComponent<MeshRenderer>().sharedMaterial = matStoneLit;
            satTransforms[i] = sat.transform;
            allTrails[1 + i] = CreateWindTrail(sat.transform, $"SatelliteWindTrail_{i + 1}", 0.65f, matWindTrail);
        }

        // L3B: 3D Plunge Wind Cone (Local, Alignment Local, Euler(90,0,0), RotZ 420 deg/s)
        ParticleSystem psCone = CreateChildPS(root.transform, "L3B_Secondary_PlungeWindCone");
        psCone.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        var mc = psCone.main; mc.duration = 1.0f; mc.loop = true; mc.playOnAwake = false;
        mc.startLifetime = 0.35f; mc.startSpeed = 0f; mc.startSize = 1.0f;
        mc.simulationSpace = ParticleSystemSimulationSpace.Local;
        var emc = psCone.emission; emc.rateOverTime = 8f;
        var shc = psCone.shape; shc.enabled = false;
        var rotc = psCone.rotationOverLifetime; rotc.enabled = true; rotc.z = 420f * Mathf.Deg2Rad;
        var renc = psCone.GetComponent<ParticleSystemRenderer>();
        renc.renderMode = ParticleSystemRenderMode.Mesh; renc.mesh = windConeMesh; renc.alignment = ParticleSystemRenderSpace.Local;
        renc.sharedMaterial = matWindCone; renc.shadowCastingMode = ShadowCastingMode.Off;

        // L3C: Passing Wind Streaks (Stretched Billboard, World, Donut R=2.4, Rate 65, Vel 0.055, Len 5.2)
        ParticleSystem psStreaks = CreateChildPS(root.transform, "L3C_Secondary_PassingWindStreaks");
        var ms = psStreaks.main; ms.duration = 1.0f; ms.loop = true; ms.playOnAwake = false;
        ms.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.42f); ms.startSpeed = new ParticleSystem.MinMaxCurve(10f, 18f);
        ms.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f); ms.simulationSpace = ParticleSystemSimulationSpace.World;
        var ems = psStreaks.emission; ems.rateOverTime = 65f;
        var shs = psStreaks.shape; shs.enabled = true; shs.shapeType = ParticleSystemShapeType.Donut; shs.radius = 2.4f; shs.donutRadius = 0.35f; shs.rotation = new Vector3(-90f, 0f, 0f);
        var rens = psStreaks.GetComponent<ParticleSystemRenderer>();
        rens.renderMode = ParticleSystemRenderMode.Stretch; rens.velocityScale = 0.055f; rens.lengthScale = 5.2f;
        rens.sharedMaterial = matWindTrail; rens.shadowCastingMode = ShadowCastingMode.Off;

        StoneMeteorClusterRunner runner = root.AddComponent<StoneMeteorClusterRunner>();
        runner.giantMeteorTransform = giant.transform;
        runner.satelliteOrbitRing = orbitRing.transform;
        runner.satelliteMeteors = satTransforms;
        runner.windTrails = allTrails;
        runner.plungeWindCone = psCone;
        runner.passingWindStreaks = psStreaks;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return saved;
    }

    // =========================================================================
    // PREFAB 4: VFX_SkillX_StoneCraterImpact.prefab
    // =========================================================================

    private static GameObject BuildCraterImpactPrefab(
        string path, Mesh stoneMesh, Material matStoneLit, Material matSeismic, Material matDust)
    {
        GameObject root = new GameObject("VFX_SkillX_StoneCraterImpact");

        // L4A: Seismic Shockwave (Horizontal Billboard, Size 9.2, Burst 2)
        ParticleSystem ps4a = CreateChildPS(root.transform, "L4A_Impact_SeismicShockwave");
        var m4a = ps4a.main; m4a.duration = 0.7f; m4a.loop = false; m4a.playOnAwake = true;
        m4a.startLifetime = 0.55f; m4a.startSpeed = 0f; m4a.startSize = 9.2f;
        var em4a = ps4a.emission; em4a.rateOverTime = 0f;
        em4a.SetBursts(new[] { new ParticleSystem.Burst(0f, 1), new ParticleSystem.Burst(0.08f, 1) });
        var sh4a = ps4a.shape; sh4a.enabled = false;
        var sz4a = ps4a.sizeOverLifetime; sz4a.enabled = true;
        sz4a.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.22f), new Keyframe(0.55f, 1.05f), new Keyframe(1f, 1.32f)));
        var col4a = ps4a.colorOverLifetime; col4a.enabled = true;
        Gradient g4a = new Gradient();
        g4a.SetKeys(
            new[] { new GradientColorKey(new Color(0.98f, 0.86f, 0.62f), 0f), new GradientColorKey(new Color(0.70f, 0.56f, 0.36f), 1f) },
            new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.65f, 0.45f), new GradientAlphaKey(0f, 1f) });
        col4a.color = new ParticleSystem.MinMaxGradient(g4a);
        var ren4a = ps4a.GetComponent<ParticleSystemRenderer>();
        ren4a.renderMode = ParticleSystemRenderMode.HorizontalBillboard; ren4a.sharedMaterial = matSeismic; ren4a.shadowCastingMode = ShadowCastingMode.Off;

        // L4B: Bouncing 3D Stone Debris (Cone 52, Gravity 2.4, Burst 28, Collision3D Bounce 0.50 / Dampen 0.25)
        ParticleSystem ps4b = CreateChildPS(root.transform, "L4B_Impact_BouncingStoneDebris");
        var m4b = ps4b.main; m4b.duration = 2.0f; m4b.loop = false; m4b.playOnAwake = true;
        m4b.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.9f); m4b.startSpeed = new ParticleSystem.MinMaxCurve(6.5f, 14.0f);
        m4b.startSize = new ParticleSystem.MinMaxCurve(0.45f, 1.10f); m4b.gravityModifier = 2.4f;
        m4b.startRotation3D = true;
        m4b.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m4b.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m4b.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m4b.simulationSpace = ParticleSystemSimulationSpace.World;
        var em4b = ps4b.emission; em4b.rateOverTime = 0f; em4b.SetBursts(new[] { new ParticleSystem.Burst(0f, 28) });
        var sh4b = ps4b.shape; sh4b.enabled = true; sh4b.shapeType = ParticleSystemShapeType.Cone; sh4b.angle = 52f; sh4b.radius = 1.1f; sh4b.rotation = new Vector3(-90f, 0f, 0f);
        var rot4b = ps4b.rotationOverLifetime; rot4b.enabled = true; rot4b.separateAxes = true;
        rot4b.x = new ParticleSystem.MinMaxCurve(-260f * Mathf.Deg2Rad, 260f * Mathf.Deg2Rad);
        rot4b.y = new ParticleSystem.MinMaxCurve(-280f * Mathf.Deg2Rad, 280f * Mathf.Deg2Rad);
        var col4b = ps4b.collision;
        col4b.enabled = true; col4b.type = ParticleSystemCollisionType.World; col4b.mode = ParticleSystemCollisionMode.Collision3D;
        col4b.bounce = 0.50f; col4b.dampen = 0.25f;
        var ren4b = ps4b.GetComponent<ParticleSystemRenderer>();
        ren4b.renderMode = ParticleSystemRenderMode.Mesh; ren4b.mesh = stoneMesh; ren4b.sharedMaterial = matStoneLit;

        // L4C: Stone Dust Cloud (Billboard, Alpha Blend, Gravity -0.18, Burst 24)
        ParticleSystem ps4c = CreateChildPS(root.transform, "L4C_Residual_StoneDustCloud");
        var m4c = ps4c.main; m4c.duration = 2.2f; m4c.loop = false; m4c.playOnAwake = true;
        m4c.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.1f); m4c.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 3.6f);
        m4c.startSize = new ParticleSystem.MinMaxCurve(1.8f, 3.5f); m4c.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m4c.gravityModifier = -0.18f; m4c.simulationSpace = ParticleSystemSimulationSpace.World;
        var em4c = ps4c.emission; em4c.rateOverTime = 0f; em4c.SetBursts(new[] { new ParticleSystem.Burst(0f, 24) });
        var sh4c = ps4c.shape; sh4c.enabled = true; sh4c.shapeType = ParticleSystemShapeType.Circle; sh4c.radius = 2.2f; sh4c.rotation = new Vector3(-90f, 0f, 0f);
        var col4c = ps4c.colorOverLifetime; col4c.enabled = true;
        Gradient g4c = new Gradient();
        g4c.SetKeys(
            new[] { new GradientColorKey(new Color(0.58f, 0.52f, 0.46f), 0f), new GradientColorKey(new Color(0.36f, 0.32f, 0.28f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.72f, 0.20f), new GradientAlphaKey(0f, 1f) });
        col4c.color = new ParticleSystem.MinMaxGradient(g4c);
        var ren4c = ps4c.GetComponent<ParticleSystemRenderer>();
        ren4c.renderMode = ParticleSystemRenderMode.Billboard; ren4c.sharedMaterial = matDust; ren4c.shadowCastingMode = ShadowCastingMode.Off;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return saved;
    }

    // =========================================================================
    // HELPERS
    // =========================================================================

    private static TrailRenderer CreateWindTrail(Transform parent, string name, float width, Material mat)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        TrailRenderer tr = go.AddComponent<TrailRenderer>();
        tr.time = 0.32f; tr.minVertexDistance = 0.08f;
        tr.widthCurve = new AnimationCurve(new Keyframe(0f, width), new Keyframe(0.55f, width * 0.45f), new Keyframe(1f, 0f));
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(0.95f, 0.97f, 1f), 0f), new GradientColorKey(new Color(0.58f, 0.60f, 0.64f), 1f) },
            new[] { new GradientAlphaKey(0.88f, 0f), new GradientAlphaKey(0f, 1f) });
        tr.colorGradient = g;
        tr.sharedMaterial = mat;
        tr.shadowCastingMode = ShadowCastingMode.Off; tr.receiveShadows = false;
        tr.emitting = false;
        return tr;
    }

    private static GameObject FindMageOrPlayerSelection(GameObject selected)
    {
        if (selected != null && selected.scene.IsValid())
            return selected;
        try
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) return p;
        }
        catch (UnityException) { }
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

    private static Texture2D SavePngAndImport(Texture2D rawTex, string assetPath, bool isNormalMap = false)
    {
        byte[] png = rawTex.EncodeToPNG();
        File.WriteAllBytes(assetPath, png);
        Object.DestroyImmediate(rawTex);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer != null)
        {
            importer.textureType = isNormalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.alphaIsTransparency = !isNormalMap;
            importer.wrapMode = isNormalMap || assetPath.Contains("Granite") ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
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

    private static Material CreateOrUpdateParticleMaterial(string assetPath, Texture2D tex, bool additive, Color baseColor)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                        ?? Shader.Find("Particles/Standard Unlit")
                        ?? Shader.Find("Sprites/Default");

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
        if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, assetPath); }
        else mat.shader = shader;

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

    private static Material CreateOrUpdateNaturalStoneLitMaterial(string assetPath, Texture2D texGranite, Texture2D texGraniteNormal)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
        if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, assetPath); }
        else mat.shader = shader;

        if (texGranite != null && mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", texGranite);
        if (texGraniteNormal != null && mat.HasProperty("_BumpMap"))
        {
            mat.SetTexture("_BumpMap", texGraniteNormal);
            if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", 1.65f);
            mat.EnableKeyword("_NORMALMAP");
        }
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.54f, 0.51f, 0.47f, 1f));
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.22f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.06f);
        mat.DisableKeyword("_EMISSION");
        EditorUtility.SetDirty(mat);
        return mat;
    }
}
#endif
