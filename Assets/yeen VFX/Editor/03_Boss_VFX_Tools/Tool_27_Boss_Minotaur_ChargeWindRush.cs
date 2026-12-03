#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// One-Click AAA VFX Generator for minotaur1:
/// Bull Charge &amp; Aerodynamic Wind-Rush VFX (4 Layers) synced to "run"
/// Menu: VFX Mentor/27. สร้างเอฟเฟกต์พุ่งชนมีลมผ่านตัว 4 เลเยอร์ (minotaur1 - run)
/// </summary>
public static class VFXMinotaurChargeWindGenerator
{
    private const string RootDir = "Assets/yeen VFX/03_VFX_Prefabs_And_Assets/Generated_VFX/VFX_MinotaurChargeWind";
    private const string TexDir = RootDir + "/Textures";
    private const string MatDir = RootDir + "/Materials";
    private const string MeshDir = RootDir + "/Meshes";
    private const string CollisionPrefabPath = RootDir + "/VFX_MinotaurCharge_CollisionImpact.prefab";

    [MenuItem("VFX Mentor/27. สร้างเอฟเฟกต์พุ่งชนมีลมผ่านตัว 4 เลเยอร์ (minotaur1 - run)")]
    public static void GenerateMinotaurChargeWindVFX()
    {
        EnsureDirectories();

        // 1. Procedural Textures (4 files at exact required resolutions)
        Texture2D texWindStreak = CreateAndSaveWindStreakTexture(TexDir + "/T_ChargeWindStreak.png");
        Texture2D texSonicRing = CreateAndSaveSonicWindRingTexture(TexDir + "/T_SonicWindRing.png");
        Texture2D texAeroCone = CreateAndSaveAeroWindConeTexture(TexDir + "/T_AeroWindCone.png");
        Texture2D texHoofDust = CreateAndSaveHoofDustTexture(TexDir + "/T_ChargeHoofDust.png");

        // 2. Procedural 3D Meshes (32-segment +Z Aerodynamic Wind Cone + Unit Quad)
        Mesh windConeMesh = CreateAndSaveAeroWindConeMesh(MeshDir + "/Mesh_AerodynamicWindCone.asset");
        Mesh unitQuadMesh = CreateAndSaveUnitQuadMesh(MeshDir + "/Mesh_SonicRingQuad.asset");

        // 3. Unity 6 URP Materials (Additive HDR Cull=Off, Alpha Blend)
        Material matWindStreak = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Charge_WindStreakHDR.mat", texWindStreak, true, Color.white);
        Material matSonicRing = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Charge_SonicRingHDR.mat", texSonicRing, true, Color.white);
        Material matAeroCone = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Charge_AeroWindConeHDR.mat", texAeroCone, true, Color.white);
        Material matHoofDust = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Charge_HoofDustAlpha.mat", texHoofDust, false, new Color(0.58f, 0.48f, 0.38f, 0.78f));

        // 4. Build Layer 4 Collision Impact Prefab
        GameObject collisionPrefab = BuildChargeCollisionImpactPrefab(
            CollisionPrefabPath, unitQuadMesh, matSonicRing, matWindStreak);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 5. Auto-find minotaur1 (or selected object in Hierarchy), clean old setup, and mount Layers 1-3 + Controller
        GameObject targetMinotaur = FindMinotaurInScene(Selection.activeGameObject);
        string summary;
        if (targetMinotaur != null && targetMinotaur.scene.IsValid())
        {
            CleanupOldChargeSetup(targetMinotaur);

            MMOMinotaurChargeRushVFX controller = Undo.AddComponent<MMOMinotaurChargeRushVFX>(targetMinotaur);
            Undo.RecordObject(controller, "Wire Minotaur Bull Charge Wind-Rush VFX");

            controller.targetAnimator = targetMinotaur.GetComponent<Animator>() ?? targetMinotaur.GetComponentInChildren<Animator>();
            controller.chargeCollisionImpactPrefab = collisionPrefab;

            // Create Pivot_FrontChargeOrigin ahead of Minotaur's horns
            GameObject frontPivot = new GameObject("Pivot_FrontChargeOrigin");
            Undo.RegisterCreatedObjectUndo(frontPivot, "Create Pivot_FrontChargeOrigin");
            frontPivot.transform.SetParent(targetMinotaur.transform, false);
            frontPivot.transform.localPosition = new Vector3(0f, 1.45f, 1.15f);
            frontPivot.transform.localRotation = Quaternion.identity;
            controller.frontChargePivot = frontPivot.transform;

            // Mount Layers 1, 2, 3A on Pivot_FrontChargeOrigin & Layer 3B at Hoof level
            controller.layer1SonicBreakBurst = BuildLayer1SonicBreakBurst(frontPivot.transform, unitQuadMesh, matSonicRing);
            controller.layer2BodyWindSlipstream = BuildLayer2BodyWindSlipstream(frontPivot.transform, matWindStreak);
            controller.layer3AFrontWindCone = BuildLayer3AFrontWindCone(frontPivot.transform, windConeMesh, matAeroCone);
            controller.layer3BHoofDustTrail = BuildLayer3BHoofDustTrail(targetMinotaur.transform, matHoofDust);

            EditorUtility.SetDirty(controller);
            summary = $"ติดตั้งระบบลมพุ่งชน 4 เลเยอร์บน '{targetMinotaur.name}' สำเร็จ 100%!\nซิงก์ท่า: run / Run / Charge\n\nกด Play แล้วกดปุ่ม C ค้างเพื่อทดสอบลมแหวกอากาศผ่านลำตัวทันที!";
        }
        else
        {
            summary = "สร้าง 3D Wind Cone Mesh, Textures 4 ใบ และ Prefab ครบแล้ว!\n(คลิกเลือก minotaur1 ใน Hierarchy แล้วกดเมนูนี้อีกครั้งเพื่อติดตั้งอัตโนมัติ)";
        }

        Debug.Log($"[VFXMinotaurChargeWindGenerator] Generated at '{RootDir}'. {summary}");
        EditorUtility.DisplayDialog(
            "minotaur1 — Bull Charge & Wind-Rush VFX (4 Layers)",
            $"สร้างเอฟเฟกต์พุ่งชนมีลมผ่านตัว 4 เลเยอร์สำเร็จ 100%!\n\nPrefab:\n{CollisionPrefabPath}\n\n{summary}",
            "ตกลง");
    }

    // =========================================================================
    // LAYER 1, 2, 3 MOUNTED PARTICLE SYSTEMS
    // =========================================================================

    private static ParticleSystem BuildLayer1SonicBreakBurst(Transform parent, Mesh quadMesh, Material matSonicRing)
    {
        GameObject go = new GameObject("L1_Anticipation_SonicWindBreak");
        Undo.RegisterCreatedObjectUndo(go, "Create L1 Sonic Wind Break");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(0f, 0f, 0.35f);

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.duration = 0.40f;
        main.loop = false;
        main.startLifetime = 0.34f;
        main.startSpeed = 0f;
        main.startSize = 3.2f;
        main.startColor = new Color(0.76f * 4.2f, 0.94f * 4.2f, 1f * 4.2f, 1f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.playOnAwake = false;

        var em = ps.emission;
        em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });

        var sh = ps.shape;
        sh.enabled = false;

        var sz = ps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.25f),
            new Keyframe(0.35f, 1.05f),
            new Keyframe(1f, 1.65f)));

        var col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(0.92f, 0.98f, 1f), 0f), new GradientColorKey(new Color(0.35f, 0.78f, 1f), 1f) },
            new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.75f, 0.45f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(g);

        var ren = ps.GetComponent<ParticleSystemRenderer>();
        ren.renderMode = ParticleSystemRenderMode.Mesh;
        ren.mesh = quadMesh;
        ren.alignment = ParticleSystemRenderSpace.Local;
        ren.sharedMaterial = matSonicRing;

        return ps;
    }

    private static ParticleSystem BuildLayer2BodyWindSlipstream(Transform parent, Material matWindStreak)
    {
        GameObject go = new GameObject("L2_Main_BodyWindSlipstream");
        Undo.RegisterCreatedObjectUndo(go, "Create L2 Body Wind Slipstream");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(0f, 0f, 0.15f);
        go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f); // Streams backward over shoulders & body!

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.duration = 1f;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.20f, 0.34f);
        main.startSpeed = 0.5f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.28f);
        main.startColor = new Color(0.76f * 4.2f, 0.92f * 4.2f, 1f * 4.2f, 1f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 240;
        main.playOnAwake = false;

        var em = ps.emission;
        em.rateOverTime = 75f;

        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Donut;
        sh.radius = 0.85f;
        sh.donutRadius = 0.25f;

        // Local +Z velocity ensures Donut particles stream cleanly backward over Minotaur's body!
        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.Local;
        vel.z = new ParticleSystem.MinMaxCurve(14f, 22f);

        var col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(0.92f, 0.98f, 1f), 0f), new GradientColorKey(new Color(0.38f, 0.82f, 1f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.95f, 0.18f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(g);

        var ren = ps.GetComponent<ParticleSystemRenderer>();
        ren.renderMode = ParticleSystemRenderMode.Stretch;
        ren.velocityScale = 0.055f;
        ren.lengthScale = 5.2f;
        ren.sharedMaterial = matWindStreak;

        return ps;
    }

    private static ParticleSystem BuildLayer3AFrontWindCone(Transform parent, Mesh windConeMesh, Material matAeroCone)
    {
        GameObject go = new GameObject("L3A_Secondary_FrontWindCone");
        Undo.RegisterCreatedObjectUndo(go, "Create L3A Front Wind Cone");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(0f, 0f, 0.25f);

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.duration = 1f;
        main.loop = true;
        main.startLifetime = 0.36f;
        main.startSpeed = 0f;
        main.startSize = 1.45f;
        main.startColor = new Color(0.48f * 3.4f, 0.86f * 3.4f, 1f * 3.4f, 0.85f);
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.playOnAwake = false;

        var em = ps.emission;
        em.rateOverTime = 6f;

        var sh = ps.shape;
        sh.enabled = false;

        var rot = ps.rotationOverLifetime;
        rot.enabled = true;
        rot.z = 360f * Mathf.Deg2Rad;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(0.75f, 0.94f, 1f), 0f), new GradientColorKey(new Color(0.30f, 0.78f, 1f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.82f, 0.28f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(g);

        var ren = ps.GetComponent<ParticleSystemRenderer>();
        ren.renderMode = ParticleSystemRenderMode.Mesh;
        ren.mesh = windConeMesh;
        ren.alignment = ParticleSystemRenderSpace.Local;
        ren.sharedMaterial = matAeroCone;

        return ps;
    }

    private static ParticleSystem BuildLayer3BHoofDustTrail(Transform parent, Material matHoofDust)
    {
        GameObject go = new GameObject("L3B_Secondary_HoofDustTrail");
        Undo.RegisterCreatedObjectUndo(go, "Create L3B Hoof Dust Trail");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(0f, 0.16f, -0.35f);

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.duration = 1f;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.15f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.85f, 1.65f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new Color(0.62f, 0.52f, 0.42f, 0.72f);
        main.gravityModifier = -0.10f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 140;
        main.playOnAwake = false;

        var em = ps.emission;
        em.rateOverTime = 24f;

        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Box;
        sh.scale = new Vector3(1.15f, 0.22f, 0.95f);

        var sz = ps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.55f),
            new Keyframe(0.5f, 1.25f),
            new Keyframe(1f, 1.80f)));

        var col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(0.66f, 0.56f, 0.46f), 0f), new GradientColorKey(new Color(0.42f, 0.36f, 0.30f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.72f, 0.18f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(g);

        var ren = ps.GetComponent<ParticleSystemRenderer>();
        ren.renderMode = ParticleSystemRenderMode.Billboard;
        ren.sharedMaterial = matHoofDust;

        return ps;
    }

    // =========================================================================
    // LAYER 4 PREFAB: HEAVY CHARGE COLLISION SHOCKWAVE
    // =========================================================================

    private static GameObject BuildChargeCollisionImpactPrefab(
        string prefabPath,
        Mesh quadMesh,
        Material matSonicRing,
        Material matWindStreak)
    {
        GameObject root = new GameObject("VFX_MinotaurCharge_CollisionImpact");

        // Layer 4A: Collision Ring (Mesh Quad, Alignment = Local, Size 4.4, HDR 4.4x, Burst 2)
        GameObject l4a = new GameObject("L4A_Impact_CollisionRing");
        l4a.transform.SetParent(root.transform, false);
        ParticleSystem ps4a = l4a.AddComponent<ParticleSystem>();
        var m4a = ps4a.main;
        m4a.duration = 0.50f;
        m4a.loop = false;
        m4a.startLifetime = 0.40f;
        m4a.startSpeed = 0f;
        m4a.startSize = 4.4f;
        m4a.startColor = new Color(1f * 4.4f, 0.62f * 4.4f, 0.14f * 4.4f, 1f);
        m4a.playOnAwake = true;

        var em4a = ps4a.emission;
        em4a.rateOverTime = 0f;
        em4a.SetBursts(new[]
        {
            new ParticleSystem.Burst(0.00f, 1),
            new ParticleSystem.Burst(0.05f, 1)
        });

        var sh4a = ps4a.shape;
        sh4a.enabled = false;

        var sz4a = ps4a.sizeOverLifetime;
        sz4a.enabled = true;
        sz4a.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.18f),
            new Keyframe(0.35f, 0.95f),
            new Keyframe(1f, 1.48f)));

        var col4a = ps4a.colorOverLifetime;
        col4a.enabled = true;
        Gradient g4a = new Gradient();
        g4a.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.88f, 0.52f), 0f), new GradientColorKey(new Color(1f, 0.36f, 0.06f), 1f) },
            new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.75f, 0.45f), new GradientAlphaKey(0f, 1f) });
        col4a.color = new ParticleSystem.MinMaxGradient(g4a);

        var ren4a = ps4a.GetComponent<ParticleSystemRenderer>();
        ren4a.renderMode = ParticleSystemRenderMode.Mesh;
        ren4a.mesh = quadMesh;
        ren4a.alignment = ParticleSystemRenderSpace.Local;
        ren4a.sharedMaterial = matSonicRing;

        // Layer 4B: Collision Sparks (Stretched Billboard, Hemisphere, Burst 26)
        GameObject l4b = new GameObject("L4B_Impact_CollisionSparks");
        l4b.transform.SetParent(root.transform, false);
        ParticleSystem ps4b = l4b.AddComponent<ParticleSystem>();
        var m4b = ps4b.main;
        m4b.duration = 0.70f;
        m4b.loop = false;
        m4b.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.58f);
        m4b.startSpeed = new ParticleSystem.MinMaxCurve(8f, 16f);
        m4b.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.28f);
        m4b.startColor = new Color(1f * 4.5f, 0.65f * 4.5f, 0.16f * 4.5f, 1f);
        m4b.gravityModifier = 0.85f;
        m4b.simulationSpace = ParticleSystemSimulationSpace.World;
        m4b.playOnAwake = true;

        var em4b = ps4b.emission;
        em4b.rateOverTime = 0f;
        em4b.SetBursts(new[] { new ParticleSystem.Burst(0f, 26) });

        var sh4b = ps4b.shape;
        sh4b.shapeType = ParticleSystemShapeType.Hemisphere;
        sh4b.radius = 0.45f;

        var ren4b = ps4b.GetComponent<ParticleSystemRenderer>();
        ren4b.renderMode = ParticleSystemRenderMode.Stretch;
        ren4b.velocityScale = 0.05f;
        ren4b.lengthScale = 3.8f;
        ren4b.sharedMaterial = matWindStreak;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    // =========================================================================
    // PROCEDURAL 3D MESHES & 4 TEXTURES
    // =========================================================================

    private static Mesh CreateAndSaveAeroWindConeMesh(string assetPath)
    {
        Mesh generated = MMOMinotaurChargeRushVFX.CreateAerodynamicWindConeMesh("Mesh_AerodynamicWindCone", 32);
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

    private static Mesh CreateAndSaveUnitQuadMesh(string assetPath)
    {
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
        Mesh mesh = existing != null ? existing : new Mesh();
        mesh.Clear();
        mesh.name = "Mesh_SonicRingQuad";
        mesh.vertices = new[]
        {
            new Vector3(-0.5f, -0.5f, 0f),
            new Vector3( 0.5f, -0.5f, 0f),
            new Vector3( 0.5f,  0.5f, 0f),
            new Vector3(-0.5f,  0.5f, 0f)
        };
        mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
        mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        if (existing == null) AssetDatabase.CreateAsset(mesh, assetPath);
        else EditorUtility.SetDirty(mesh);
        return mesh;
    }

    private static Texture2D CreateAndSaveWindStreakTexture(string path)
    {
        const int w = 256, h = 64;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[w * h];

        for (int y = 0; y < h; y++)
        {
            float dy = Mathf.Abs(((y + 0.5f) / h) - 0.5f) * 2f;
            float coreY = Mathf.Pow(Mathf.Clamp01(1f - dy), 2.8f);
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w;
                float taper = Mathf.SmoothStep(0f, 0.18f, u) * Mathf.SmoothStep(1f, 0.12f, u);
                float alpha = Mathf.Clamp01(coreY * taper * 1.45f);
                pixels[y * w + x] = new Color(0.94f, 0.98f, 1f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return SavePngAndImport(tex, path);
    }

    private static Texture2D CreateAndSaveSonicWindRingTexture(string path)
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
                float ring = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(r - 0.78f) / 0.11f), 2.2f);
                float inner = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(r - 0.60f) / 0.12f), 2.0f) * 0.45f;
                float alpha = Mathf.Clamp01(ring + inner) * (r <= 1f ? 1f : 0f);
                pixels[y * size + x] = new Color(0.95f, 0.99f, 1f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return SavePngAndImport(tex, path);
    }

    private static Texture2D CreateAndSaveAeroWindConeTexture(string path)
    {
        const int size = 256;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[size * size];

        for (int y = 0; y < size; y++)
        {
            float v = (y + 0.5f) / size; // 0 base -> 1 tip
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size;
                float spiral = 0.5f + 0.5f * Mathf.Sin((u * 6f + v * 3.5f) * Mathf.PI * 2f);
                spiral = Mathf.Pow(spiral, 1.8f);
                float n = 0.65f + 0.35f * Mathf.PerlinNoise(u * 8f + 2f, v * 8f + 4f);
                float vFade = Mathf.SmoothStep(0f, 0.25f, v) * Mathf.SmoothStep(1f, 0.85f, v);
                float alpha = Mathf.Clamp01((0.18f + 0.82f * spiral) * n * vFade);
                pixels[y * size + x] = new Color(0.88f, 0.96f, 1f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return SavePngAndImport(tex, path, TextureWrapMode.Repeat);
    }

    private static Texture2D CreateAndSaveHoofDustTexture(string path)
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
                float mask = Mathf.Pow(Mathf.Clamp01(1f - r), 1.6f);
                float fbm = Mathf.PerlinNoise(x * 0.035f + 1f, y * 0.035f + 5f) * 0.65f +
                            Mathf.PerlinNoise(x * 0.09f + 7f, y * 0.09f + 2f) * 0.35f;
                float alpha = Mathf.Clamp01(mask * (0.45f + fbm * 0.85f));
                pixels[y * size + x] = new Color(0.95f, 0.90f, 0.85f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return SavePngAndImport(tex, path);
    }

    private static Texture2D SavePngAndImport(Texture2D tex, string assetPath, TextureWrapMode wrapMode = TextureWrapMode.Clamp)
    {
        File.WriteAllBytes(assetPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer != null)
        {
            importer.alphaIsTransparency = true;
            importer.wrapMode = wrapMode;
            importer.mipmapEnabled = true;
            importer.SaveAndReimport();
        }

        return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
    }

    // =========================================================================
    // URP MATERIALS & SCENE HELPERS
    // =========================================================================

    private static Material CreateOrUpdateParticleMaterial(string matPath, Texture2D mainTex, bool additive, Color baseColor)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                        ?? Shader.Find("Particles/Standard Unlit")
                        ?? Shader.Find("Sprites/Default");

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

    private static GameObject FindMinotaurInScene(GameObject currentSelection)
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
            if (goName.Contains("minotaur") || ctrlName.Contains("minotaur"))
                return a.gameObject;
        }
        return null;
    }

    private static void CleanupOldChargeSetup(GameObject target)
    {
        MMOMinotaurChargeRushVFX[] old = target.GetComponents<MMOMinotaurChargeRushVFX>();
        for (int i = 0; i < old.Length; i++)
            Undo.DestroyObjectImmediate(old[i]);

        Transform oldPivot = target.transform.Find("Pivot_FrontChargeOrigin");
        if (oldPivot != null)
            Undo.DestroyObjectImmediate(oldPivot.gameObject);

        Transform oldDust = target.transform.Find("L3B_Secondary_HoofDustTrail");
        if (oldDust != null)
            Undo.DestroyObjectImmediate(oldDust.gameObject);
    }

    private static void EnsureDirectories()
    {
        string[] dirs = { RootDir, TexDir, MatDir, MeshDir };
        for (int i = 0; i < dirs.Length; i++)
            if (!Directory.Exists(dirs[i])) Directory.CreateDirectory(dirs[i]);
    }
}
#endif
