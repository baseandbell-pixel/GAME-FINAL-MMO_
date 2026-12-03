#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// One-Click AAA VFX Generator for Boss "The Unknown Trio":
/// Toxic Purple-Green Poison &amp; Necrotic Rot Breath VFX (4 Layers) synced to "Rage"
/// Menu: VFX Mentor/32. สร้างเอฟเฟกต์พ่นพิษสีม่วงเขียวพร้อมเน่าเปื่อย 4 เลเยอร์ (The Unknown Trio - Rage)
/// </summary>
public static class VFXToxicPoisonBreathGenerator
{
    private const string RootDir = "Assets/yeen VFX/03_VFX_Prefabs_And_Assets/Generated_VFX/VFX_ToxicPoisonRotBreath";
    private const string TexDir = RootDir + "/Textures";
    private const string MatDir = RootDir + "/Materials";
    private const string MeshDir = RootDir + "/Meshes";
    private const string RigRootName = "VFX_ToxicPoisonBreath_Root";

    [MenuItem("VFX Mentor/32. สร้างเอฟเฟกต์พ่นพิษสีม่วงเขียวพร้อมเน่าเปื่อย 4 เลเยอร์ (The Unknown Trio - Rage)")]
    public static void GenerateAndInstallToxicPoisonBreath()
    {
        EnsureDirectories();

        // 1. Procedural Textures (4 PNG files)
        Texture2D texGas = SavePngAndImport(MMOToxicPoisonBreathVFX.GenerateToxicPoisonGasTexture(256), TexDir + "/T_ToxicPoisonGas.png");
        Texture2D texPuddle = SavePngAndImport(MMOToxicPoisonBreathVFX.GenerateCorrosiveRotPuddleTexture(512), TexDir + "/T_CorrosiveRotPuddle.png");
        Texture2D texBubble = SavePngAndImport(MMOToxicPoisonBreathVFX.GenerateToxicAcidBubbleTexture(128), TexDir + "/T_ToxicAcidBubble.png");
        Texture2D texGlow = SavePngAndImport(MMOToxicPoisonBreathVFX.GenerateVenomCoreGlowTexture(128), TexDir + "/T_VenomCoreGlow.png");

        // 2. Procedural 3D Toxic Globule Mesh (16x12 teardrop/slime globule)
        Mesh globuleMesh = SaveMeshAsset(
            MMOToxicPoisonBreathVFX.CreateToxicGlobule3DMesh("Mesh_ToxicGlobule3D", 16, 12),
            MeshDir + "/Mesh_ToxicGlobule3D.asset");

        // 3. Unity 6 URP Materials (Additive HDR, Alpha Blend, and URP Lit + Emission)
        Material matVenomGlow = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Toxic_VenomGlowHDR.mat", texGlow, true,
            new Color(0.45f * 4.4f, 1f * 4.4f, 0.14f * 4.4f, 1f));
        Material matAcidCore = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Toxic_AcidCoreHDR.mat", texGas, true,
            new Color(0.42f * 4.4f, 1f * 4.4f, 0.14f * 4.4f, 1f));
        Material matVioletFog = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Toxic_VioletFogAlpha.mat", texGas, false,
            new Color(0.32f, 0.08f, 0.48f, 0.80f));
        Material matVioletStreak = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Toxic_VioletStreakHDR.mat", texGlow, true,
            new Color(0.72f * 3.8f, 0.16f * 3.8f, 1f * 3.8f, 1f));
        Material matRotPuddle = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Toxic_CorrosiveRotPuddleAlpha.mat", texPuddle, false,
            Color.white);
        Material matAcidBubble = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_Toxic_AcidBubbleHDR.mat", texBubble, true,
            new Color(0.48f * 2.5f, 1f * 2.5f, 0.24f * 2.5f, 0.95f));
        Material matGlobuleLit = CreateOrUpdateLitGlobuleMaterial(
            MatDir + "/MAT_Toxic_3DGlobuleLit.mat");

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 4. Find selected object or auto-find "The Unknown Trio" in active scene
        GameObject target = FindUnknownTrioOrSelection(Selection.activeGameObject);
        string summary;

        if (target != null && target.scene.IsValid())
        {
            Transform foundBone = InstallRigOnTarget(
                target, globuleMesh,
                matVenomGlow, matAcidCore, matVioletFog, matVioletStreak,
                matRotPuddle, matAcidBubble, matGlobuleLit, true);
            Selection.activeGameObject = target;
            string boneLabel = foundBone != null ? foundBone.name : "Root Fallback";
            summary = $"ติดตั้งบน '{target.name}' ในฉากสำเร็จ 100%!\nกระดูกหัว/ปากที่ล็อกไว้: '{boneLabel}'\nซิงก์ท่า: 'Rage' (0.18 - 0.85)\n\nกด Play แล้วกดปุ่ม [P] ค้าง + [Q]/[E] หันหัวซ้าย-ขวา (หรือเล่นท่า Rage) เพื่อทดสอบพ่นพิษสีม่วงเขียวพร้อมบ่อกรดเน่าเปื่อยทันที!";
        }
        else
        {
            summary = "สร้าง 3D Globule Mesh, Textures 4 ใบ และ Materials ครบแล้ว!\n(คลิกเลือก The Unknown Trio ใน Hierarchy แล้วกดเมนู 32 อีกครั้งเพื่อติดตั้งอัตโนมัติ)";
        }

        // 5. Also wire directly onto TheUnknownType1..3.prefab if present in project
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
                InstallRigOnTarget(
                    prefabRoot, globuleMesh,
                    matVenomGlow, matAcidCore, matVioletFog, matVioletStreak,
                    matRotPuddle, matAcidBubble, matGlobuleLit, false);
                PrefabUtility.SaveAsPrefabAsset(prefabRoot, unknownPrefabs[i]);
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        Debug.Log($"[VFXToxicPoisonBreathGenerator] Completed at '{RootDir}'. {summary}");
        EditorUtility.DisplayDialog(
            "The Unknown Trio — Toxic Purple-Green Poison & Rot Breath VFX",
            $"สร้างเอฟเฟกต์พ่นพิษสีม่วงเขียวพร้อมบ่อกรดเน่าเปื่อย 4 เลเยอร์สำเร็จ 100%!\n\nโฟลเดอร์ไฟล์:\n{RootDir}\n\n{summary}",
            "ตกลง");
    }

    // =========================================================================
    // INSTALL 4-LAYER TOXIC BREATH & NECROTIC ROT HIERARCHY
    // =========================================================================

    private static Transform InstallRigOnTarget(
        GameObject target,
        Mesh globuleMesh,
        Material matVenomGlow,
        Material matAcidCore,
        Material matVioletFog,
        Material matVioletStreak,
        Material matRotPuddle,
        Material matAcidBubble,
        Material matGlobuleLit,
        bool recordUndo)
    {
        Transform oldRig = target.transform.Find(RigRootName);
        if (oldRig != null)
        {
            if (recordUndo) Undo.DestroyObjectImmediate(oldRig.gameObject);
            else Object.DestroyImmediate(oldRig.gameObject);
        }

        GameObject rigRoot = new GameObject(RigRootName);
        if (recordUndo) Undo.RegisterCreatedObjectUndo(rigRoot, "Create Toxic Poison Breath Rig");
        rigRoot.transform.SetParent(target.transform, false);

        GameObject mouthOrigin = new GameObject("Pivot_ToxicMouthOrigin");
        mouthOrigin.transform.SetParent(rigRoot.transform, false);
        mouthOrigin.transform.localPosition = new Vector3(0f, 1.85f, 0.55f);

        // ---------------------------------------------------------------------
        // LAYER 1: Anticipation / Venom Gland Charge (0.00s - 0.45s)
        // Billboard, Local, Start Size 1.6, Acid Green HDR 4.4x
        // ---------------------------------------------------------------------
        ParticleSystem ps1 = CreateChildPS(mouthOrigin.transform, "L1_Anticipation_VenomGlandCharge");
        var m1 = ps1.main;
        m1.duration = 0.48f; m1.loop = false; m1.playOnAwake = false;
        m1.startLifetime = 0.45f; m1.startSpeed = 0f; m1.startSize = 1.6f;
        m1.startColor = Color.white;
        m1.simulationSpace = ParticleSystemSimulationSpace.Local;
        var em1 = ps1.emission; em1.rateOverTime = 0f; em1.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
        var sh1 = ps1.shape; sh1.enabled = false;
        var sz1 = ps1.sizeOverLifetime; sz1.enabled = true;
        sz1.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.18f), new Keyframe(0.55f, 1.12f), new Keyframe(1f, 0.0f)));
        var col1 = ps1.colorOverLifetime; col1.enabled = true;
        Gradient g1 = new Gradient();
        g1.SetKeys(
            new[] { new GradientColorKey(new Color(0.55f, 1f, 0.25f), 0f), new GradientColorKey(new Color(0.28f, 1f, 0.14f), 0.7f), new GradientColorKey(new Color(0.65f, 0.20f, 1f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0f, 1f) });
        col1.color = new ParticleSystem.MinMaxGradient(g1);
        var ren1 = ps1.GetComponent<ParticleSystemRenderer>();
        ren1.renderMode = ParticleSystemRenderMode.Billboard;
        ren1.sharedMaterial = matVenomGlow;
        ren1.shadowCastingMode = ShadowCastingMode.Off;

        // ---------------------------------------------------------------------
        // LAYER 2A: Main Action / Mouth-Locked Venom (Local, Speed 12, Life 0.15, Rate 45)
        // ---------------------------------------------------------------------
        ParticleSystem ps2a = CreateChildPS(mouthOrigin.transform, "L2A_Main_MouthLockedVenom");
        var m2a = ps2a.main;
        m2a.duration = 1.0f; m2a.loop = true; m2a.playOnAwake = false;
        m2a.startLifetime = 0.15f; m2a.startSpeed = 12f;
        m2a.startSize = new ParticleSystem.MinMaxCurve(0.65f, 1.15f);
        m2a.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m2a.simulationSpace = ParticleSystemSimulationSpace.Local;
        var em2a = ps2a.emission; em2a.rateOverTime = 45f;
        var sh2a = ps2a.shape; sh2a.enabled = true; sh2a.shapeType = ParticleSystemShapeType.Cone; sh2a.angle = 7f; sh2a.radius = 0.14f;
        var col2a = ps2a.colorOverLifetime; col2a.enabled = true;
        Gradient g2a = new Gradient();
        g2a.SetKeys(
            new[] { new GradientColorKey(new Color(0.72f, 1f, 0.35f), 0f), new GradientColorKey(new Color(0.32f, 1f, 0.16f), 1f) },
            new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0f, 1f) });
        col2a.color = new ParticleSystem.MinMaxGradient(g2a);
        var ren2a = ps2a.GetComponent<ParticleSystemRenderer>();
        ren2a.renderMode = ParticleSystemRenderMode.Billboard;
        ren2a.sharedMaterial = matAcidCore;
        ren2a.shadowCastingMode = ShadowCastingMode.Off;

        // ---------------------------------------------------------------------
        // LAYER 2B: Main Action / Lobbed Acid Green Poison Globs Core (World, Gravity 2.0, Arc & Drop)
        // ---------------------------------------------------------------------
        ParticleSystem ps2b = CreateChildPS(mouthOrigin.transform, "L2B_Main_AcidGreenCoreStream");
        var m2b = ps2b.main;
        m2b.duration = 1.0f; m2b.loop = true; m2b.playOnAwake = false;
        m2b.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.35f);
        m2b.startSpeed = new ParticleSystem.MinMaxCurve(8.5f, 13.0f);
        m2b.startSize = new ParticleSystem.MinMaxCurve(0.85f, 1.45f);
        m2b.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m2b.gravityModifier = 2.0f;
        m2b.simulationSpace = ParticleSystemSimulationSpace.World;
        var em2b = ps2b.emission; em2b.rateOverTime = 26f;
        var sh2b = ps2b.shape; sh2b.enabled = true; sh2b.shapeType = ParticleSystemShapeType.Cone; sh2b.angle = 13f; sh2b.radius = 0.18f;
        var rot2b = ps2b.rotationOverLifetime; rot2b.enabled = true; rot2b.z = 200f * Mathf.Deg2Rad;
        var colMod2b = ps2b.collision;
        colMod2b.enabled = true; colMod2b.type = ParticleSystemCollisionType.World; colMod2b.mode = ParticleSystemCollisionMode.Collision3D;
        colMod2b.bounce = 0.15f; colMod2b.dampen = 0.75f;
        var sz2b = ps2b.sizeOverLifetime; sz2b.enabled = true;
        sz2b.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(0.55f, 1.15f), new Keyframe(1f, 1.35f)));
        var col2b = ps2b.colorOverLifetime; col2b.enabled = true;
        Gradient g2b = new Gradient();
        g2b.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(0.58f, 1f, 0.20f), 0f),
                new GradientColorKey(new Color(0.28f, 0.96f, 0.25f), 0.42f),
                new GradientColorKey(new Color(0.68f, 0.14f, 0.96f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.92f, 0.14f),
                new GradientAlphaKey(0.65f, 0.70f),
                new GradientAlphaKey(0f, 1f)
            });
        col2b.color = new ParticleSystem.MinMaxGradient(g2b);
        var ren2b = ps2b.GetComponent<ParticleSystemRenderer>();
        ren2b.renderMode = ParticleSystemRenderMode.Billboard;
        ren2b.sharedMaterial = matAcidCore;
        ren2b.shadowCastingMode = ShadowCastingMode.Off;

        // ---------------------------------------------------------------------
        // LAYER 2C: Main Action / Heavy Falling Violet Poison Billows (Alpha Blend, World, Gravity 1.55)
        // ---------------------------------------------------------------------
        ParticleSystem ps2c = CreateChildPS(mouthOrigin.transform, "L2C_Main_VioletPoisonBillows");
        var m2c = ps2c.main;
        m2c.duration = 1.0f; m2c.loop = true; m2c.playOnAwake = false;
        m2c.startLifetime = new ParticleSystem.MinMaxCurve(0.95f, 1.45f);
        m2c.startSpeed = new ParticleSystem.MinMaxCurve(7.5f, 12.0f);
        m2c.startSize = new ParticleSystem.MinMaxCurve(1.15f, 2.15f);
        m2c.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m2c.gravityModifier = 1.55f;
        m2c.simulationSpace = ParticleSystemSimulationSpace.World;
        var em2c = ps2c.emission; em2c.rateOverTime = 34f;
        var sh2c = ps2c.shape; sh2c.enabled = true; sh2c.shapeType = ParticleSystemShapeType.Cone; sh2c.angle = 16f; sh2c.radius = 0.24f;
        var noise2c = ps2c.noise; noise2c.enabled = true; noise2c.strength = 0.85f; noise2c.frequency = 0.65f; noise2c.scrollSpeed = 0.8f;
        var colMod2c = ps2c.collision;
        colMod2c.enabled = true; colMod2c.type = ParticleSystemCollisionType.World; colMod2c.mode = ParticleSystemCollisionMode.Collision3D;
        colMod2c.bounce = 0.10f; colMod2c.dampen = 0.80f;
        var rot2c = ps2c.rotationOverLifetime; rot2c.enabled = true; rot2c.z = new ParticleSystem.MinMaxCurve(-140f * Mathf.Deg2Rad, 140f * Mathf.Deg2Rad);
        var col2c = ps2c.colorOverLifetime; col2c.enabled = true;
        Gradient g2c = new Gradient();
        g2c.SetKeys(
            new[] { new GradientColorKey(new Color(0.48f, 0.14f, 0.72f), 0f), new GradientColorKey(new Color(0.22f, 0.05f, 0.34f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.78f, 0.22f), new GradientAlphaKey(0f, 1f) });
        col2c.color = new ParticleSystem.MinMaxGradient(g2c);
        var ren2c = ps2c.GetComponent<ParticleSystemRenderer>();
        ren2c.renderMode = ParticleSystemRenderMode.Billboard;
        ren2c.sharedMaterial = matVioletFog;
        ren2c.shadowCastingMode = ShadowCastingMode.Off;

        // ---------------------------------------------------------------------
        // LAYER 3A: Secondary / Chunky 3D Lobbed Toxic Acid Globs (Mesh, World, Heavy Gravity 2.4, Collision3D)
        // ---------------------------------------------------------------------
        ParticleSystem ps3a = CreateChildPS(mouthOrigin.transform, "L3A_Secondary_3DToxicGlobules");
        var m3a = ps3a.main;
        m3a.duration = 1.0f; m3a.loop = true; m3a.playOnAwake = false;
        m3a.startLifetime = new ParticleSystem.MinMaxCurve(1.15f, 1.85f);
        m3a.startSpeed = new ParticleSystem.MinMaxCurve(8.5f, 13.5f);
        m3a.startSize = new ParticleSystem.MinMaxCurve(1.15f, 2.10f);
        m3a.gravityModifier = 2.4f;
        m3a.simulationSpace = ParticleSystemSimulationSpace.World;
        var em3a = ps3a.emission; em3a.rateOverTime = 24f;
        var sh3a = ps3a.shape; sh3a.enabled = true; sh3a.shapeType = ParticleSystemShapeType.Cone; sh3a.angle = 16f; sh3a.radius = 0.22f;
        var colMod3a = ps3a.collision;
        colMod3a.enabled = true;
        colMod3a.type = ParticleSystemCollisionType.World;
        colMod3a.mode = ParticleSystemCollisionMode.Collision3D;
        colMod3a.bounce = 0.28f;
        colMod3a.dampen = 0.55f;
        var ren3a = ps3a.GetComponent<ParticleSystemRenderer>();
        ren3a.renderMode = ParticleSystemRenderMode.Mesh;
        ren3a.mesh = globuleMesh;
        ren3a.sharedMaterial = matGlobuleLit;
        ren3a.shadowCastingMode = ShadowCastingMode.Off;

        // ---------------------------------------------------------------------
        // LAYER 3B: Secondary / Falling Venom Droplet Streaks (Stretched Billboard, Gravity 2.2)
        // ---------------------------------------------------------------------
        ParticleSystem ps3b = CreateChildPS(mouthOrigin.transform, "L3B_Secondary_VenomStreaks");
        var m3b = ps3b.main;
        m3b.duration = 1.0f; m3b.loop = true; m3b.playOnAwake = false;
        m3b.startLifetime = new ParticleSystem.MinMaxCurve(0.60f, 1.05f);
        m3b.startSpeed = new ParticleSystem.MinMaxCurve(9.5f, 14.5f);
        m3b.startSize = new ParticleSystem.MinMaxCurve(0.10f, 0.20f);
        m3b.gravityModifier = 2.2f;
        m3b.simulationSpace = ParticleSystemSimulationSpace.World;
        var em3b = ps3b.emission; em3b.rateOverTime = 36f;
        var sh3b = ps3b.shape; sh3b.enabled = true; sh3b.shapeType = ParticleSystemShapeType.Cone; sh3b.angle = 15f; sh3b.radius = 0.20f;
        var col3b = ps3b.colorOverLifetime; col3b.enabled = true;
        Gradient g3b = new Gradient();
        g3b.SetKeys(
            new[] { new GradientColorKey(new Color(0.82f, 0.35f, 1f), 0f), new GradientColorKey(new Color(0.45f, 0.08f, 0.85f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        col3b.color = new ParticleSystem.MinMaxGradient(g3b);
        var ren3b = ps3b.GetComponent<ParticleSystemRenderer>();
        ren3b.renderMode = ParticleSystemRenderMode.Stretch;
        ren3b.velocityScale = 0.05f;
        ren3b.lengthScale = 3.6f;
        ren3b.sharedMaterial = matVioletStreak;
        ren3b.shadowCastingMode = ShadowCastingMode.Off;

        // ---------------------------------------------------------------------
        // LAYER 4: Impact & Residual / Sweeping Corrosive Rot Puddles & Decay Bubbles
        // ---------------------------------------------------------------------
        GameObject impactHolder = new GameObject("Dynamic_NecroticRotImpact");
        impactHolder.transform.SetParent(rigRoot.transform, false);

        // Layer 4A: Corrosive Rot Puddles (Horizontal Billboard, World, Life 1.8-2.8s, Size 2.2-3.4, Rate 14, Alpha Blend)
        ParticleSystem ps4a = CreateChildPS(impactHolder.transform, "L4A_Impact_CorrosiveRotPuddles");
        var m4a = ps4a.main;
        m4a.duration = 1.0f; m4a.loop = true; m4a.playOnAwake = false;
        m4a.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 2.8f);
        m4a.startSpeed = 0f;
        m4a.startSize = new ParticleSystem.MinMaxCurve(2.2f, 3.4f);
        m4a.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m4a.simulationSpace = ParticleSystemSimulationSpace.World;
        var em4a = ps4a.emission; em4a.rateOverTime = 14f;
        var sh4a = ps4a.shape; sh4a.enabled = true; sh4a.shapeType = ParticleSystemShapeType.Circle; sh4a.radius = 0.75f; sh4a.rotation = new Vector3(-90f, 0f, 0f);
        var sz4a = ps4a.sizeOverLifetime; sz4a.enabled = true;
        sz4a.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.65f), new Keyframe(0.25f, 1.05f), new Keyframe(1f, 1.18f)));
        var col4a = ps4a.colorOverLifetime; col4a.enabled = true;
        Gradient g4a = new Gradient();
        g4a.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(0.42f, 1f, 0.16f), 0f),     // Acid Green corrosive
                new GradientColorKey(new Color(0.56f, 0.14f, 0.74f), 0.45f), // Necrotic Purple
                new GradientColorKey(new Color(0.05f, 0.02f, 0.07f), 1f)     // Dark Decay dissolve
            },
            new[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.92f, 0.12f),
                new GradientAlphaKey(0.80f, 0.72f),
                new GradientAlphaKey(0f, 1f)
            });
        col4a.color = new ParticleSystem.MinMaxGradient(g4a);
        var ren4a = ps4a.GetComponent<ParticleSystemRenderer>();
        ren4a.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        ren4a.sharedMaterial = matRotPuddle;
        ren4a.shadowCastingMode = ShadowCastingMode.Off;

        // Layer 4B: Decay Bubbles (Billboard, World, Rate 32, Gravity -0.25, Size Curve: 0.25 -> 1.35 -> 1.5 -> 0.0)
        ParticleSystem ps4b = CreateChildPS(impactHolder.transform, "L4B_Residual_DecayBubbles");
        var m4b = ps4b.main;
        m4b.duration = 1.0f; m4b.loop = true; m4b.playOnAwake = false;
        m4b.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.05f);
        m4b.startSpeed = new ParticleSystem.MinMaxCurve(0.35f, 0.95f);
        m4b.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.42f);
        m4b.gravityModifier = -0.25f;
        m4b.simulationSpace = ParticleSystemSimulationSpace.World;
        var em4b = ps4b.emission; em4b.rateOverTime = 32f;
        var sh4b = ps4b.shape; sh4b.enabled = true; sh4b.shapeType = ParticleSystemShapeType.Circle; sh4b.radius = 1.45f; sh4b.rotation = new Vector3(-90f, 0f, 0f);
        var sz4b = ps4b.sizeOverLifetime; sz4b.enabled = true;
        sz4b.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0.00f, 0.25f),
            new Keyframe(0.58f, 1.35f),
            new Keyframe(0.88f, 1.50f),
            new Keyframe(1.00f, 0.00f))); // Swells up then pops!
        var ren4b = ps4b.GetComponent<ParticleSystemRenderer>();
        ren4b.renderMode = ParticleSystemRenderMode.Billboard;
        ren4b.sharedMaterial = matAcidBubble;
        ren4b.shadowCastingMode = ShadowCastingMode.Off;

        // Wire MMOToxicPoisonBreathVFX component
        MMOToxicPoisonBreathVFX ctrl = target.GetComponent<MMOToxicPoisonBreathVFX>();
        if (ctrl == null)
            ctrl = recordUndo ? Undo.AddComponent<MMOToxicPoisonBreathVFX>(target) : target.AddComponent<MMOToxicPoisonBreathVFX>();

        if (recordUndo) Undo.RecordObject(ctrl, "Wire Toxic Poison Breath VFX");
        Animator anim = target.GetComponent<Animator>() ?? target.GetComponentInChildren<Animator>();
        Transform headBone = MMOToxicPoisonBreathVFX.FindHeadOrJawBone(target.transform, anim);

        ctrl.targetAnimator = anim;
        ctrl.headOrMouthBone = headBone;
        ctrl.mouthPoisonOrigin = mouthOrigin.transform;
        ctrl.layer1VenomGlandCharge = ps1;
        ctrl.layer2AMouthLockedVenom = ps2a;
        ctrl.layer2BAcidGreenCoreStream = ps2b;
        ctrl.layer2CVioletPoisonBillows = ps2c;
        ctrl.layer3A3DToxicGlobules = ps3a;
        ctrl.layer3BVenomStreaks = ps3b;
        ctrl.dynamicNecroticRotImpact = impactHolder.transform;
        ctrl.layer4ACorrosiveRotPuddles = ps4a;
        ctrl.layer4BDecayBubbles = ps4b;
        ctrl.enableAutoAnimatorSync = true;
        ctrl.poisonSyncRules = new List<MMOToxicPoisonBreathVFX.PoisonAnimSyncRule>
        {
            new MMOToxicPoisonBreathVFX.PoisonAnimSyncRule
            {
                animatorStateName = "Rage",
                layerIndex = 0,
                startNormalizedTime = 0.18f,
                stopNormalizedTime = 0.85f
            }
        };

        if (recordUndo) EditorUtility.SetDirty(ctrl);
        return headBone;
    }

    // =========================================================================
    // HELPERS: TARGET FINDER, ASSET SAVERS & 3 URP MATERIAL TYPES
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

    private static Material CreateOrUpdateParticleMaterial(string assetPath, Texture2D tex, bool additive, Color baseColor)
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

    private static Material CreateOrUpdateLitGlobuleMaterial(string assetPath)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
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

        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.28f, 0.85f, 0.14f, 1f));
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.88f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.10f);
        if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", new Color(0.42f * 3.8f, 1f * 3.8f, 0.14f * 3.8f, 1f));
        mat.EnableKeyword("_EMISSION");
        EditorUtility.SetDirty(mat);
        return mat;
    }
}
#endif
