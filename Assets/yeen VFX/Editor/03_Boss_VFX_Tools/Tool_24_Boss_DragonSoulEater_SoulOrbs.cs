#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// One-Click AAA VFX Generator for DragonSoulEater:
/// 3 Haunting Purple Soul Orbs Barrage (4 Layers — Eerie Spectral Violet)
/// Menu: VFX Mentor/24. สร้างเอฟเฟกต์ลูกแก้ววิญญาณสีม่วง 3 ลูกหลอนๆ (DragonSoulEater)
/// </summary>
public static class VFXDragonCrystalWindGenerator
{
    private const string RootDir = "Assets/yeen VFX/03_VFX_Prefabs_And_Assets/DragonSoulEaterSoulOrbs";
    private const string TexDir = RootDir + "/Textures";
    private const string MatDir = RootDir + "/Materials";
    private const string PrefabDir = RootDir + "/Prefabs";

    [MenuItem("VFX Mentor/24. สร้างเอฟเฟกต์ลูกแก้ววิญญาณสีม่วง 3 ลูกหลอนๆ (DragonSoulEater)")]
    public static void GenerateSoulEaterPurpleOrbsVFX()
    {
        EnsureDirectories();

        // 1. Procedural Haunting Textures
        Texture2D texSoulWisp = CreateAndSaveSoulWispTexture(TexDir + "/T_SoulOrb_GhostWisp.png");
        Texture2D texSpectralRing = CreateAndSaveSpectralRingTexture(TexDir + "/T_SoulOrb_SpectralRing.png");
        Texture2D texDarkFog = CreateAndSaveDarkFogTexture(TexDir + "/T_SoulOrb_DarkFog.png");

        // 2. Unity 6 URP Materials (Additive Spectral Purple, URP Lit Dark Obsidian+Violet Emission, Alpha Blend Dark Fog)
        Material matSpectralWisp = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_SoulOrb_SpectralWispHDR.mat", texSoulWisp, true, Color.white);
        Material matSpectralRing = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_SoulOrb_SpectralRingHDR.mat", texSpectralRing, true, Color.white);
        Material matDarkFog = CreateOrUpdateParticleMaterial(
            MatDir + "/MAT_SoulOrb_DarkNecroticFog.mat", texDarkFog, false, new Color(0.12f, 0.02f, 0.22f, 0.88f));
        Material matOrbCore3D = CreateOrUpdateSoulOrbCoreMaterial(
            MatDir + "/MAT_SoulOrb_ObsidianVioletCore.mat", texSoulWisp);

        // 3. Build 3 Prefabs (Mouth Charge, Weaving Soul Orb Projectile, Spectral Impact)
        GameObject chargePrefab = BuildMouthChargePrefab(
            PrefabDir + "/VFX_SoulEater_MouthCharge.prefab", matSpectralRing, matSpectralWisp);

        GameObject orbPrefab = BuildHauntingSoulOrbPrefab(
            PrefabDir + "/VFX_SoulEater_PurpleSoulOrb.prefab", matOrbCore3D, matSpectralWisp, matDarkFog);

        GameObject impactPrefab = BuildSoulImpactPrefab(
            PrefabDir + "/VFX_SoulEater_SoulOrbImpact.prefab", matSpectralWisp, matSpectralRing, matDarkFog);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 4. Auto-find DragonSoulEater in scene and wire everything
        GameObject targetDragon = FindDragonSoulEaterInScene(Selection.activeGameObject);
        string summary;
        if (targetDragon != null && targetDragon.scene.IsValid())
        {
            MMODragonCrystalWindBreathVFX controller = targetDragon.GetComponent<MMODragonCrystalWindBreathVFX>();
            if (controller == null)
                controller = Undo.AddComponent<MMODragonCrystalWindBreathVFX>(targetDragon);

            Undo.RecordObject(controller, "Wire 3 Haunting Purple Soul Orbs on DragonSoulEater");
            controller.soulChargeMouthPrefab = chargePrefab;
            controller.soulOrbProjectilePrefab = orbPrefab;
            controller.soulOrbImpactPrefab = impactPrefab;
            controller.orbCount = 3;
            controller.fanSpreadAngle = 7f;
            controller.staggerBetweenOrbs = 0.12f;
            controller.orbGravity = 3.2f;
            controller.targetAnimator = targetDragon.GetComponent<Animator>() ?? targetDragon.GetComponentInChildren<Animator>();

            Transform headBone = MMODragonCrystalWindBreathVFX.AutoFindSoulEaterHeadOrJawBone(targetDragon.transform);
            controller.dragonHeadOrMouthBone = headBone;

            Transform[] allBones = targetDragon.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < allBones.Length; i++)
            {
                string lower = allBones[i].name.ToLowerInvariant();
                if (controller.dragonUpperMouthBone == null && (lower.Contains("uppermouth") || lower.Contains("snout")))
                    controller.dragonUpperMouthBone = allBones[i];
                if (controller.dragonLowerJawBone == null && (lower == "jaw" || lower == "jaw01" || lower.Contains("rigjaw")))
                    controller.dragonLowerJawBone = allBones[i];
            }

            Transform mouthPivot = targetDragon.transform.Find("Pivot_DragonMouthOrigin");
            if (mouthPivot == null)
            {
                GameObject mp = new GameObject("Pivot_DragonMouthOrigin");
                Undo.RegisterCreatedObjectUndo(mp, "Create Pivot_DragonMouthOrigin");
                mp.transform.SetParent(targetDragon.transform, false);
                mouthPivot = mp.transform;
            }
            controller.mouthBreathOrigin = mouthPivot;

            EditorUtility.SetDirty(controller);
            summary = $"ติดตั้งลูกแก้ววิญญาณสีม่วง 3 ลูกบน '{targetDragon.name}' สำเร็จ 100%!\nกระดูกที่ล็อก: '{(headBone != null ? headBone.name : "Root")}'\n\nกด Play แล้วกด T เพื่อยิงลูกแก้ววิญญาณม่วง 3 ลูก (กด Q/E หันหัวเล็ง)";
        }
        else
        {
            summary = "สร้าง Prefabs ลูกแก้ววิญญาณสีม่วง 3 ลูกครบแล้ว!\n(คลิกเลือก DragonSoulEater ใน Hierarchy แล้วกดเมนูนี้อีกครั้งเพื่อติดตั้งอัตโนมัติ)";
        }

        Debug.Log($"[VFXDragonSoulOrbs] Generated at '{RootDir}'. {summary}");
        EditorUtility.DisplayDialog(
            "DragonSoulEater — 3 Haunting Purple Soul Orbs VFX",
            $"สร้างเอฟเฟกต์ลูกแก้ววิญญาณสีม่วงหลอนๆ 3 ลูกสำเร็จ 100%!\n\nโฟลเดอร์ไฟล์:\n{RootDir}\n\n{summary}",
            "ตกลง");
    }

    private static GameObject BuildMouthChargePrefab(string path, Material matRing, Material matWisp)
    {
        GameObject root = new GameObject("VFX_SoulEater_MouthCharge");

        GameObject l1 = new GameObject("L1_Anticipation_SpectralMouthVortex");
        l1.transform.SetParent(root.transform, false);
        ParticleSystem ps = l1.AddComponent<ParticleSystem>();
        var m = ps.main;
        m.duration = 0.55f; m.loop = false; m.startLifetime = 0.45f; m.startSpeed = 0f;
        m.startSize = 1.85f;
        m.startColor = new Color(0.58f * 3.8f, 0.14f * 3.8f, 1f * 3.8f, 1f);
        m.simulationSpace = ParticleSystemSimulationSpace.Local;
        var em = ps.emission; em.rateOverTime = 0f; em.SetBursts(new[] { new ParticleSystem.Burst(0f, 2) });
        var sh = ps.shape; sh.enabled = false;
        var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = 260f * Mathf.Deg2Rad;
        var sz = ps.sizeOverLifetime; sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.2f), new Keyframe(0.5f, 1.15f), new Keyframe(1f, 0.1f)));
        ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = matRing;

        GameObject l1b = new GameObject("L1B_Anticipation_MouthWisps");
        l1b.transform.SetParent(root.transform, false);
        ParticleSystem psb = l1b.AddComponent<ParticleSystem>();
        var mb = psb.main;
        mb.duration = 0.5f; mb.loop = false; mb.startLifetime = 0.35f; mb.startSpeed = -2.8f;
        mb.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
        mb.startColor = new Color(0.76f * 3.2f, 0.38f * 3.2f, 1f * 3.2f, 1f);
        mb.simulationSpace = ParticleSystemSimulationSpace.Local;
        var emb = psb.emission; emb.rateOverTime = 0f; emb.SetBursts(new[] { new ParticleSystem.Burst(0f, 14) });
        var shb = psb.shape; shb.shapeType = ParticleSystemShapeType.Sphere; shb.radius = 1.25f;
        psb.GetComponent<ParticleSystemRenderer>().sharedMaterial = matWisp;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return saved;
    }

    private static GameObject BuildHauntingSoulOrbPrefab(string path, Material matCore3D, Material matWisp, Material matDarkFog)
    {
        GameObject root = new GameObject("VFX_SoulEater_PurpleSoulOrb");

        // Layer 2A: Dark Obsidian-Violet Glowing Core Sphere + Dynamic Violet Point Light
        GameObject core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        core.name = "L2A_Main_DarkSoulOrbCore";
        Object.DestroyImmediate(core.GetComponent<Collider>());
        core.transform.SetParent(root.transform, false);
        core.transform.localScale = Vector3.one * 0.58f;
        core.GetComponent<MeshRenderer>().sharedMaterial = matCore3D;

        Light orbLight = root.AddComponent<Light>();
        orbLight.type = LightType.Point;
        orbLight.color = new Color(0.68f, 0.22f, 1f);
        orbLight.intensity = 4.5f;
        orbLight.range = 7.5f;

        // Layer 2B: Ghostly Purple Aura Wrapping Orb
        GameObject aura = new GameObject("L2B_Main_GhostlyPurpleAura");
        aura.transform.SetParent(root.transform, false);
        ParticleSystem psA = aura.AddComponent<ParticleSystem>();
        var ma = psA.main;
        ma.duration = 1f; ma.loop = true; ma.startLifetime = new ParticleSystem.MinMaxCurve(0.24f, 0.42f);
        ma.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.9f);
        ma.startSize = new ParticleSystem.MinMaxCurve(1.15f, 1.85f);
        ma.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        ma.startColor = new Color(0.55f * 3.5f, 0.12f * 3.5f, 1f * 3.5f, 1f);
        ma.simulationSpace = ParticleSystemSimulationSpace.Local;
        var ema = psA.emission; ema.rateOverTime = 38f;
        var sha = psA.shape; sha.shapeType = ParticleSystemShapeType.Sphere; sha.radius = 0.22f;
        var rota = psA.rotationOverLifetime; rota.enabled = true; rota.z = new ParticleSystem.MinMaxCurve(-3.5f, 3.5f);
        var cola = psA.colorOverLifetime; cola.enabled = true;
        Gradient ga = new Gradient();
        ga.SetKeys(
            new[] { new GradientColorKey(new Color(0.84f, 0.56f, 1f), 0f), new GradientColorKey(new Color(0.36f, 0.03f, 0.72f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.9f, 0.25f), new GradientAlphaKey(0f, 1f) });
        cola.color = new ParticleSystem.MinMaxGradient(ga);
        psA.GetComponent<ParticleSystemRenderer>().sharedMaterial = matWisp;

        // Layer 3A: Ghostly Spectral Ribbon Trail
        GameObject trailObj = new GameObject("L3A_Secondary_SpectralSoulTrail");
        trailObj.transform.SetParent(root.transform, false);
        TrailRenderer tr = trailObj.AddComponent<TrailRenderer>();
        tr.time = 0.58f;
        tr.minVertexDistance = 0.12f;
        tr.widthCurve = new AnimationCurve(new Keyframe(0f, 0.95f), new Keyframe(0.45f, 0.48f), new Keyframe(1f, 0f));
        Gradient tg = new Gradient();
        tg.SetKeys(
            new[] { new GradientColorKey(new Color(0.86f, 0.62f, 1f), 0f), new GradientColorKey(new Color(0.44f, 0.06f, 0.85f), 0.45f), new GradientColorKey(new Color(0.12f, 0.01f, 0.24f), 1f) },
            new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.60f, 0.5f), new GradientAlphaKey(0f, 1f) });
        tr.colorGradient = tg;
        tr.sharedMaterial = matWisp;

        // Layer 3B: Haunted Spirit Wisps Drifting Upward
        GameObject wisps = new GameObject("L3B_Secondary_HauntingSpiritWisps");
        wisps.transform.SetParent(root.transform, false);
        ParticleSystem psW = wisps.AddComponent<ParticleSystem>();
        var mw = psW.main;
        mw.duration = 1f; mw.loop = true; mw.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.35f);
        mw.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 2.0f);
        mw.startSize = new ParticleSystem.MinMaxCurve(0.24f, 0.68f);
        mw.gravityModifier = -0.24f;
        mw.startColor = new Color(0.72f * 3.2f, 0.24f * 3.2f, 1f * 3.2f, 1f);
        mw.simulationSpace = ParticleSystemSimulationSpace.World;
        var emw = psW.emission; emw.rateOverTime = 48f;
        var shw = psW.shape; shw.shapeType = ParticleSystemShapeType.Sphere; shw.radius = 0.35f;
        var nw = psW.noise; nw.enabled = true; nw.strength = 1.45f; nw.frequency = 1.7f; nw.scrollSpeed = 1.6f;
        psW.GetComponent<ParticleSystemRenderer>().sharedMaterial = matWisp;

        // Layer 3C: Dark Necrotic Purple Shadow Mist
        GameObject dark = new GameObject("L3C_Secondary_DarkNecroticMist");
        dark.transform.SetParent(root.transform, false);
        ParticleSystem psD = dark.AddComponent<ParticleSystem>();
        var md = psD.main;
        md.duration = 1f; md.loop = true; md.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.0f);
        md.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.8f);
        md.startSize = new ParticleSystem.MinMaxCurve(0.85f, 1.55f);
        md.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        md.gravityModifier = -0.10f;
        md.simulationSpace = ParticleSystemSimulationSpace.World;
        var emd = psD.emission; emd.rateOverTime = 26f;
        var shd = psD.shape; shd.shapeType = ParticleSystemShapeType.Sphere; shd.radius = 0.35f;
        psD.GetComponent<ParticleSystemRenderer>().sharedMaterial = matDarkFog;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return saved;
    }

    private static GameObject BuildSoulImpactPrefab(string path, Material matWisp, Material matRing, Material matDarkFog)
    {
        GameObject root = new GameObject("VFX_SoulEater_SoulOrbImpact");

        // Layer 4A: Spectral Violet Flash
        GameObject flash = new GameObject("L4A_Impact_SpectralFlash");
        flash.transform.SetParent(root.transform, false);
        ParticleSystem psF = flash.AddComponent<ParticleSystem>();
        var mf = psF.main;
        mf.duration = 0.4f; mf.loop = false; mf.startLifetime = 0.25f; mf.startSpeed = 0f; mf.startSize = 3.6f;
        mf.startColor = new Color(0.70f * 4.2f, 0.24f * 4.2f, 1f * 4.2f, 1f);
        var emf = psF.emission; emf.rateOverTime = 0f; emf.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
        var shf = psF.shape; shf.enabled = false;
        psF.GetComponent<ParticleSystemRenderer>().sharedMaterial = matWisp;

        // Layer 4B: Ghostly Shockwave Ring
        GameObject ring = new GameObject("L4B_Impact_SpectralShockwaveRing");
        ring.transform.SetParent(root.transform, false);
        ParticleSystem psR = ring.AddComponent<ParticleSystem>();
        var mr = psR.main;
        mr.duration = 0.55f; mr.loop = false; mr.startLifetime = 0.45f; mr.startSpeed = 0f; mr.startSize = 4.2f;
        mr.startColor = new Color(0.58f * 3.6f, 0.14f * 3.6f, 1f * 3.6f, 1f);
        var emr = psR.emission; emr.rateOverTime = 0f; emr.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
        var shr = psR.shape; shr.enabled = false;
        var szr = psR.sizeOverLifetime; szr.enabled = true;
        szr.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.2f), new Keyframe(0.4f, 1.0f), new Keyframe(1f, 1.55f)));
        var renR = psR.GetComponent<ParticleSystemRenderer>();
        renR.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        renR.sharedMaterial = matRing;

        // Layer 4C: Rising Haunted Soul Sparks (Curling upward like spirits!)
        GameObject spirits = new GameObject("L4C_Impact_RisingSoulSpirits");
        spirits.transform.SetParent(root.transform, false);
        ParticleSystem psS = spirits.AddComponent<ParticleSystem>();
        var ms = psS.main;
        ms.duration = 1.6f; ms.loop = false; ms.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.65f);
        ms.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 6.2f);
        ms.startSize = new ParticleSystem.MinMaxCurve(0.32f, 0.95f);
        ms.gravityModifier = -0.40f;
        ms.startColor = new Color(0.74f * 3.6f, 0.28f * 3.6f, 1f * 3.6f, 1f);
        ms.simulationSpace = ParticleSystemSimulationSpace.World;
        var ems = psS.emission; ems.rateOverTime = 0f; ems.SetBursts(new[] { new ParticleSystem.Burst(0f, 22) });
        var shs = psS.shape; shs.shapeType = ParticleSystemShapeType.Sphere; shs.radius = 0.65f;
        var ns = psS.noise; ns.enabled = true; ns.strength = 1.75f; ns.frequency = 1.5f;
        psS.GetComponent<ParticleSystemRenderer>().sharedMaterial = matWisp;

        // Layer 4D: Lingering Dark Necrotic Purple Fog
        GameObject fog = new GameObject("L4D_Residual_HauntingPurpleFog");
        fog.transform.SetParent(root.transform, false);
        ParticleSystem psFog = fog.AddComponent<ParticleSystem>();
        var mfog = psFog.main;
        mfog.duration = 2.4f; mfog.loop = false; mfog.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
        mfog.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.4f);
        mfog.startSize = new ParticleSystem.MinMaxCurve(1.6f, 3.2f);
        mfog.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        mfog.gravityModifier = -0.18f;
        mfog.simulationSpace = ParticleSystemSimulationSpace.World;
        var emfog = psFog.emission; emfog.rateOverTime = 0f; emfog.SetBursts(new[] { new ParticleSystem.Burst(0f, 14) });
        var shfog = psFog.shape; shfog.shapeType = ParticleSystemShapeType.Circle; shfog.radius = 1.2f; shfog.rotation = new Vector3(-90f, 0f, 0f);
        var colfog = psFog.colorOverLifetime; colfog.enabled = true;
        Gradient gfog = new Gradient();
        gfog.SetKeys(
            new[] { new GradientColorKey(new Color(0.22f, 0.04f, 0.36f), 0f), new GradientColorKey(new Color(0.06f, 0.01f, 0.12f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.82f, 0.22f), new GradientAlphaKey(0f, 1f) });
        colfog.color = new ParticleSystem.MinMaxGradient(gfog);
        psFog.GetComponent<ParticleSystemRenderer>().sharedMaterial = matDarkFog;

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return saved;
    }

    // =========================================================================
    // PROCEDURAL TEXTURES & URP MATERIALS
    // =========================================================================

    private static Texture2D CreateAndSaveSoulWispTexture(string path)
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
                float ang = Mathf.Atan2(dy, dx);
                float wisp = 0.55f + 0.45f * Mathf.Sin(ang * 2f + r * 7f);
                float mask = Mathf.Pow(Mathf.Clamp01(1f - r), 1.75f);
                float n = 0.65f + 0.35f * Mathf.PerlinNoise(x * 0.04f + 2f, y * 0.04f + 5f);
                px[y * sz + x] = new Color(0.95f, 0.88f, 1f, Mathf.Clamp01(mask * wisp * n * 1.25f));
            }
        }
        tex.SetPixels(px); tex.Apply();
        return SavePngAndImport(tex, path);
    }

    private static Texture2D CreateAndSaveSpectralRingTexture(string path)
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
                float ang = Mathf.Atan2(dy, dx);
                float waveR = 0.72f + 0.07f * Mathf.Sin(ang * 5f);
                float ring = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(r - waveR) / 0.16f), 1.85f);
                px[y * sz + x] = new Color(0.94f, 0.85f, 1f, ring * (r <= 1f ? 1f : 0f));
            }
        }
        tex.SetPixels(px); tex.Apply();
        return SavePngAndImport(tex, path);
    }

    private static Texture2D CreateAndSaveDarkFogTexture(string path)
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
                float mask = Mathf.Pow(Mathf.Clamp01(1f - r), 1.5f);
                float fbm = Mathf.PerlinNoise(x * 0.035f + 1f, y * 0.035f + 6f) * 0.65f +
                            Mathf.PerlinNoise(x * 0.08f + 4f, y * 0.08f + 2f) * 0.35f;
                px[y * sz + x] = new Color(0.90f, 0.82f, 1f, Mathf.Clamp01(mask * (0.45f + fbm * 0.85f)));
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
        if (imp != null) { imp.alphaIsTransparency = true; imp.wrapMode = TextureWrapMode.Clamp; imp.SaveAndReimport(); }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
    }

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

    private static Material CreateOrUpdateSoulOrbCoreMaterial(string matPath, Texture2D emTex)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, matPath); }
        else mat.shader = shader;

        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.10f, 0.02f, 0.20f, 1f));
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.92f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.25f);
        if (mat.HasProperty("_EmissionMap")) mat.SetTexture("_EmissionMap", emTex);
        if (mat.HasProperty("_EmissionColor"))
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", new Color(0.64f * 3.4f, 0.14f * 3.4f, 1f * 3.4f));
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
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

    private static void EnsureDirectories()
    {
        string[] dirs = { RootDir, TexDir, MatDir, PrefabDir };
        for (int i = 0; i < dirs.Length; i++)
            if (!Directory.Exists(dirs[i])) Directory.CreateDirectory(dirs[i]);
    }
}
#endif
