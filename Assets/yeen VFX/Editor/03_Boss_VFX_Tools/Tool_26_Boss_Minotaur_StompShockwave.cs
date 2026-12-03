#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// One-Click AAA VFX Generator for minotaur1:
/// Copper-Gold Stomp Shockwave VFX (4 Layers) synced to "attack4_kick" &amp; "attack5_kick"
/// Menu: VFX Mentor/26. สร้างเอฟเฟกต์กระทืบคลื่นช็อกเวฟสีทองแดง 4 เลเยอร์ (minotaur1 - attack4_kick/5_kick)
/// </summary>
public static class VFXMinotaurCopperShockwaveGenerator
{
    private const string RootDir = "Assets/yeen VFX/03_VFX_Prefabs_And_Assets/Generated_VFX/VFX_CopperStompShockwave";
    private const string TexDir = RootDir + "/Textures";
    private const string MatDir = RootDir + "/Materials";
    private const string MeshDir = RootDir + "/Meshes";
    private const string PrefabPath = RootDir + "/VFX_CopperStompShockwave.prefab";

    [MenuItem("VFX Mentor/26. สร้างเอฟเฟกต์กระทืบคลื่นช็อกเวฟสีทองแดง 4 เลเยอร์ (minotaur1 - attack4_kick/5_kick)")]
    public static void GenerateMinotaurCopperShockwaveVFX()
    {
        EnsureDirectories();

        // 1. Procedural Textures (4 files at exact required resolutions)
        Texture2D texShockwaveRing = CreateAndSaveCopperShockwaveRingTexture(TexDir + "/T_CopperShockwaveRing.png");
        Texture2D texRadialCracks = CreateAndSaveStompRadialCracksTexture(TexDir + "/T_StompRadialCracks.png");
        Texture2D texSparkGlow = CreateAndSaveCopperSparkGlowTexture(TexDir + "/T_CopperSparkGlow.png");
        Texture2D texDustWave = CreateAndSaveStompDustWaveTexture(TexDir + "/T_StompDustWave.png");

        // 2. Procedural 3D Debris Mesh (10 vertices, 16 triangular faces)
        Mesh debrisMesh = CreateAndSaveStompDebrisMesh(MeshDir + "/Mesh_StompDebris3D.asset");

        // 3. Unity 6 URP Materials (Additive HDR, Alpha Blend, URP Lit)
        Material matRadialCracks = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_CopperStomp_RadialCracksHDR.mat", texRadialCracks, true, Color.white);
        Material matShockwaveRing = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_CopperStomp_ShockwaveRingHDR.mat", texShockwaveRing, true, Color.white);
        Material matCopperSparks = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_CopperStomp_SparksHDR.mat", texSparkGlow, true, Color.white);
        Material matDustWave = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_CopperStomp_DustWaveAlpha.mat", texDustWave, false, new Color(0.62f, 0.48f, 0.36f, 0.82f));
        Material matDebris3D = CreateOrUpdateLitDebrisMaterial(
            MatDir + "/MAT_CopperStomp_GroundDebris3D.mat");

        // 4. Build 4-Layer Stomp Shockwave Prefab
        GameObject stompPrefab = BuildCopperStompPrefab(
            PrefabPath, debrisMesh, matRadialCracks, matShockwaveRing, matCopperSparks, matDebris3D, matDustWave);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 5. Auto-find minotaur1 (or selected object in Hierarchy) and wire MMOMinotaurStompShockwaveVFX
        GameObject targetMinotaur = FindMinotaurInScene(Selection.activeGameObject);
        string summary;
        if (targetMinotaur != null && targetMinotaur.scene.IsValid())
        {
            MMOMinotaurStompShockwaveVFX controller = targetMinotaur.GetComponent<MMOMinotaurStompShockwaveVFX>();
            if (controller == null)
                controller = Undo.AddComponent<MMOMinotaurStompShockwaveVFX>(targetMinotaur);

            Undo.RecordObject(controller, "Wire Copper-Gold Stomp Shockwave VFX on minotaur1");
            controller.stompShockwavePrefab = stompPrefab;
            controller.targetAnimator = targetMinotaur.GetComponent<Animator>() ?? targetMinotaur.GetComponentInChildren<Animator>();
            controller.enableAutoAnimatorSync = true;
            controller.stompSyncRules = new List<MMOMinotaurStompShockwaveVFX.StompAnimSyncRule>
            {
                new MMOMinotaurStompShockwaveVFX.StompAnimSyncRule
                {
                    animatorStateName = "attack4_kick",
                    layerIndex = 0,
                    triggerNormalizedTime = 0.45f,
                    useRightFoot = true
                },
                new MMOMinotaurStompShockwaveVFX.StompAnimSyncRule
                {
                    animatorStateName = "attack5_kick",
                    layerIndex = 0,
                    triggerNormalizedTime = 0.48f,
                    useRightFoot = false
                }
            };
            controller.AutoDetectFootBones();

            EditorUtility.SetDirty(controller);
            string rFoot = controller.rightFootBone != null ? controller.rightFootBone.name : "Root";
            string lFoot = controller.leftFootBone != null ? controller.leftFootBone.name : "Root";
            summary = $"ติดตั้งบน '{targetMinotaur.name}' สำเร็จ 100%!\nกระดูกเท้าที่ตรวจพบ: ขวา='{rFoot}' | ซ้าย='{lFoot}'\nซิงก์ท่า: attack4_kick (0.45) & attack5_kick (0.48)\n\nกด Play แล้วกดปุ่ม V เพื่อทดสอบคลื่นช็อกเวฟสีทองแดงทันที!";
        }
        else
        {
            summary = "สร้าง Mesh, Textures 4 ใบ, Materials และ Prefab ครบแล้ว!\n(คลิกเลือก minotaur1 ใน Hierarchy แล้วกดเมนูนี้อีกครั้งเพื่อติดตั้งอัตโนมัติ)";
        }

        Debug.Log($"[VFXMinotaurCopperShockwaveGenerator] Generated at '{RootDir}'. {summary}");
        EditorUtility.DisplayDialog(
            "minotaur1 — Copper-Gold Stomp Shockwave VFX (4 Layers)",
            $"สร้างเอฟเฟกต์กระทืบคลื่นช็อกเวฟสีทองแดง 4 เลเยอร์สำเร็จ 100%!\n\nPrefab:\n{PrefabPath}\n\n{summary}",
            "ตกลง");
    }

    // =========================================================================
    // 4-LAYER COPPER-GOLD STOMP SHOCKWAVE PREFAB
    // =========================================================================

    private static GameObject BuildCopperStompPrefab(
        string prefabPath,
        Mesh debrisMesh,
        Material matRadialCracks,
        Material matShockwaveRing,
        Material matCopperSparks,
        Material matDebris3D,
        Material matDustWave)
    {
        GameObject root = new GameObject("VFX_CopperStompShockwave");

        // ---------------------------------------------------------------------
        // LAYER 1: Anticipation / Foot Impact Flash & 12-Spoke Radial Ground Cracks (0.00s - 0.42s)
        // Horizontal Billboard, Start Size = 3.2, HDR Intensity 4.8x
        // ---------------------------------------------------------------------
        GameObject l1Obj = new GameObject("L1_Anticipation_FootFlashAndCracks");
        l1Obj.transform.SetParent(root.transform, false);
        l1Obj.transform.localPosition = new Vector3(0f, 0.04f, 0f);

        ParticleSystem ps1 = l1Obj.AddComponent<ParticleSystem>();
        var main1 = ps1.main;
        main1.duration = 0.45f;
        main1.loop = false;
        main1.startLifetime = 0.42f;
        main1.startSpeed = 0f;
        main1.startSize = 3.2f;
        main1.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main1.startColor = new Color(1f * 4.8f, 0.62f * 4.8f, 0.24f * 4.8f, 1f);
        main1.simulationSpace = ParticleSystemSimulationSpace.Local;
        main1.playOnAwake = true;

        var em1 = ps1.emission;
        em1.rateOverTime = 0f;
        em1.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });

        var sh1 = ps1.shape;
        sh1.enabled = false;

        var sz1 = ps1.sizeOverLifetime;
        sz1.enabled = true;
        sz1.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.45f),
            new Keyframe(0.18f, 1.05f),
            new Keyframe(1f, 1.18f)));

        var col1 = ps1.colorOverLifetime;
        col1.enabled = true;
        Gradient g1 = new Gradient();
        g1.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1f, 0.92f, 0.72f), 0f),
                new GradientColorKey(new Color(0.95f, 0.46f, 0.16f), 0.45f),
                new GradientColorKey(new Color(0.55f, 0.20f, 0.06f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(1f, 0f),
                new GradientAlphaKey(0.95f, 0.45f),
                new GradientAlphaKey(0f, 1f)
            });
        col1.color = new ParticleSystem.MinMaxGradient(g1);

        var ren1 = ps1.GetComponent<ParticleSystemRenderer>();
        ren1.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        ren1.sharedMaterial = matRadialCracks;

        // ---------------------------------------------------------------------
        // LAYER 2: Main Action / Expanding Copper-Gold Shockwave Ring (0.00s - 0.46s)
        // Horizontal Billboard, Start Size = 6.2, HDR 4.4x, 2 stacked bursts (0.00s & 0.06s)
        // ---------------------------------------------------------------------
        GameObject l2Obj = new GameObject("L2_Main_CopperShockwaveRings");
        l2Obj.transform.SetParent(root.transform, false);
        l2Obj.transform.localPosition = new Vector3(0f, 0.07f, 0f);

        ParticleSystem ps2 = l2Obj.AddComponent<ParticleSystem>();
        var main2 = ps2.main;
        main2.duration = 0.55f;
        main2.loop = false;
        main2.startLifetime = 0.46f;
        main2.startSpeed = 0f;
        main2.startSize = 6.2f;
        main2.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main2.startColor = new Color(1f * 4.4f, 0.58f * 4.4f, 0.22f * 4.4f, 1f);
        main2.simulationSpace = ParticleSystemSimulationSpace.Local;
        main2.playOnAwake = true;

        var em2 = ps2.emission;
        em2.rateOverTime = 0f;
        em2.SetBursts(new[]
        {
            new ParticleSystem.Burst(0.00f, 1),
            new ParticleSystem.Burst(0.06f, 1)
        });

        var sh2 = ps2.shape;
        sh2.enabled = false;

        var sz2 = ps2.sizeOverLifetime;
        sz2.enabled = true;
        sz2.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.12f),
            new Keyframe(0.32f, 0.82f),
            new Keyframe(1f, 1.38f)));

        var col2 = ps2.colorOverLifetime;
        col2.enabled = true;
        Gradient g2 = new Gradient();
        g2.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1f, 0.90f, 0.72f), 0f),   // Copper-white flash
                new GradientColorKey(new Color(0.95f, 0.48f, 0.16f), 0.45f), // Metallic copper-orange
                new GradientColorKey(new Color(0.58f, 0.22f, 0.06f), 1f)  // Deep burnished copper
            },
            new[]
            {
                new GradientAlphaKey(0.95f, 0f),
                new GradientAlphaKey(0.85f, 0.45f),
                new GradientAlphaKey(0f, 1f)
            });
        col2.color = new ParticleSystem.MinMaxGradient(g2);

        var ren2 = ps2.GetComponent<ParticleSystemRenderer>();
        ren2.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        ren2.sharedMaterial = matShockwaveRing;

        // ---------------------------------------------------------------------
        // LAYER 3A: Secondary / High-Velocity Copper Sparks
        // Stretched Billboard, World, Vel 0.055, Len 4.2, Gravity 1.1, Cone 65, Burst 28
        // ---------------------------------------------------------------------
        GameObject l3aObj = new GameObject("L3A_Secondary_CopperSparks");
        l3aObj.transform.SetParent(root.transform, false);
        l3aObj.transform.localPosition = new Vector3(0f, 0.12f, 0f);

        ParticleSystem ps3a = l3aObj.AddComponent<ParticleSystem>();
        var main3a = ps3a.main;
        main3a.duration = 0.85f;
        main3a.loop = false;
        main3a.startLifetime = new ParticleSystem.MinMaxCurve(0.38f, 0.78f);
        main3a.startSpeed = new ParticleSystem.MinMaxCurve(7.5f, 14.5f);
        main3a.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.26f);
        main3a.startColor = new Color(1f * 4.5f, 0.56f * 4.5f, 0.18f * 4.5f, 1f);
        main3a.gravityModifier = 1.1f;
        main3a.simulationSpace = ParticleSystemSimulationSpace.World;
        main3a.playOnAwake = true;

        var em3a = ps3a.emission;
        em3a.rateOverTime = 0f;
        em3a.SetBursts(new[] { new ParticleSystem.Burst(0.01f, 28) });

        var sh3a = ps3a.shape;
        sh3a.shapeType = ParticleSystemShapeType.Cone;
        sh3a.angle = 65f;
        sh3a.radius = 0.55f;
        sh3a.rotation = new Vector3(-90f, 0f, 0f);

        var col3a = ps3a.colorOverLifetime;
        col3a.enabled = true;
        Gradient g3a = new Gradient();
        g3a.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.88f, 0.62f), 0f), new GradientColorKey(new Color(0.85f, 0.30f, 0.06f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.85f, 0.55f), new GradientAlphaKey(0f, 1f) });
        col3a.color = new ParticleSystem.MinMaxGradient(g3a);

        var ren3a = ps3a.GetComponent<ParticleSystemRenderer>();
        ren3a.renderMode = ParticleSystemRenderMode.Stretch;
        ren3a.velocityScale = 0.055f;
        ren3a.lengthScale = 4.2f;
        ren3a.sharedMaterial = matCopperSparks;

        // ---------------------------------------------------------------------
        // LAYER 3B: Secondary / Bouncing 3D Ground Debris
        // Mesh (Mesh_StompDebris3D), World, Gravity 2.2, Burst 16, Collision3D Bounce 0.52 / Dampen 0.22
        // ---------------------------------------------------------------------
        GameObject l3bObj = new GameObject("L3B_Secondary_BouncingGroundDebris");
        l3bObj.transform.SetParent(root.transform, false);
        l3bObj.transform.localPosition = new Vector3(0f, 0.16f, 0f);

        ParticleSystem ps3b = l3bObj.AddComponent<ParticleSystem>();
        var main3b = ps3b.main;
        main3b.duration = 1.6f;
        main3b.loop = false;
        main3b.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.55f);
        main3b.startSpeed = new ParticleSystem.MinMaxCurve(5.8f, 11.8f);
        main3b.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.54f);
        main3b.startRotation3D = true;
        main3b.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main3b.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main3b.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main3b.gravityModifier = 2.2f;
        main3b.simulationSpace = ParticleSystemSimulationSpace.World;
        main3b.playOnAwake = true;

        var em3b = ps3b.emission;
        em3b.rateOverTime = 0f;
        em3b.SetBursts(new[] { new ParticleSystem.Burst(0.01f, 16) });

        var sh3b = ps3b.shape;
        sh3b.shapeType = ParticleSystemShapeType.Cone;
        sh3b.angle = 52f;
        sh3b.radius = 0.65f;
        sh3b.rotation = new Vector3(-90f, 0f, 0f);

        var col3b = ps3b.collision;
        col3b.enabled = true;
        col3b.type = ParticleSystemCollisionType.World;
        col3b.mode = ParticleSystemCollisionMode.Collision3D;
        col3b.bounce = 0.52f;
        col3b.dampen = 0.22f;
        col3b.radiusScale = 0.85f;
        col3b.collidesWith = ~(1 << 2);

        var rot3b = ps3b.rotationOverLifetime;
        rot3b.enabled = true;
        rot3b.separateAxes = true;
        rot3b.x = new ParticleSystem.MinMaxCurve(-6.5f, 6.5f);
        rot3b.y = new ParticleSystem.MinMaxCurve(-6.5f, 6.5f);
        rot3b.z = new ParticleSystem.MinMaxCurve(-6.5f, 6.5f);

        var sz3b = ps3b.sizeOverLifetime;
        sz3b.enabled = true;
        sz3b.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 1f),
            new Keyframe(0.76f, 1f),
            new Keyframe(1f, 0f)));

        var ren3b = ps3b.GetComponent<ParticleSystemRenderer>();
        ren3b.renderMode = ParticleSystemRenderMode.Mesh;
        ren3b.mesh = debrisMesh;
        ren3b.sharedMaterial = matDebris3D;
        ren3b.shadowCastingMode = ShadowCastingMode.On;

        // ---------------------------------------------------------------------
        // LAYER 4: Impact & Residual / Radial Dust Surge & Copper Afterglow (0.03s - 1.15s)
        // Billboard, Alpha Blend, Circle Radius 0.85, Burst 18
        // ---------------------------------------------------------------------
        GameObject l4Obj = new GameObject("L4_Residual_RadialDustSurge");
        l4Obj.transform.SetParent(root.transform, false);
        l4Obj.transform.localPosition = new Vector3(0f, 0.20f, 0f);

        ParticleSystem ps4 = l4Obj.AddComponent<ParticleSystem>();
        var main4 = ps4.main;
        main4.duration = 1.25f;
        main4.loop = false;
        main4.startLifetime = new ParticleSystem.MinMaxCurve(0.75f, 1.15f);
        main4.startSpeed = new ParticleSystem.MinMaxCurve(3.4f, 6.8f);
        main4.startSize = new ParticleSystem.MinMaxCurve(1.1f, 2.2f);
        main4.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main4.startColor = new Color(0.68f, 0.50f, 0.36f, 0.78f);
        main4.gravityModifier = -0.06f;
        main4.simulationSpace = ParticleSystemSimulationSpace.World;
        main4.playOnAwake = true;

        var em4 = ps4.emission;
        em4.rateOverTime = 0f;
        em4.SetBursts(new[] { new ParticleSystem.Burst(0.03f, 18) });

        var sh4 = ps4.shape;
        sh4.shapeType = ParticleSystemShapeType.Circle;
        sh4.radius = 0.85f;
        sh4.rotation = new Vector3(-90f, 0f, 0f);

        var lim4 = ps4.limitVelocityOverLifetime;
        lim4.enabled = true;
        lim4.dampen = 0.32f;
        lim4.limit = 1.1f;

        var sz4 = ps4.sizeOverLifetime;
        sz4.enabled = true;
        sz4.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.55f),
            new Keyframe(0.42f, 1.22f),
            new Keyframe(1f, 1.72f)));

        var col4 = ps4.colorOverLifetime;
        col4.enabled = true;
        Gradient g4 = new Gradient();
        g4.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(0.85f, 0.56f, 0.32f), 0f), // Warm copper afterglow tint
                new GradientColorKey(new Color(0.42f, 0.35f, 0.29f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.76f, 0.18f),
                new GradientAlphaKey(0f, 1f)
            });
        col4.color = new ParticleSystem.MinMaxGradient(g4);

        var ren4 = ps4.GetComponent<ParticleSystemRenderer>();
        ren4.renderMode = ParticleSystemRenderMode.Billboard;
        ren4.sharedMaterial = matDustWave;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    // =========================================================================
    // PROCEDURAL 3D MESH & 4 TEXTURES
    // =========================================================================

    private static Mesh CreateAndSaveStompDebrisMesh(string assetPath)
    {
        Mesh generated = MMOMinotaurStompShockwaveVFX.CreateStompDebris3DMesh("Mesh_StompDebris3D");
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

    private static Texture2D CreateAndSaveCopperShockwaveRingTexture(string path)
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

                float ripple = 0.032f * Mathf.Sin(angle * 14f) + 0.018f * Mathf.Cos(angle * 23f);
                float outerRim = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(r - (0.82f + ripple)) / 0.085f), 2.1f);
                float innerRim = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(r - (0.64f - ripple * 0.6f)) / 0.075f), 1.9f) * 0.72f;
                float innerTail = (r < 0.82f && r > 0.36f)
                    ? Mathf.Pow(Mathf.Clamp01((r - 0.36f) / 0.46f), 2.2f) * 0.38f
                    : 0f;

                float noise = 0.76f + 0.24f * Mathf.PerlinNoise(Mathf.Cos(angle) * 4.5f + 5f, Mathf.Sin(angle) * 4.5f + 5f);
                float alpha = Mathf.Clamp01((outerRim + innerRim + innerTail) * noise) * (r <= 1f ? 1f : 0f);
                pixels[y * size + x] = new Color(1f, 0.93f, 0.84f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return SavePngAndImport(tex, path);
    }

    private static Texture2D CreateAndSaveStompRadialCracksTexture(string path)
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

                // Center impact flash
                float centerFlash = Mathf.Pow(Mathf.Clamp01(1f - r / 0.42f), 2.4f);

                // 12 radial jagged crack spokes with Perlin distortion
                float noiseWarp = (Mathf.PerlinNoise(dx * 5f + 4f, dy * 5f + 7f) - 0.5f) * 0.24f;
                float spokeWave = Mathf.Abs(Mathf.Sin((angle + noiseWarp) * 6f)); // 12 zero-crossings around 360 deg
                float crackLine = Mathf.Pow(Mathf.Clamp01(1f - spokeWave / 0.14f), 2.6f);
                float radialFade = Mathf.SmoothStep(0.06f, 0.18f, r) * Mathf.Pow(Mathf.Clamp01(1f - r / 0.96f), 0.9f);

                float alpha = Mathf.Clamp01(centerFlash + crackLine * radialFade * 1.15f) * (r <= 1f ? 1f : 0f);
                pixels[y * size + x] = new Color(1f, 0.92f, 0.80f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return SavePngAndImport(tex, path);
    }

    private static Texture2D CreateAndSaveCopperSparkGlowTexture(string path)
    {
        const int size = 128;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[size * size];

        for (int y = 0; y < size; y++)
        {
            float dy = ((y + 0.5f) / size - 0.5f) * 2f;
            for (int x = 0; x < size; x++)
            {
                float dx = ((x + 0.5f) / size - 0.5f) * 2f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float alpha = Mathf.Pow(Mathf.Clamp01(1f - r), 2.4f);
                pixels[y * size + x] = new Color(1f, 0.94f, 0.84f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return SavePngAndImport(tex, path);
    }

    private static Texture2D CreateAndSaveStompDustWaveTexture(string path)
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
                float fbm = Mathf.PerlinNoise(x * 0.035f + 2f, y * 0.035f + 6f) * 0.65f +
                            Mathf.PerlinNoise(x * 0.09f + 8f, y * 0.09f + 1f) * 0.35f;
                float alpha = Mathf.Clamp01(mask * (0.45f + fbm * 0.85f));
                pixels[y * size + x] = new Color(0.95f, 0.90f, 0.84f, alpha);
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

    private static Material CreateOrUpdateLitDebrisMaterial(string matPath)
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

        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.38f, 0.29f, 0.22f, 1f));
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", new Color(0.38f, 0.29f, 0.22f, 1f));
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.18f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.08f);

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

    private static void EnsureDirectories()
    {
        string[] dirs = { RootDir, TexDir, MatDir, MeshDir };
        for (int i = 0; i < dirs.Length; i++)
            if (!Directory.Exists(dirs[i])) Directory.CreateDirectory(dirs[i]);
    }
}
#endif
