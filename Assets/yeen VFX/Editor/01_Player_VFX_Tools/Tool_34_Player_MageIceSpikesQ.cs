#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// One-Click AAA VFX Generator for Mage Skill Q:
/// Arcane Frost Nova &amp; Erupting 2-Ring 3D Ice Spires (4 Layers)
/// Menu: VFX Mentor/34. สร้างเอฟเฟกต์จอมเวทย์สกิล Q แท่นน้ำแข็งพุ่งแทงรอบตัว 4 เลเยอร์ (Mage Ice Spikes Q)
/// </summary>
public static class VFXMageIceSpikesGenerator
{
    private const string RootDir = "Assets/yeen VFX/03_VFX_Prefabs_And_Assets/Generated_VFX/VFX_MageIceSpikesQ";
    private const string TexDir = RootDir + "/Textures";
    private const string MatDir = RootDir + "/Materials";
    private const string MeshDir = RootDir + "/Meshes";
    private const string AnticipationPrefabPath = RootDir + "/VFX_IceSkillQ_FrostAnticipation.prefab";
    private const string BurstPrefabPath = RootDir + "/VFX_IceSkillQ_EruptionBurst.prefab";

    [MenuItem("VFX Mentor/34. สร้างเอฟเฟกต์จอมเวทย์สกิล Q แท่นน้ำแข็งพุ่งแทงรอบตัว 4 เลเยอร์ (Mage Ice Spikes Q)")]
    public static void GenerateAndInstallMageIceSpikesQ()
    {
        EnsureDirectories();

        // 1. Procedural Frost Textures (4 PNG files)
        Texture2D texRune = SavePngAndImport(MMOMageIceSpikesSkillVFX.GenerateFrostRuneAndCracksTexture(512), TexDir + "/T_FrostRuneAndCracks.png");
        Texture2D texShock = SavePngAndImport(MMOMageIceSpikesSkillVFX.GenerateGlacialShockwaveRingTexture(256), TexDir + "/T_GlacialShockwaveRing.png");
        Texture2D texSpark = SavePngAndImport(MMOMageIceSpikesSkillVFX.GenerateFrostSparkGlowTexture(128), TexDir + "/T_FrostSparkGlow.png");
        Texture2D texMist = SavePngAndImport(MMOMageIceSpikesSkillVFX.GenerateSubZeroMistCloudTexture(256), TexDir + "/T_SubZeroMistCloud.png");

        // 2. Procedural 3D Meshes (Jagged Hexagonal Ice Spire: 13 verts / 18 tris, pivot at base + Ice Crystal Shard)
        Mesh spireMesh = SaveMeshAsset(
            MMOMageIceSpikesSkillVFX.CreateJaggedIceSpire3DMesh("Mesh_JaggedIceSpire3D"),
            MeshDir + "/Mesh_JaggedIceSpire3D.asset");
        Mesh shardMesh = SaveMeshAsset(
            MMOMageIceSpikesSkillVFX.CreateIceCrystalShard3DMesh("Mesh_IceCrystalShard3D"),
            MeshDir + "/Mesh_IceCrystalShard3D.asset");

        // 3. Unity 6 URP Materials (Additive HDR Cull=Off, Alpha Blend Mist, and URP Lit + Emission Ice)
        Material matRune = CreateOrUpdateParticleMaterial(
            MatDir + "/M_FrostRuneCircleHDR.mat", texRune, true,
            new Color(0.24f * 4.2f, 0.82f * 4.2f, 1f * 4.2f, 1f));
        Material matStreaks = CreateOrUpdateParticleMaterial(
            MatDir + "/M_FrostWindStreaksHDR.mat", texSpark, true,
            new Color(0.86f * 4.6f, 0.96f * 4.6f, 1f * 4.6f, 1f));
        Material matShockwave = CreateOrUpdateParticleMaterial(
            MatDir + "/M_SubZeroShockwaveHDR.mat", texShock, true,
            new Color(0.18f * 3.6f, 0.56f * 3.6f, 1f * 3.6f, 1f));
        Material matMist = CreateOrUpdateParticleMaterial(
            MatDir + "/M_GlacialMistAlpha.mat", texMist, false,
            new Color(0.68f, 0.92f, 1f, 0.56f));
        Material matSpireLit = CreateOrUpdateGlacialIceLitMaterial(
            MatDir + "/M_GlacialIceSpire3D.mat");

        // 4. Build & Save Prefabs (Prefab 1: Anticipation, Prefab 2: Eruption Burst)
        GameObject anticipationPrefab = BuildFrostAnticipationPrefab(AnticipationPrefabPath, matRune);
        GameObject burstPrefab = BuildEruptionBurstPrefab(BurstPrefabPath, shardMesh, matSpireLit, matStreaks, matShockwave, matMist);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 5. Auto-find selected Mage/Character or Tag "Player" in scene and wire MMOMageIceSpikesSkillVFX
        GameObject target = FindMageOrPlayerSelection(Selection.activeGameObject);
        string summary;

        if (target != null && target.scene.IsValid())
        {
            MMOMageIceSpikesSkillVFX ctrl = target.GetComponent<MMOMageIceSpikesSkillVFX>();
            if (ctrl == null) ctrl = Undo.AddComponent<MMOMageIceSpikesSkillVFX>(target);

            Undo.RecordObject(ctrl, "Wire Mage Ice Spikes Skill Q VFX");
            ctrl.frostAnticipationPrefab = anticipationPrefab;
            ctrl.eruptionBurstPrefab = burstPrefab;
            ctrl.jaggedIceSpireMesh = spireMesh;
            ctrl.glacialIceSpireMaterial = matSpireLit;
            ctrl.targetAnimator = target.GetComponent<Animator>() ?? target.GetComponentInChildren<Animator>();
            EditorUtility.SetDirty(ctrl);

            Selection.activeGameObject = target;
            summary = $"ติดตั้งบน '{target.name}' ในฉากสำเร็จ 100%!\nกด Play แล้วกดปุ่ม [Q] เพื่อชมวงเวทย์น้ำแข็งและแท่นน้ำแข็ง 3 มิติ 20 แท่งพุ่งทะลวงรอบตัวทันที!";
        }
        else
        {
            summary = "สร้าง 3D Ice Spire Mesh, Ice Shard Mesh, Textures 4 ใบ และ Prefabs 2 ชิ้นครบแล้ว!\n(คลิกเลือกตัวละครจอมเวทย์ใน Hierarchy แล้วกดเมนู 34 อีกครั้งเพื่อติดตั้งอัตโนมัติ)";
        }

        Debug.Log($"[VFXMageIceSpikesGenerator] Completed at '{RootDir}'. {summary}");
        EditorUtility.DisplayDialog(
            "Mage Skill Q — Arcane Frost Nova & Erupting Ice Spires VFX",
            $"สร้างเอฟเฟกต์จอมเวทย์สกิล Q แท่นน้ำแข็งพุ่งแทงรอบตัว 4 เลเยอร์สำเร็จ 100%!\n\nโฟลเดอร์:\n{RootDir}\n\n{summary}",
            "ตกลง");
    }

    // =========================================================================
    // PREFAB 1: VFX_IceSkillQ_FrostAnticipation.prefab (Layer 1)
    // =========================================================================

    private static GameObject BuildFrostAnticipationPrefab(string path, Material matRune)
    {
        GameObject root = new GameObject("VFX_IceSkillQ_FrostAnticipation");
        ParticleSystem ps = CreateChildPS(root.transform, "L1_Anticipation_FrostRuneCircle");
        var m = ps.main;
        m.duration = 1.50f; m.loop = false; m.playOnAwake = true;
        m.startLifetime = 1.45f; m.startSpeed = 0f; m.startSize = 8.4f;
        m.simulationSpace = ParticleSystemSimulationSpace.Local;

        var em = ps.emission; em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
        var sh = ps.shape; sh.enabled = false;

        var rot = ps.rotationOverLifetime;
        rot.enabled = true; rot.separateAxes = true;
        rot.y = 45f * Mathf.Deg2Rad;
        rot.z = 45f * Mathf.Deg2Rad;

        var sz = ps.sizeOverLifetime; sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.25f), new Keyframe(0.12f, 1.02f), new Keyframe(0.85f, 1.05f), new Keyframe(1f, 0.92f)));

        var col = ps.colorOverLifetime; col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(0.55f, 0.95f, 1f), 0f), new GradientColorKey(new Color(0.20f, 0.72f, 1f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.10f), new GradientAlphaKey(0.88f, 0.78f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(g);

        var ren = ps.GetComponent<ParticleSystemRenderer>();
        ren.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        ren.sharedMaterial = matRune;
        ren.shadowCastingMode = ShadowCastingMode.Off;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return saved;
    }

    // =========================================================================
    // PREFAB 2: VFX_IceSkillQ_EruptionBurst.prefab (Layer 3A, 3B, 4A, 4B)
    // =========================================================================

    private static GameObject BuildEruptionBurstPrefab(
        string path, Mesh shardMesh, Material matSpireLit, Material matStreaks, Material matShockwave, Material matMist)
    {
        GameObject root = new GameObject("VFX_IceSkillQ_EruptionBurst");

        // Layer 3A: Bouncing 3D Ice Shards (Mesh, World, Donut R=2.6, Gravity 2.1, Burst 34, Collision3D Bounce 0.52 / Dampen 0.22)
        ParticleSystem ps3a = CreateChildPS(root.transform, "L3A_Secondary_BouncingIceShards");
        var m3a = ps3a.main;
        m3a.duration = 1.65f; m3a.loop = false; m3a.playOnAwake = true;
        m3a.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.45f);
        m3a.startSpeed = new ParticleSystem.MinMaxCurve(5.5f, 11.2f);
        m3a.startSize = new ParticleSystem.MinMaxCurve(0.55f, 1.25f);
        m3a.startRotation3D = true;
        m3a.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m3a.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m3a.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m3a.gravityModifier = 2.1f;
        m3a.simulationSpace = ParticleSystemSimulationSpace.World;
        var em3a = ps3a.emission; em3a.rateOverTime = 0f; em3a.SetBursts(new[] { new ParticleSystem.Burst(0f, 34) });
        var sh3a = ps3a.shape; sh3a.enabled = true; sh3a.shapeType = ParticleSystemShapeType.Donut; sh3a.radius = 2.6f; sh3a.donutRadius = 0.42f; sh3a.rotation = new Vector3(-90f, 0f, 0f);
        var rot3a = ps3a.rotationOverLifetime; rot3a.enabled = true; rot3a.separateAxes = true;
        rot3a.x = new ParticleSystem.MinMaxCurve(-300f * Mathf.Deg2Rad, 300f * Mathf.Deg2Rad);
        rot3a.y = new ParticleSystem.MinMaxCurve(-340f * Mathf.Deg2Rad, 340f * Mathf.Deg2Rad);
        rot3a.z = new ParticleSystem.MinMaxCurve(-260f * Mathf.Deg2Rad, 260f * Mathf.Deg2Rad);
        var col3a = ps3a.collision;
        col3a.enabled = true; col3a.type = ParticleSystemCollisionType.World; col3a.mode = ParticleSystemCollisionMode.Collision3D;
        col3a.bounce = 0.52f; col3a.dampen = 0.22f;
        var ren3a = ps3a.GetComponent<ParticleSystemRenderer>();
        ren3a.renderMode = ParticleSystemRenderMode.Mesh; ren3a.mesh = shardMesh; ren3a.sharedMaterial = matSpireLit;

        // Layer 3B: Frost Wind Streaks (Stretched Billboard, Circle R=2.8, Vel 0.055, Len 4.2, HDR 4.6x, Burst 42)
        ParticleSystem ps3b = CreateChildPS(root.transform, "L3B_Secondary_FrostWindStreaks");
        var m3b = ps3b.main;
        m3b.duration = 0.85f; m3b.loop = false; m3b.playOnAwake = true;
        m3b.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.55f);
        m3b.startSpeed = new ParticleSystem.MinMaxCurve(9.5f, 16.5f);
        m3b.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
        m3b.simulationSpace = ParticleSystemSimulationSpace.World;
        var em3b = ps3b.emission; em3b.rateOverTime = 0f; em3b.SetBursts(new[] { new ParticleSystem.Burst(0f, 42) });
        var sh3b = ps3b.shape; sh3b.enabled = true; sh3b.shapeType = ParticleSystemShapeType.Circle; sh3b.radius = 2.8f; sh3b.rotation = new Vector3(-90f, 0f, 0f);
        var col3b = ps3b.colorOverLifetime; col3b.enabled = true;
        Gradient g3b = new Gradient();
        g3b.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.45f, 0.90f, 1f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        col3b.color = new ParticleSystem.MinMaxGradient(g3b);
        var ren3b = ps3b.GetComponent<ParticleSystemRenderer>();
        ren3b.renderMode = ParticleSystemRenderMode.Stretch; ren3b.velocityScale = 0.055f; ren3b.lengthScale = 4.2f;
        ren3b.sharedMaterial = matStreaks; ren3b.shadowCastingMode = ShadowCastingMode.Off;

        // Layer 4A: Sub-Zero Shockwave (Horizontal Billboard, Size 9.5, Deep Blue HDR 3.6x, Burst 2)
        ParticleSystem ps4a = CreateChildPS(root.transform, "L4A_Impact_SubZeroShockwave");
        var m4a = ps4a.main;
        m4a.duration = 0.70f; m4a.loop = false; m4a.playOnAwake = true;
        m4a.startLifetime = 0.52f; m4a.startSpeed = 0f; m4a.startSize = 9.5f;
        m4a.simulationSpace = ParticleSystemSimulationSpace.Local;
        var em4a = ps4a.emission; em4a.rateOverTime = 0f;
        em4a.SetBursts(new[] { new ParticleSystem.Burst(0f, 1), new ParticleSystem.Burst(0.08f, 1) });
        var sh4a = ps4a.shape; sh4a.enabled = false;
        var sz4a = ps4a.sizeOverLifetime; sz4a.enabled = true;
        sz4a.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.22f), new Keyframe(0.55f, 1.05f), new Keyframe(1f, 1.32f)));
        var col4a = ps4a.colorOverLifetime; col4a.enabled = true;
        Gradient g4a = new Gradient();
        g4a.SetKeys(
            new[] { new GradientColorKey(new Color(0.55f, 0.92f, 1f), 0f), new GradientColorKey(new Color(0.12f, 0.42f, 0.98f), 1f) },
            new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.65f, 0.45f), new GradientAlphaKey(0f, 1f) });
        col4a.color = new ParticleSystem.MinMaxGradient(g4a);
        var ren4a = ps4a.GetComponent<ParticleSystemRenderer>();
        ren4a.renderMode = ParticleSystemRenderMode.HorizontalBillboard; ren4a.sharedMaterial = matShockwave; ren4a.shadowCastingMode = ShadowCastingMode.Off;

        // Layer 4B: Lingering Glacial Mist (Billboard, Alpha Blend, Circle R=3.2, Gravity -0.15, Burst 24)
        ParticleSystem ps4b = CreateChildPS(root.transform, "L4B_Residual_GlacialMist");
        var m4b = ps4b.main;
        m4b.duration = 2.0f; m4b.loop = false; m4b.playOnAwake = true;
        m4b.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.85f);
        m4b.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.8f);
        m4b.startSize = new ParticleSystem.MinMaxCurve(1.4f, 2.5f);
        m4b.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m4b.gravityModifier = -0.15f;
        m4b.simulationSpace = ParticleSystemSimulationSpace.World;
        var em4b = ps4b.emission; em4b.rateOverTime = 0f; em4b.SetBursts(new[] { new ParticleSystem.Burst(0f, 24) });
        var sh4b = ps4b.shape; sh4b.enabled = true; sh4b.shapeType = ParticleSystemShapeType.Circle; sh4b.radius = 3.2f; sh4b.rotation = new Vector3(-90f, 0f, 0f);
        var col4b = ps4b.colorOverLifetime; col4b.enabled = true;
        Gradient g4b = new Gradient();
        g4b.SetKeys(
            new[] { new GradientColorKey(new Color(0.76f, 0.95f, 1f), 0f), new GradientColorKey(new Color(0.45f, 0.78f, 0.98f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.60f, 0.22f), new GradientAlphaKey(0f, 1f) });
        col4b.color = new ParticleSystem.MinMaxGradient(g4b);
        var ren4b = ps4b.GetComponent<ParticleSystemRenderer>();
        ren4b.renderMode = ParticleSystemRenderMode.Billboard; ren4b.sharedMaterial = matMist; ren4b.shadowCastingMode = ShadowCastingMode.Off;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return saved;
    }

    // =========================================================================
    // HELPERS
    // =========================================================================

    private static GameObject FindMageOrPlayerSelection(GameObject selected)
    {
        if (selected != null && selected.scene.IsValid())
            return selected;

        try
        {
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            if (player != null) return player;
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

    private static Material CreateOrUpdateGlacialIceLitMaterial(string assetPath)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
        if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, assetPath); }
        else mat.shader = shader;

        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.42f, 0.86f, 1f, 1f));
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.92f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.15f);
        if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", new Color(0.24f * 1.85f, 0.78f * 1.85f, 1f * 1.85f, 1f));
        mat.EnableKeyword("_EMISSION");
        EditorUtility.SetDirty(mat);
        return mat;
    }
}
#endif
