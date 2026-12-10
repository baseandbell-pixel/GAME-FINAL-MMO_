using System;
using System.Collections.Generic;
using System.IO;
using Fusion;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// เครื่องมืออัตโนมัติสำหรับติดตั้งตัวละครเปล่า Quaternius (Humanoid) + ชุดเกราะ Modular + อาวุธ/โล่ + อนิเมชัน DoubleL (OneHand_Up InPlace)
/// ลงบน Aurelia (Greek9.prefab) แบบครบจบในคลิกเดียว (และทำงานอัตโนมัติครั้งแรกเมื่อ Unity โหลดสคริปต์)
/// </summary>
[InitializeOnLoad]
public static class QuaterniusModularHeroBuilder
{
    private const string QuaterniusRoot = "Assets/_Project/Characters/Quaternius";
    private const string MaterialsDir = QuaterniusRoot + "/Materials";
    private const string MeshesDir = QuaterniusRoot + "/Meshes";
    private const string FemaleHeadMeshPath = MeshesDir + "/Female_HeadOnly.asset";
    private const string FemaleHeadLegsMeshPath = MeshesDir + "/Female_HeadAndLegs.asset";
    private const string FemaleHeadTorsoMeshPath = MeshesDir + "/Female_HeadAndTorso.asset";
    private const string MaleHeadMeshPath = MeshesDir + "/Male_HeadOnly.asset";
    private const string MaleHeadLegsMeshPath = MeshesDir + "/Male_HeadAndLegs.asset";
    private const string MaleHeadTorsoMeshPath = MeshesDir + "/Male_HeadAndTorso.asset";
    private const string RoyalCapeMeshPath = MeshesDir + "/Fashion_RoyalCape.asset";
    private const string MysticHaloMeshPath = MeshesDir + "/Fashion_MysticHalo.asset";
    private const string MysticWingsMeshPath = MeshesDir + "/Fashion_MysticWings.asset";
    private const string GreatSwordTitanPath = "Assets/Organ/Models/Prefab/Role/GreatSwordPrefab/GreatSword/GreatSword.zip/GreatSword.FBX";
    private const string BlinkMovementAnimDir = "Assets/Organ/Animation/Blink/Art/Animations/Animations_Starter_Pack/Movement";
    private const string CatalogAssetPath = "Assets/_Project/Resources/EquipmentVisualCatalog.asset";
    private const string OverrideControllerPath = QuaterniusRoot + "/AOC_Aurelia_DoubleL.overrideController";
    private const string BaseAnimatorControllerPath = "Assets/_Project/Prefabs/PlayerGreatSwordAnimator.controller";
    private const string DoubleLAnimDir = "Assets/Organ/Animation/DoubleL/Demo/Anim";
    private const string DoubleLModelDir = "Assets/Organ/Animation/DoubleL/Model";

    private static readonly (string PrefabPath, string BackupPath)[] AureliaPrefabs =
    {
        ("Assets/Organ/Models/Prefab/Role/GreatSwordPrefab/PrefabFinal/Greek9.prefab",
         "Assets/Organ/Models/Prefab/Role/GreatSwordPrefab/PrefabFinal/Greek9_LegacyBackup.prefab"),
        ("Assets/Organ/Models/Prefab/Role/GreatSwordPrefab/PrefabFinal/Greek9_Knight.prefab",
         "Assets/Organ/Models/Prefab/Role/GreatSwordPrefab/PrefabFinal/Greek9_Knight_LegacyBackup.prefab"),
        ("Assets/Organ/Models/Prefab/Role/GreatSwordPrefab/PrefabFinal/Greek9_Knight_v2.prefab",
         "Assets/Organ/Models/Prefab/Role/GreatSwordPrefab/PrefabFinal/Greek9_Knight_v2_LegacyBackup.prefab")
    };

    static QuaterniusModularHeroBuilder()
    {
        EditorApplication.delayCall += AutoBuildOnceIfNeeded;
    }

    private static void AutoBuildOnceIfNeeded()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isBatchMode)
            return;
        if (!AssetDatabase.IsValidFolder(QuaterniusRoot))
            return;

        if (!EditorPrefs.GetBool("KOTT_SeamlessAnimPass_v1", false))
        {
            SmoothRollAnimatorTransitions();
            EditorPrefs.SetBool("KOTT_SeamlessAnimPass_v1", true);
        }

        if (!EditorPrefs.GetBool("KOTT_HovlBlendFix_v1", false))
        {
            UpgradeHovlMagicEffectsMaterialsToUrp();
            AssetDatabase.SaveAssets();
            EditorPrefs.SetBool("KOTT_HovlBlendFix_v1", true);
        }

        var existingCatalog = AssetDatabase.LoadAssetAtPath<EquipmentVisualCatalog>(CatalogAssetPath);
        if (existingCatalog != null && existingCatalog.catalogVersion >= EquipmentVisualCatalog.CurrentCatalogVersion)
            return;

        Debug.Log($"[QuaterniusModularHeroBuilder] Upgrading Modular Hero + DoubleL to v{EquipmentVisualCatalog.CurrentCatalogVersion} (fixing 180° facing, HeadOnly zero-clipping mesh, weapon grip/URP mats, and upgrading all 3 Aurelia prefabs)...");
        BuildAll(interactive: false);
    }

    [MenuItem("Tools/Kingdom of the Titans/Build Modular Quaternius Aurelia + DoubleL")]
    public static void BuildAllInteractive()
    {
        BuildAll(interactive: true);
    }

    [MenuItem("Tools/Kingdom of the Titans/Restore Legacy Greek9 Visual (Rollback)")]
    public static void RestoreLegacyGreek9()
    {
        int restored = 0;
        for (int i = 0; i < AureliaPrefabs.Length; i++)
        {
            var entry = AureliaPrefabs[i];
            if (File.Exists(entry.BackupPath))
            {
                AssetDatabase.CopyAsset(entry.BackupPath, entry.PrefabPath);
                restored++;
            }
        }
        if (restored == 0)
        {
            EditorUtility.DisplayDialog("Restore Legacy Greek9", "ไม่พบไฟล์สำรอง *_LegacyBackup.prefab", "OK");
            return;
        }
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[QuaterniusModularHeroBuilder] Restored {restored} Aurelia prefab(s) from LegacyBackup.");
    }

    public static void BuildAll(bool interactive)
    {
        try
        {
            EnsureFolder("Assets/_Project/Resources");
            EnsureFolder(MaterialsDir);
            EnsureFolder(MeshesDir);

            // 1. ตั้งค่า Normal Maps ของ Quaternius เป็น TextureImporterType.NormalMap
            ConfigureNormalMapTextures();

            // 2. ตั้งค่า Rig ของตัวละครเปล่า + ชุดเกราะ Modular + ทรงผม เป็น Humanoid (แชร์ Avatar เดียวกันเป๊ะ)
            Avatar femaleAvatar;
            Avatar maleAvatar;
            ConfigureQuaterniusFbxImporters(out femaleAvatar, out maleAvatar);

            // 3. ตั้งค่า LoopTime + Bake Into Pose ให้คลิป DoubleL, แก้ท่ากลิ้งหลบ Blink และปรับความลื่นไหลของ State กลิ้งหลบใน Animator
            ConfigureDoubleLAnimationClips();
            ConfigureBlinkRollAnimations();
            SmoothRollAnimatorTransitions();

            // 3.5 อัปเกรด Material ทั้งหมดของ Magic Effects FREE (Hovl Studio) เป็น URP Particles/Unlit อัตโนมัติ (0% ชมพูใน Unity 6 URP!)
            UpgradeHovlMagicEffectsMaterialsToUrp();

            // 4. สร้าง Material URP Lit + Brightened Albedo + Cape/Mystic Energy ครบ 6 เทียร์สีสดคมชัดไม่จมดำ
            var mats = BuildOrUpdateUrpMaterials();

            // 5. สร้าง Mesh ส่วนตัวเปล่าหญิง+ชาย อย่างละ 3 แบบ (ไร้ผ้าทะลุทั้งสองเพศ!) + Mesh แฟชั่น 3D (วงแหวน/ปีก Mystic)
            GameObject femaleBaseGo = LoadGo(QuaterniusRoot + "/BaseCharacters/Superhero_Female_FullBody.fbx");
            GameObject maleBaseGo = LoadGo(QuaterniusRoot + "/BaseCharacters/Superhero_Male_FullBody.fbx");
            BuiltBodyMeshes femaleMeshes = BuildOrUpdateBodyMeshes(femaleBaseGo, "Female", FemaleHeadMeshPath, FemaleHeadLegsMeshPath, FemaleHeadTorsoMeshPath);
            BuiltBodyMeshes maleMeshes = BuildOrUpdateBodyMeshes(maleBaseGo, "Male", MaleHeadMeshPath, MaleHeadLegsMeshPath, MaleHeadTorsoMeshPath);
            BuiltFashionMeshes fashionMeshes = BuildOrUpdateFashionMeshes();

            // 5.5 คำนวณพิกัดจับดาบ/โล่/สะพายหลัง/แฟชั่นหลังครบทั้งเพศหญิงและเพศชายให้เป๊ะ 100% ตามกายวิภาคของแต่ละเพศ!
            CalibratedSockets femaleSockets = CalibrateDoubleLSockets(femaleBaseGo);
            CalibratedSockets maleSockets = CalibrateDoubleLSockets(maleBaseGo);

            // 6. สร้าง AnimatorOverrideController ผูกอนิเมชัน DoubleL (คงท่ากลิ้งหลบของจริงไว้ครบทั้ง 4 ทิศ!)
            AnimatorOverrideController aoc = BuildOrUpdateDoubleLOverrideController();

            // 7. สร้าง EquipmentVisualCatalog.asset ใน Resources/ แล้วเซฟทันทีเพื่อให้ Resources.Load พร้อมใช้
            EquipmentVisualCatalog catalog = BuildOrUpdateCatalog(mats, aoc, femaleAvatar, maleAvatar, femaleMeshes, maleMeshes, fashionMeshes, femaleSockets, maleSockets);
            AssetDatabase.SaveAssets();

            // 8. อัปเกรด Prefab ของ Aurelia ทุกตัว (Female-Only Clean Rig — เสถียร 100%)
            int upgradedCount = 0;
            for (int i = 0; i < AureliaPrefabs.Length; i++)
            {
                var entry = AureliaPrefabs[i];
                if (File.Exists(entry.PrefabPath))
                {
                    UpgradeHeroPrefab(entry.PrefabPath, entry.BackupPath, catalog, femaleAvatar, aoc);
                    upgradedCount++;
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string msg = $"[QuaterniusModularHeroBuilder] v{EquipmentVisualCatalog.CurrentCatalogVersion} เสร็จสมบูรณ์ 100%!\n"
                       + $"- อัปเกรด Prefab Aurelia ครบ {upgradedCount} ตัว (Female-Only Clean Rig)\n"
                       + "- อัปเกรด Magic Effects FREE (Hovl Studio) เป็น URP 100% พร้อมเชื่อมเข้า Mystic Light/Dark & สกิล Q/Z/X\n"
                       + "- ปรับจังหวะการกลิ้งหลบ (Roll Speed 1.65x + Smooth Transitions) และแก้สีเซตดำให้สม่ำเสมอทั้งตัว";
            Debug.Log(msg);
            if (interactive)
                EditorUtility.DisplayDialog("Modular Quaternius Hero + DoubleL Ready", msg, "OK");
        }
        catch (Exception ex)
        {
            Debug.LogError($"[QuaterniusModularHeroBuilder] Failed: {ex}");
            if (interactive)
                EditorUtility.DisplayDialog("Modular Hero Build Error", ex.Message, "OK");
        }
    }

    private struct BuiltBodyMeshes
    {
        public Mesh fullBody;
        public Mesh headOnly;
        public Mesh headAndLegs;
        public Mesh headAndTorso;
        public string[] boneNames;
    }

    private struct BuiltFashionMeshes
    {
        public Mesh royalCape;
        public Mesh mysticHalo;
        public Mesh mysticWings;
    }

    private struct CalibratedSockets
    {
        public bool valid;
        public Vector3 swordLocalPos;
        public Vector3 swordLocalEuler;
        public Vector3 shieldLocalPos;
        public Vector3 shieldLocalEuler;
        public bool shieldAttachToLeftHand;
        public bool backValid;
        public Vector3 swordBackLocalPos;
        public Vector3 swordBackLocalEuler;
        public Vector3 backFashionLocalPos;
        public Vector3 backFashionLocalEuler;
        public Vector3 bronzeSwordOffsetPos;
        public Vector3 bronzeSwordOffsetEuler;
        public float bronzeSwordNormScale;
        public Vector3 greatSwordOffsetPos;
        public Vector3 greatSwordOffsetEuler;
        public float greatSwordNormScale;
        public Vector3 woodenShieldOffsetPos;
        public Vector3 woodenShieldOffsetEuler;
        public float woodenShieldNormScale;
    }

    private static BuiltBodyMeshes BuildOrUpdateBodyMeshes(GameObject basePrefab, string prefix, string headPath, string headLegsPath, string headTorsoPath)
    {
        var result = new BuiltBodyMeshes();
        if (basePrefab == null) return result;

        GameObject temp = UnityEngine.Object.Instantiate(basePrefab);
        try
        {
            SkinnedMeshRenderer bodySmr = null;
            foreach (var smr in temp.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr == null || smr.sharedMesh == null) continue;
                if (smr.name.IndexOf("Eye", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                bodySmr = smr;
                break;
            }
            if (bodySmr == null) return result;

            Mesh src = bodySmr.sharedMesh;
            result.fullBody = src;
            Transform[] bones = bodySmr.bones;
            result.boneNames = new string[bones.Length];
            for (int i = 0; i < bones.Length; i++)
                result.boneNames[i] = bones[i] != null ? bones[i].name : string.Empty;

            var headIndices = new HashSet<int>();
            var lowerIndices = new HashSet<int>();
            var upperIndices = new HashSet<int>();

            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] == null) continue;
                string bn = bones[i].name;
                if (bn.IndexOf("Head", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    bn.IndexOf("neck", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    headIndices.Add(i);
                }
                else if (bn.IndexOf("pelvis", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         bn.IndexOf("thigh", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         bn.IndexOf("calf", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         bn.IndexOf("foot", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         bn.IndexOf("ball", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    lowerIndices.Add(i);
                }
                else
                {
                    upperIndices.Add(i);
                }
            }

            var headAndLegsSet = new HashSet<int>(headIndices);
            headAndLegsSet.UnionWith(lowerIndices);

            var headAndTorsoSet = new HashSet<int>(headIndices);
            headAndTorsoSet.UnionWith(upperIndices);

            result.headOnly = BuildFilteredSubMeshAsset(src, headIndices, $"{prefix}_HeadOnly", headPath);
            result.headAndLegs = BuildFilteredSubMeshAsset(src, headAndLegsSet, $"{prefix}_HeadAndLegs", headLegsPath);
            result.headAndTorso = BuildFilteredSubMeshAsset(src, headAndTorsoSet, $"{prefix}_HeadAndTorso", headTorsoPath);
            return result;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(temp);
        }
    }

    private static Mesh BuildFilteredSubMeshAsset(Mesh src, HashSet<int> allowedBones, string meshName, string assetPath)
    {
        if (src == null || allowedBones == null || allowedBones.Count == 0) return null;

        BoneWeight[] weights = src.boneWeights;
        bool[] keepVert = new bool[src.vertexCount];
        for (int v = 0; v < weights.Length && v < keepVert.Length; v++)
        {
            BoneWeight bw = weights[v];
            float w = 0f;
            if (allowedBones.Contains(bw.boneIndex0)) w += bw.weight0;
            if (allowedBones.Contains(bw.boneIndex1)) w += bw.weight1;
            if (allowedBones.Contains(bw.boneIndex2)) w += bw.weight2;
            if (allowedBones.Contains(bw.boneIndex3)) w += bw.weight3;
            keepVert[v] = w >= 0.05f;
        }

        // สร้าง Clean Mesh ใหม่เอี่ยม (ไม่ Instantiate จาก FBX เพื่อไม่ติด m_MeshLodInfo ของ Unity 6 ที่ทำเกิด Error แดง!)
        Mesh filteredMesh = new Mesh();
        filteredMesh.name = meshName;
        if (src.vertexCount > 65535)
            filteredMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;

        filteredMesh.vertices = src.vertices;
        Vector3[] norms = src.normals;
        if (norms != null && norms.Length == src.vertexCount) filteredMesh.normals = norms;
        Vector4[] tangs = src.tangents;
        if (tangs != null && tangs.Length == src.vertexCount) filteredMesh.tangents = tangs;
        Vector2[] uv0 = src.uv;
        if (uv0 != null && uv0.Length == src.vertexCount) filteredMesh.uv = uv0;
        Vector2[] uv2 = src.uv2;
        if (uv2 != null && uv2.Length == src.vertexCount) filteredMesh.uv2 = uv2;
        filteredMesh.boneWeights = weights;
        filteredMesh.bindposes = src.bindposes;

        var validSubMeshes = new List<int[]>(src.subMeshCount);
        int keptTriangles = 0;
        for (int sub = 0; sub < src.subMeshCount; sub++)
        {
            int[] tris = src.GetTriangles(sub);
            var kept = new List<int>(tris.Length / 2);
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                int a = tris[t];
                int b = tris[t + 1];
                int c = tris[t + 2];
                if (keepVert[a] && keepVert[b] && keepVert[c])
                {
                    kept.Add(a);
                    kept.Add(b);
                    kept.Add(c);
                    keptTriangles++;
                }
            }
            if (kept.Count > 0)
                validSubMeshes.Add(kept.ToArray());
        }

        if (keptTriangles == 0 || validSubMeshes.Count == 0)
        {
            UnityEngine.Object.DestroyImmediate(filteredMesh);
            return null;
        }

        filteredMesh.subMeshCount = validSubMeshes.Count;
        for (int s = 0; s < validSubMeshes.Count; s++)
            filteredMesh.SetTriangles(validSubMeshes[s], s, calculateBounds: false);
        filteredMesh.RecalculateBounds();
        filteredMesh.UploadMeshData(false);

        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
        if (existing != null)
        {
            EditorUtility.CopySerialized(filteredMesh, existing);
            UnityEngine.Object.DestroyImmediate(filteredMesh);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        AssetDatabase.CreateAsset(filteredMesh, assetPath);
        EditorUtility.SetDirty(filteredMesh);
        return filteredMesh;
    }

    private static CalibratedSockets CalibrateDoubleLSockets(GameObject femaleBasePrefab)
    {
        var cal = new CalibratedSockets();
        GameObject dlPrefab = LoadGo(DoubleLModelDir + "/Armature (1).prefab");
        if (dlPrefab == null || femaleBasePrefab == null) return cal;

        GameObject dlTemp = UnityEngine.Object.Instantiate(dlPrefab, Vector3.zero, Quaternion.identity);
        GameObject qTemp = UnityEngine.Object.Instantiate(femaleBasePrefab, Vector3.zero, Quaternion.identity);
        try
        {
            Transform dlSword = FindChildRecursive(dlTemp.transform, "SM_Wep_Sword_03");
            Transform dlShield = FindChildRecursive(dlTemp.transform, "SM_Wep_Shield_01");

            Transform dlRHand = FindChildRecursive(dlTemp.transform, "Right_Hand");
            Transform dlRMid = FindChildRecursive(dlTemp.transform, "Right_MiddleProximal");
            Transform dlRIdx = FindChildRecursive(dlTemp.transform, "Right_IndexProximal");
            Transform dlRPink = FindChildRecursive(dlTemp.transform, "Right_PinkyProximal");

            Transform qRHand = FindChildRecursive(qTemp.transform, "hand_r");
            Transform qRMid = FindChildRecursive(qTemp.transform, "middle_01_r");
            Transform qRIdx = FindChildRecursive(qTemp.transform, "index_01_r");
            Transform qRPink = FindChildRecursive(qTemp.transform, "pinky_01_r");

            if (dlSword != null && dlRHand != null && dlRMid != null && dlRIdx != null && dlRPink != null &&
                qRHand != null && qRMid != null && qRIdx != null && qRPink != null)
            {
                Quaternion dlBasis = BuildAnatomicalBasis(dlRHand.position, dlRMid.position, dlRIdx.position, dlRPink.position);
                Quaternion qBasis = BuildAnatomicalBasis(qRHand.position, qRMid.position, qRIdx.position, qRPink.position);

                Quaternion relRot = Quaternion.Inverse(dlBasis) * dlSword.rotation;
                Vector3 relPos = Quaternion.Inverse(dlBasis) * (dlSword.position - dlRHand.position);

                Quaternion targetWorldRot = qBasis * relRot;
                Vector3 targetWorldPos = qRHand.position + (qBasis * relPos);

                cal.swordLocalEuler = (Quaternion.Inverse(qRHand.rotation) * targetWorldRot).eulerAngles;
                cal.swordLocalPos = qRHand.InverseTransformPoint(targetWorldPos);
                cal.valid = true;
            }

            Transform dlLForearm = FindChildRecursive(dlTemp.transform, "Left_LowerArm");
            Transform dlLHand = FindChildRecursive(dlTemp.transform, "Left_Hand");
            Transform dlLMid = FindChildRecursive(dlTemp.transform, "Left_MiddleProximal");
            Transform dlLIdx = FindChildRecursive(dlTemp.transform, "Left_IndexProximal");
            Transform dlLPink = FindChildRecursive(dlTemp.transform, "Left_PinkyProximal");

            Transform qLForearm = FindChildRecursive(qTemp.transform, "lowerarm_l");
            Transform qLHand = FindChildRecursive(qTemp.transform, "hand_l");
            Transform qLMid = FindChildRecursive(qTemp.transform, "middle_01_l");
            Transform qLIdx = FindChildRecursive(qTemp.transform, "index_01_l");
            Transform qLPink = FindChildRecursive(qTemp.transform, "pinky_01_l");

            if (dlShield != null && dlLForearm != null && dlLHand != null && dlLIdx != null && dlLPink != null &&
                qLForearm != null && qLHand != null && qLIdx != null && qLPink != null)
            {
                bool attachHand = dlShield.parent != null && dlShield.parent.name.IndexOf("Hand", StringComparison.OrdinalIgnoreCase) >= 0;
                cal.shieldAttachToLeftHand = attachHand;

                Transform dlParent = attachHand ? dlLHand : dlLForearm;
                Transform qParent = attachHand ? qLHand : qLForearm;

                Quaternion dlBasis = attachHand && dlLMid != null
                    ? BuildAnatomicalBasis(dlLHand.position, dlLMid.position, dlLIdx.position, dlLPink.position)
                    : BuildAnatomicalBasis(dlLForearm.position, dlLHand.position, dlLIdx.position, dlLPink.position);
                Quaternion qBasis = attachHand && qLMid != null
                    ? BuildAnatomicalBasis(qLHand.position, qLMid.position, qLIdx.position, qLPink.position)
                    : BuildAnatomicalBasis(qLForearm.position, qLHand.position, qLIdx.position, qLPink.position);

                Quaternion relRot = Quaternion.Inverse(dlBasis) * dlShield.rotation;
                Vector3 relPos = Quaternion.Inverse(dlBasis) * (dlShield.position - dlParent.position);

                Quaternion targetWorldRot = qBasis * relRot;
                Vector3 targetWorldPos = qParent.position + (qBasis * relPos);

                cal.shieldLocalEuler = (Quaternion.Inverse(qParent.rotation) * targetWorldRot).eulerAngles;
                cal.shieldLocalPos = qParent.InverseTransformPoint(targetWorldPos);
                cal.valid = true;
            }

            // คำนวณ Sword_Back และ BackFashionSocket ด้วยแกนกายวิภาคของแผ่นหลัง (spine_03) เพื่อไม่ให้ดาบแทงทะลุลำตัวเด็ดขาด!
            Transform qChest = FindChildRecursive(qTemp.transform, "spine_03") ?? FindChildRecursive(qTemp.transform, "spine_02");
            Transform qHead = FindChildRecursive(qTemp.transform, "Head");
            Transform qClavL = FindChildRecursive(qTemp.transform, "clavicle_l") ?? FindChildRecursive(qTemp.transform, "upperarm_l");
            Transform qClavR = FindChildRecursive(qTemp.transform, "clavicle_r") ?? FindChildRecursive(qTemp.transform, "upperarm_r");
            Transform qEyes = FindChildRecursive(qTemp.transform, "Eyes");

            if (qChest != null && qHead != null && qClavL != null && qClavR != null)
            {
                Vector3 up = (qHead.position - qChest.position).normalized;
                Vector3 right = (qClavR.position - qClavL.position).normalized;
                Vector3 forward = Vector3.Cross(up, right).normalized;

                // ตรวจทิศทาง "หน้าตัวละคร" ให้ชัวร์ 100% จากตำแหน่งดวงตาหรือปลายเท้า (ball_l)
                Transform qBallL = FindChildRecursive(qTemp.transform, "ball_l");
                Transform qFootL = FindChildRecursive(qTemp.transform, "foot_l");
                if (qBallL != null && qFootL != null)
                {
                    if (Vector3.Dot(forward, qBallL.position - qFootL.position) < 0f)
                        forward = -forward;
                }
                else if (qEyes != null)
                {
                    if (Vector3.Dot(forward, qEyes.position - qHead.position) < 0f)
                        forward = -forward;
                }

                // BackFashionSocket: อยู่หลังสะบักพอดี (+Z = หน้า, -Z = หลัง, +Y = ขึ้น, +X = ขวา)
                Vector3 fashionWorldPos = qChest.position - forward * 0.145f + up * 0.14f;
                Quaternion fashionWorldRot = Quaternion.LookRotation(forward, up);
                cal.backFashionLocalPos = qChest.InverseTransformPoint(fashionWorldPos);
                cal.backFashionLocalEuler = (Quaternion.Inverse(qChest.rotation) * fashionWorldRot).eulerAngles;

                // Sword_Back: ด้ามโผล่เหนือไหล่ขวาอย่างสง่างาม ใบดาบแบนแนบขนานแผ่นหลัง เฉียง 40° ลงสะโพกซ้ายและเอียงออกด้านหลังเล็กน้อย (ปลายดาบไม่ลากพื้นและไม่ทิ่มน่อง 100%!)
                GameObject knightSword = LoadGo(DoubleLModelDir + "/SM_Wep_Sword_03.fbx");
                Vector3 swordBladeAxis = MeasurePrimaryAxis(knightSword, out Bounds swordBounds, out _);
                Vector3 sz = swordBounds.size;
                Vector3 swordFlatNormal;
                if (sz.x <= sz.y && sz.x <= sz.z) swordFlatNormal = Vector3.right;
                else if (sz.y <= sz.x && sz.y <= sz.z) swordFlatNormal = Vector3.up;
                else swordFlatNormal = Vector3.forward;
                swordFlatNormal = Vector3.ProjectOnPlane(swordFlatNormal, swordBladeAxis);
                if (swordFlatNormal.sqrMagnitude < 1e-4f) swordFlatNormal = Vector3.forward;
                swordFlatNormal.Normalize();

                Quaternion swordLocalBasis = Quaternion.LookRotation(swordFlatNormal, swordBladeAxis);
                Vector3 targetBackBladeDir = (-right * 0.64f - up * 0.76f - forward * 0.08f).normalized;
                Vector3 targetBackFlatNormal = Vector3.ProjectOnPlane(-forward, targetBackBladeDir).normalized;
                Quaternion targetBackWorldRot = Quaternion.LookRotation(targetBackFlatNormal, targetBackBladeDir);
                Quaternion alignBlade = targetBackWorldRot * Quaternion.Inverse(swordLocalBasis);

                Vector3 backWorldPos = qChest.position - forward * 0.175f + up * 0.34f + right * 0.17f;
                cal.swordBackLocalPos = qChest.InverseTransformPoint(backWorldPos);
                cal.swordBackLocalEuler = (Quaternion.Inverse(qChest.rotation) * alignBlade).eulerAngles;
                cal.backValid = true;
            }

            // เทียบสเกลและแกนของอาวุธแต่ละทรงให้เข้ามือเท่ากับ SM_Wep_Sword_03 / SM_Wep_Shield_01 เป๊ะๆ
            GameObject refSword = LoadGo(DoubleLModelDir + "/SM_Wep_Sword_03.fbx");
            GameObject refShield = LoadGo(DoubleLModelDir + "/SM_Wep_Shield_01.fbx");
            CalibrateAltWeapon(LoadGo(QuaterniusRoot + "/Weapons/Sword_Bronze.fbx"), refSword, desiredLength: 1.06f,
                out cal.bronzeSwordOffsetPos, out cal.bronzeSwordOffsetEuler, out cal.bronzeSwordNormScale);
            CalibrateAltWeapon(LoadGo(GreatSwordTitanPath), refSword, desiredLength: 1.48f,
                out cal.greatSwordOffsetPos, out cal.greatSwordOffsetEuler, out cal.greatSwordNormScale);
            CalibrateAltShield(LoadGo(QuaterniusRoot + "/Weapons/Shield_Wooden.fbx"), refShield, desiredDiameter: 0.62f,
                out cal.woodenShieldOffsetPos, out cal.woodenShieldOffsetEuler, out cal.woodenShieldNormScale);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(dlTemp);
            UnityEngine.Object.DestroyImmediate(qTemp);
        }

        return cal;
    }

    private static Vector3 MeasurePrimaryAxis(GameObject prefab, out Bounds localBounds, out float length)
    {
        localBounds = new Bounds(Vector3.zero, Vector3.one);
        length = 1f;
        if (prefab == null) return Vector3.up;

        GameObject tmp = UnityEngine.Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
        try
        {
            var rends = tmp.GetComponentsInChildren<Renderer>(true);
            bool has = false;
            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] == null) continue;
                if (!has) { localBounds = rends[i].bounds; has = true; }
                else localBounds.Encapsulate(rends[i].bounds);
            }
            Vector3 s = localBounds.size;
            if (s.x >= s.y && s.x >= s.z)
            {
                length = Mathf.Max(0.01f, s.x);
                return Mathf.Abs(localBounds.max.x) >= Mathf.Abs(localBounds.min.x) ? Vector3.right : Vector3.left;
            }
            if (s.y >= s.x && s.y >= s.z)
            {
                length = Mathf.Max(0.01f, s.y);
                return Mathf.Abs(localBounds.max.y) >= Mathf.Abs(localBounds.min.y) ? Vector3.up : Vector3.down;
            }
            length = Mathf.Max(0.01f, s.z);
            return Mathf.Abs(localBounds.max.z) >= Mathf.Abs(localBounds.min.z) ? Vector3.forward : Vector3.back;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(tmp);
        }
    }

    private static void CalibrateAltWeapon(GameObject altPrefab, GameObject refSwordPrefab, float desiredLength, out Vector3 offsetPos, out Vector3 offsetEuler, out float normScale)
    {
        offsetPos = Vector3.zero;
        offsetEuler = Vector3.zero;
        normScale = 1f;
        if (altPrefab == null || refSwordPrefab == null) return;

        Vector3 refAxis = MeasurePrimaryAxis(refSwordPrefab, out Bounds refBounds, out _);
        Vector3 altAxis = MeasurePrimaryAxis(altPrefab, out Bounds altBounds, out float altLen);
        if (altLen <= 0.001f) return;

        normScale = Mathf.Clamp(desiredLength / altLen, 0.005f, 20f);
        Quaternion rot = Quaternion.FromToRotation(altAxis, refAxis);
        offsetEuler = rot.eulerAngles;

        // เลื่อนด้ามจับ (18% จากปลายด้าม) ให้มาอยู่ตรงจุดจับของ SM_Wep_Sword_03 พอดี
        Vector3 altHandlePoint = altBounds.center - altAxis * (altLen * 0.34f);
        Vector3 refHandlePoint = refBounds.center - refAxis * (Vector3.Dot(refBounds.size, new Vector3(Mathf.Abs(refAxis.x), Mathf.Abs(refAxis.y), Mathf.Abs(refAxis.z))) * 0.34f);
        offsetPos = refHandlePoint - (rot * (altHandlePoint * normScale));
    }

    private static void CalibrateAltShield(GameObject altPrefab, GameObject refShieldPrefab, float desiredDiameter, out Vector3 offsetPos, out Vector3 offsetEuler, out float normScale)
    {
        offsetPos = Vector3.zero;
        offsetEuler = Vector3.zero;
        normScale = 1f;
        if (altPrefab == null || refShieldPrefab == null) return;

        MeasurePrimaryAxis(refShieldPrefab, out Bounds refB, out _);
        MeasurePrimaryAxis(altPrefab, out Bounds altB, out float altMax);
        if (altMax <= 0.001f) return;

        normScale = Mathf.Clamp(desiredDiameter / altMax, 0.01f, 20f);
        Vector3 refThin = GetThinnestAxis(refB.size);
        Vector3 altThin = GetThinnestAxis(altB.size);
        Quaternion rot = Quaternion.FromToRotation(altThin, refThin);
        offsetEuler = rot.eulerAngles;
        offsetPos = refB.center - (rot * (altB.center * normScale));
    }

    private static Vector3 GetThinnestAxis(Vector3 s)
    {
        if (s.x <= s.y && s.x <= s.z) return Vector3.right;
        if (s.y <= s.x && s.y <= s.z) return Vector3.up;
        return Vector3.forward;
    }

    private static BuiltFashionMeshes BuildOrUpdateFashionMeshes()
    {
        return new BuiltFashionMeshes
        {
            royalCape = SaveOrUpdateMeshAsset(CreateRoyalCapeMesh(), RoyalCapeMeshPath),
            mysticHalo = SaveOrUpdateMeshAsset(CreateMysticHaloMesh(), MysticHaloMeshPath),
            mysticWings = SaveOrUpdateMeshAsset(CreateMysticWingsMesh(), MysticWingsMeshPath)
        };
    }

    private static Mesh SaveOrUpdateMeshAsset(Mesh mesh, string assetPath)
    {
        if (mesh == null) return null;
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
        if (existing != null)
        {
            EditorUtility.CopySerialized(mesh, existing);
            UnityEngine.Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(existing);
            return existing;
        }
        AssetDatabase.CreateAsset(mesh, assetPath);
        EditorUtility.SetDirty(mesh);
        return mesh;
    }

    private static Mesh CreateRoyalCapeMesh()
    {
        // ผ้าคลุมอัศวิน 3D ทรงหางบานโค้งรับแผ่นหลัง (Double-Sided) ห้อยจากไหล่ (y=0) ลงถึงน่อง (y=-1.08) ด้านหลัง (-z)
        const int cols = 7;
        const int rows = 10;
        var verts = new List<Vector3>((cols + 1) * (rows + 1));
        var uvs = new List<Vector2>((cols + 1) * (rows + 1));
        var tris = new List<int>(cols * rows * 12);

        for (int r = 0; r <= rows; r++)
        {
            float v = r / (float)rows;
            float halfW = Mathf.Lerp(0.20f, 0.44f, Mathf.Pow(v, 0.85f));
            float y = -v * 1.06f;
            float zCurve = -0.02f - v * 0.18f - Mathf.Sin(v * Mathf.PI) * 0.04f;
            for (int c = 0; c <= cols; c++)
            {
                float u = c / (float)cols;
                float nx = (u - 0.5f) * 2f; // -1..1
                float x = nx * halfW;
                // โค้งโอบไหล่ด้านบนและเป็นลอนพลิ้วเล็กน้อยด้านล่าง
                float shoulderWrap = (1f - v) * (nx * nx) * 0.06f;
                float ripple = v * Mathf.Sin(nx * Mathf.PI * 2f) * 0.018f;
                verts.Add(new Vector3(x, y, zCurve + shoulderWrap + ripple));
                uvs.Add(new Vector2(u, 1f - v));
            }
        }

        int stride = cols + 1;
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                int i0 = r * stride + c;
                int i1 = i0 + 1;
                int i2 = i0 + stride;
                int i3 = i2 + 1;
                // หน้าผ้าคลุม
                tris.Add(i0); tris.Add(i2); tris.Add(i1);
                tris.Add(i1); tris.Add(i2); tris.Add(i3);
                // ด้านในผ้าคลุม (ไม่ทะลุโปร่งใสเวลาหมุนกล้อง)
                tris.Add(i0); tris.Add(i1); tris.Add(i2);
                tris.Add(i1); tris.Add(i3); tris.Add(i2);
            }
        }

        var mesh = new Mesh { name = "Fashion_RoyalCape" };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh CreateMysticHaloMesh()
    {
        // วงแหวนรัศมี 3D ลอยด้านหลังไหล่ (สำหรับระดับ Mystic แสงส้ม/มืดดำ)
        const int segs = 32;
        const float outerR = 0.34f;
        const float innerR = 0.285f;
        const float halfThick = 0.014f;

        var verts = new List<Vector3>(segs * 4);
        var uvs = new List<Vector2>(segs * 4);
        var tris = new List<int>(segs * 24);

        for (int i = 0; i < segs; i++)
        {
            float a = (i / (float)segs) * Mathf.PI * 2f;
            float ca = Mathf.Cos(a);
            float sa = Mathf.Sin(a);
            float u = i / (float)segs;
            verts.Add(new Vector3(ca * outerR, sa * outerR, halfThick));
            verts.Add(new Vector3(ca * innerR, sa * innerR, halfThick));
            verts.Add(new Vector3(ca * outerR, sa * outerR, -halfThick));
            verts.Add(new Vector3(ca * innerR, sa * innerR, -halfThick));
            uvs.Add(new Vector2(u, 1f));
            uvs.Add(new Vector2(u, 0f));
            uvs.Add(new Vector2(u, 1f));
            uvs.Add(new Vector2(u, 0f));
        }

        for (int i = 0; i < segs; i++)
        {
            int next = (i + 1) % segs;
            int a0 = i * 4;
            int b0 = next * 4;
            // Front face
            tris.Add(a0 + 0); tris.Add(b0 + 0); tris.Add(a0 + 1);
            tris.Add(a0 + 1); tris.Add(b0 + 0); tris.Add(b0 + 1);
            // Back face
            tris.Add(a0 + 2); tris.Add(a0 + 3); tris.Add(b0 + 2);
            tris.Add(a0 + 3); tris.Add(b0 + 3); tris.Add(b0 + 2);
            // Outer rim
            tris.Add(a0 + 0); tris.Add(a0 + 2); tris.Add(b0 + 0);
            tris.Add(b0 + 0); tris.Add(a0 + 2); tris.Add(b0 + 2);
            // Inner rim
            tris.Add(a0 + 1); tris.Add(b0 + 1); tris.Add(a0 + 3);
            tris.Add(b0 + 1); tris.Add(b0 + 3); tris.Add(a0 + 3);
        }

        var mesh = new Mesh { name = "Fashion_MysticHalo" };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh CreateMysticWingsMesh()
    {
        // ปีกพลังงาน 3 แฉกคู่ซ้าย-ขวา สไตล์แฟนตาซี RPG ลอยอยู่หลังสะบัก (Double-Sided 3D)
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();

        Vector3[][] feathers =
        {
            // ปีกแฉกบน (ยาวและกางสูงสง่า)
            new[]
            {
                new Vector3(0.10f, 0.06f, -0.06f),
                new Vector3(0.46f, 0.34f, -0.18f),
                new Vector3(0.92f, 0.48f, -0.32f),
                new Vector3(0.48f, 0.14f, -0.20f)
            },
            // ปีกแฉกกลาง
            new[]
            {
                new Vector3(0.10f, 0.00f, -0.06f),
                new Vector3(0.42f, 0.06f, -0.18f),
                new Vector3(0.76f, 0.04f, -0.28f),
                new Vector3(0.38f, -0.10f, -0.18f)
            },
            // ปีกแฉกล่าง
            new[]
            {
                new Vector3(0.09f, -0.06f, -0.06f),
                new Vector3(0.32f, -0.14f, -0.16f),
                new Vector3(0.56f, -0.34f, -0.24f),
                new Vector3(0.24f, -0.26f, -0.15f)
            }
        };

        for (int side = -1; side <= 1; side += 2)
        {
            for (int f = 0; f < feathers.Length; f++)
            {
                int baseIdx = verts.Count;
                for (int p = 0; p < 4; p++)
                {
                    Vector3 v = feathers[f][p];
                    v.x *= side;
                    verts.Add(v);
                    uvs.Add(new Vector2(p / 3f, f / 2f));
                }
                // Double-sided quad
                tris.Add(baseIdx + 0); tris.Add(baseIdx + 1); tris.Add(baseIdx + 2);
                tris.Add(baseIdx + 0); tris.Add(baseIdx + 2); tris.Add(baseIdx + 3);
                tris.Add(baseIdx + 0); tris.Add(baseIdx + 2); tris.Add(baseIdx + 1);
                tris.Add(baseIdx + 0); tris.Add(baseIdx + 3); tris.Add(baseIdx + 2);
            }
        }

        var mesh = new Mesh { name = "Fashion_MysticWings" };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static readonly string[] AllGameplayAnimatorControllerPaths =
    {
        BaseAnimatorControllerPath,
        "Assets/_Project/Prefabs/ElaraMageAnimator.controller",
        "Assets/Organ/MonsterSystem/Animations/AC_Monster_Base.controller",
        "Assets/_Project/Prefabs/BossGolemAnimator.controller"
    };

    [MenuItem("Tools/Kingdom of the Titans/Smooth All Game Animator Transitions")]
    public static void SmoothRollAnimatorTransitions()
    {
        int totalControllers = 0;
        int totalTunedTransitions = 0;

        for (int c = 0; c < AllGameplayAnimatorControllerPaths.Length; c++)
        {
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(AllGameplayAnimatorControllerPaths[c]);
            if (ctrl == null) continue;

            int tunedHere = 0;
            for (int l = 0; l < ctrl.layers.Length; l++)
            {
                var sm = ctrl.layers[l].stateMachine;
                if (sm == null) continue;
                tunedHere += TuneSeamlessStatesRecursive(sm);
            }

            if (tunedHere > 0)
            {
                EditorUtility.SetDirty(ctrl);
                totalControllers++;
                totalTunedTransitions += tunedHere;
            }
        }

        if (totalControllers > 0)
        {
            AssetDatabase.SaveAssets();
            Debug.Log($"[QuaterniusModularHeroBuilder] Seamless Animation Pass complete: tuned {totalTunedTransitions} transitions across {totalControllers} Animator Controllers.");
        }
    }

    private static int TuneSeamlessStatesRecursive(AnimatorStateMachine sm)
    {
        int tuned = 0;

        // 1) ปรับ AnyState Transitions ให้เบลนด์นุ่มนวล (0.09s-0.12s) และไม่ตัดเด้งเข้าตัวเอง
        if (sm.anyStateTransitions != null)
        {
            foreach (var tr in sm.anyStateTransitions)
            {
                if (tr == null || tr.destinationState == null) continue;
                string dst = tr.destinationState.name ?? string.Empty;
                float targetDur = dst.IndexOf("Death", StringComparison.OrdinalIgnoreCase) >= 0 ? 0.12f
                    : (dst.IndexOf("Roll", StringComparison.OrdinalIgnoreCase) >= 0 ? 0.09f : 0.10f);

                if (!tr.hasFixedDuration) { tr.hasFixedDuration = true; tuned++; }
                if (tr.duration < targetDur - 0.005f) { tr.duration = targetDur; tuned++; }
                if (tr.canTransitionToSelf) { tr.canTransitionToSelf = false; tuned++; }
                if (tr.interruptionSource == TransitionInterruptionSource.None)
                {
                    tr.interruptionSource = TransitionInterruptionSource.SourceThenDestination;
                    tr.orderedInterruption = true;
                    tuned++;
                }
            }
        }

        // 2) ปรับทุก State Transition ให้เชื่อมกันไร้รอยต่อ + Interruptible กลางทางได้ไม่ค้างรอจบเบลนด์
        foreach (var child in sm.states)
        {
            var st = child.state;
            if (st == null) continue;
            string stName = st.name ?? string.Empty;
            bool isRollState = stName.Equals("Roll", StringComparison.OrdinalIgnoreCase) ||
                               stName.Equals("Great Sword Roll", StringComparison.OrdinalIgnoreCase);
            bool isCombatAction = stName.IndexOf("Attack", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  stName.IndexOf("Slash", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  stName.IndexOf("Skill", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  stName.IndexOf("Cast", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  stName.IndexOf("Hit", StringComparison.OrdinalIgnoreCase) >= 0;
            bool isLocomotion = stName.IndexOf("Idle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                stName.IndexOf("Locomotion", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                stName.IndexOf("Walk", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                stName.IndexOf("Run", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                stName.IndexOf("Crouch", StringComparison.OrdinalIgnoreCase) >= 0;

            if (isRollState && Mathf.Abs(st.speed - 1.65f) > 0.02f)
            {
                st.speed = 1.65f;
                tuned++;
            }

            foreach (var tr in st.transitions)
            {
                if (tr == null) continue;
                string dstName = tr.destinationState != null ? (tr.destinationState.name ?? string.Empty) : string.Empty;
                bool toRoll = dstName.Equals("Roll", StringComparison.OrdinalIgnoreCase) ||
                              dstName.Equals("Great Sword Roll", StringComparison.OrdinalIgnoreCase);
                bool toJumpOrFall = dstName.IndexOf("Jump", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    dstName.IndexOf("Fall", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    dstName.IndexOf("Land", StringComparison.OrdinalIgnoreCase) >= 0;
                bool toAttack = dstName.IndexOf("Attack", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                dstName.IndexOf("Slash", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                dstName.IndexOf("Skill", StringComparison.OrdinalIgnoreCase) >= 0;

                if (!tr.hasFixedDuration) { tr.hasFixedDuration = true; tuned++; }

                if (isRollState)
                {
                    if (Mathf.Abs(tr.duration - 0.20f) > 0.01f) { tr.duration = 0.20f; tuned++; }
                    if (tr.hasExitTime && Mathf.Abs(tr.exitTime - 0.78f) > 0.01f) { tr.exitTime = 0.78f; tuned++; }
                }
                else if (toRoll)
                {
                    if (Mathf.Abs(tr.duration - 0.09f) > 0.01f) { tr.duration = 0.09f; tuned++; }
                }
                else if (toJumpOrFall)
                {
                    float want = dstName.IndexOf("Land", StringComparison.OrdinalIgnoreCase) >= 0 ? 0.14f : 0.10f;
                    if (tr.duration < want - 0.005f || tr.duration > 0.26f) { tr.duration = want; tuned++; }
                }
                else if (toAttack)
                {
                    if (tr.duration < 0.11f || tr.duration > 0.22f) { tr.duration = 0.12f; tuned++; }
                }
                else if (isCombatAction)
                {
                    // หางท่าโจมตี/สกิล/โดนตี -> กลับท่าเดิน/ยืน: เบลนด์นุ่ม 0.18s เชื่อมแขนขาเนียนสนิท!
                    if (tr.duration < 0.17f || tr.duration > 0.28f) { tr.duration = 0.18f; tuned++; }
                }
                else if (isLocomotion)
                {
                    // ยืน <-> เดิน <-> วิ่ง <-> นั่งย่อง <-> ตั้งการ์ด <-> ชักดาบ: เบลนด์นุ่ม 0.16s
                    if (tr.duration < 0.15f || tr.duration > 0.26f) { tr.duration = 0.16f; tuned++; }
                }
                else
                {
                    if (tr.duration < 0.12f) { tr.duration = 0.14f; tuned++; }
                }

                // เปิด Interruptible (ยกเว้นท่า Death) เพื่อให้กดกลิ้ง/เปลี่ยนทิศ/คอมโบแทรกกลางเบลนด์ได้ลื่นทันที
                bool isDeath = stName.IndexOf("Death", StringComparison.OrdinalIgnoreCase) >= 0 ||
                               dstName.IndexOf("Death", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isDeath && tr.interruptionSource == TransitionInterruptionSource.None)
                {
                    tr.interruptionSource = TransitionInterruptionSource.SourceThenDestination;
                    tr.orderedInterruption = true;
                    tuned++;
                }
            }
        }

        foreach (var sub in sm.stateMachines)
        {
            if (sub.stateMachine != null)
                tuned += TuneSeamlessStatesRecursive(sub.stateMachine);
        }
        return tuned;
    }

    private static void UpgradeHovlMagicEffectsMaterialsToUrp()
    {
        const string hovlMatDir = "Assets/Hovl Studio/Magic effects pack/Materials";
        if (!AssetDatabase.IsValidFolder(hovlMatDir)) return;

        Shader urpPart = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        if (urpPart == null) return;

        string[] guids = AssetDatabase.FindAssets("t:Material", new[] { hovlMatDir });
        int upgraded = 0;
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) continue;

            string curShaderName = mat.shader != null ? mat.shader.name : string.Empty;
            bool isAlreadyUrpPart = curShaderName.Equals("Universal Render Pipeline/Particles/Unlit", StringComparison.Ordinal);
            bool isOpaqueFloor = mat.name.IndexOf("Floor", StringComparison.OrdinalIgnoreCase) >= 0;
            if (curShaderName.StartsWith("Universal Render Pipeline/", StringComparison.Ordinal) && !isAlreadyUrpPart)
                continue;

            Texture mainTex = null;
            Vector2 texScale = Vector2.one;
            Vector2 texOffset = Vector2.zero;
            if (mat.HasProperty("_BaseMap") && mat.GetTexture("_BaseMap") != null)
            {
                mainTex = mat.GetTexture("_BaseMap");
                texScale = mat.GetTextureScale("_BaseMap");
                texOffset = mat.GetTextureOffset("_BaseMap");
            }
            else if (mat.HasProperty("_MainTex") && mat.GetTexture("_MainTex") != null)
            {
                mainTex = mat.GetTexture("_MainTex");
                texScale = mat.GetTextureScale("_MainTex");
                texOffset = mat.GetTextureOffset("_MainTex");
            }

            Color col = Color.white;
            if (mat.HasProperty("_BaseColor")) col = mat.GetColor("_BaseColor");
            else if (mat.HasProperty("_TintColor")) col = mat.GetColor("_TintColor");
            else if (mat.HasProperty("_Color")) col = mat.GetColor("_Color");

            if (isOpaqueFloor && urpLit != null)
            {
                mat.shader = urpLit;
                if (mainTex != null && mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", mainTex);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
                EditorUtility.SetDirty(mat);
                upgraded++;
                continue;
            }

            // จำแนกโหมด Alpha-Blend (ควัน/หิน/รอยแตก/ผลึก) vs Additive (แสง/ออร่า/วงเวท/คลื่นดาบ/สายฟ้า/Additive.mat)
            bool isAlphaBlend = mat.name.IndexOf("Smoke", StringComparison.OrdinalIgnoreCase) >= 0
                             || mat.name.IndexOf("Stone", StringComparison.OrdinalIgnoreCase) >= 0
                             || mat.name.IndexOf("Crater", StringComparison.OrdinalIgnoreCase) >= 0
                             || mat.name.IndexOf("Crack", StringComparison.OrdinalIgnoreCase) >= 0
                             || mat.name.IndexOf("Crystal", StringComparison.OrdinalIgnoreCase) >= 0
                             || mat.name.IndexOf("Ice", StringComparison.OrdinalIgnoreCase) >= 0
                             || mat.name.IndexOf("Snow", StringComparison.OrdinalIgnoreCase) >= 0;

            mat.shader = urpPart;
            if (mainTex != null)
            {
                if (mat.HasProperty("_BaseMap")) { mat.SetTexture("_BaseMap", mainTex); mat.SetTextureScale("_BaseMap", texScale); mat.SetTextureOffset("_BaseMap", texOffset); }
                if (mat.HasProperty("_MainTex")) { mat.SetTexture("_MainTex", mainTex); mat.SetTextureScale("_MainTex", texScale); mat.SetTextureOffset("_MainTex", texOffset); }
            }
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", col);
            mat.SetOverrideTag("RenderType", "Transparent");
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", isAlphaBlend ? 0f : 2f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)(isAlphaBlend ? BlendMode.OneMinusSrcAlpha : BlendMode.One));
            if (mat.HasProperty("_SrcBlendAlpha")) mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            if (mat.HasProperty("_DstBlendAlpha")) mat.SetFloat("_DstBlendAlpha", (float)(isAlphaBlend ? BlendMode.OneMinusSrcAlpha : BlendMode.One));
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.renderQueue = 3020;
            EditorUtility.SetDirty(mat);
            upgraded++;
        }

        if (upgraded > 0)
            Debug.Log($"[QuaterniusModularHeroBuilder] Upgraded {upgraded} Hovl Studio Magic Effects FREE materials to URP (0% pink!).");
    }

    private static void ConfigureBlinkRollAnimations()
    {
        if (!AssetDatabase.IsValidFolder(BlinkMovementAnimDir)) return;
        string[] rollFiles = { "RollForward.fbx", "RollBackward.fbx", "RollLeft.fbx", "RollRight.fbx" };
        for (int i = 0; i < rollFiles.Length; i++)
        {
            string path = BlinkMovementAnimDir + "/" + rollFiles[i];
            var mi = AssetImporter.GetAtPath(path) as ModelImporter;
            if (mi == null) continue;

            ModelImporterClipAnimation[] clips = mi.clipAnimations;
            if (clips == null || clips.Length == 0)
                clips = mi.defaultClipAnimations;
            if (clips == null || clips.Length == 0) continue;

            bool dirty = false;
            for (int c = 0; c < clips.Length; c++)
            {
                // ปิด heightFromFeet เพื่อแก้บัคตัวพับเป็นรูปตัวยู (∩) เวลาตีลังกากลิ้งหลบ!
                if (clips[c].heightFromFeet) { clips[c].heightFromFeet = false; dirty = true; }
                if (!clips[c].lockRootHeightY) { clips[c].lockRootHeightY = true; dirty = true; }
                if (!clips[c].keepOriginalPositionY) { clips[c].keepOriginalPositionY = true; dirty = true; }
                if (!clips[c].lockRootRotation) { clips[c].lockRootRotation = true; dirty = true; }
                if (!clips[c].keepOriginalOrientation) { clips[c].keepOriginalOrientation = true; dirty = true; }
                if (!clips[c].lockRootPositionXZ) { clips[c].lockRootPositionXZ = true; dirty = true; }
                if (!clips[c].keepOriginalPositionXZ) { clips[c].keepOriginalPositionXZ = true; dirty = true; }
            }
            if (dirty)
            {
                mi.clipAnimations = clips;
                mi.SaveAndReimport();
            }
        }
    }

    private static Quaternion BuildAnatomicalBasis(Vector3 origin, Vector3 forwardTarget, Vector3 sideA, Vector3 sideB)
    {
        Vector3 fwd = forwardTarget - origin;
        if (fwd.sqrMagnitude < 1e-8f) fwd = Vector3.forward;
        fwd.Normalize();

        Vector3 across = sideA - sideB;
        if (across.sqrMagnitude < 1e-8f) across = Vector3.right;
        across.Normalize();

        Vector3 up = Vector3.Cross(fwd, across);
        if (up.sqrMagnitude < 1e-8f) up = Vector3.up;
        up.Normalize();

        return Quaternion.LookRotation(fwd, up);
    }

    private static void ConfigureNormalMapTextures()
    {
        string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { QuaterniusRoot });
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            if (string.IsNullOrEmpty(path)) continue;
            if (path.IndexOf("_Normal", StringComparison.OrdinalIgnoreCase) < 0) continue;

            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) continue;
            if (ti.textureType != TextureImporterType.NormalMap)
            {
                ti.textureType = TextureImporterType.NormalMap;
                ti.SaveAndReimport();
            }
        }
    }

    private static void ConfigureQuaterniusFbxImporters(out Avatar femaleAvatar, out Avatar maleAvatar)
    {
        string femaleBasePath = QuaterniusRoot + "/BaseCharacters/Superhero_Female_FullBody.fbx";
        string maleBasePath = QuaterniusRoot + "/BaseCharacters/Superhero_Male_FullBody.fbx";

        ConfigureBaseCharacterFbx(femaleBasePath);
        ConfigureBaseCharacterFbx(maleBasePath);

        femaleAvatar = LoadAvatarFromFbx(femaleBasePath);
        maleAvatar = LoadAvatarFromFbx(maleBasePath);

        // ตั้งค่าชุด Modular + Outfits + ทรงผม ให้คัดลอก Avatar จากตัวเปล่าหญิง/ชายโดยตรง
        string[] fbxGuids = AssetDatabase.FindAssets("t:Model", new[] { QuaterniusRoot });
        for (int i = 0; i < fbxGuids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(fbxGuids[i]);
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)) continue;
            if (string.Equals(path, femaleBasePath, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(path, maleBasePath, StringComparison.OrdinalIgnoreCase))
                continue;

            var mi = AssetImporter.GetAtPath(path) as ModelImporter;
            if (mi == null) continue;

            bool isWeapon = path.IndexOf("/Weapons/", StringComparison.OrdinalIgnoreCase) >= 0;
            if (isWeapon)
            {
                bool dirty = false;
                if (mi.animationType != ModelImporterAnimationType.None) { mi.animationType = ModelImporterAnimationType.None; dirty = true; }
                if (mi.importAnimation) { mi.importAnimation = false; dirty = true; }
                if (dirty) mi.SaveAndReimport();
                continue;
            }

            bool isMalePart = Path.GetFileName(path).StartsWith("Male_", StringComparison.OrdinalIgnoreCase)
                           || Path.GetFileName(path).IndexOf("Beard", StringComparison.OrdinalIgnoreCase) >= 0;
            Avatar targetAvatar = isMalePart ? (maleAvatar != null ? maleAvatar : femaleAvatar) : (femaleAvatar != null ? femaleAvatar : maleAvatar);

            bool changed = false;
            if (mi.animationType != ModelImporterAnimationType.Human) { mi.animationType = ModelImporterAnimationType.Human; changed = true; }
            if (mi.importAnimation) { mi.importAnimation = false; changed = true; }
            if (targetAvatar != null)
            {
                if (mi.avatarSetup != ModelImporterAvatarSetup.CopyFromOther) { mi.avatarSetup = ModelImporterAvatarSetup.CopyFromOther; changed = true; }
                if (mi.sourceAvatar != targetAvatar) { mi.sourceAvatar = targetAvatar; changed = true; }
            }
            if (changed) mi.SaveAndReimport();
        }
    }

    private static void ConfigureBaseCharacterFbx(string fbxPath)
    {
        var mi = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
        if (mi == null) return;
        bool changed = false;
        if (mi.animationType != ModelImporterAnimationType.Human) { mi.animationType = ModelImporterAnimationType.Human; changed = true; }
        if (mi.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel) { mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel; changed = true; }
        if (mi.importAnimation) { mi.importAnimation = false; changed = true; }
        if (changed) mi.SaveAndReimport();
    }

    private static Avatar LoadAvatarFromFbx(string fbxPath)
    {
        UnityEngine.Object[] objs = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
        for (int i = 0; i < objs.Length; i++)
        {
            if (objs[i] is Avatar av && av.isValid)
                return av;
        }
        return null;
    }

    private static void ConfigureDoubleLAnimationClips()
    {
        if (!AssetDatabase.IsValidFolder(DoubleLAnimDir)) return;

        var loopClips = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "OneHand_Up_Idle",
            "OneHand_Up_Walk_F_InPlace",
            "OneHand_Up_Walk_B_InPlace",
            "OneHand_Up_Walk_L_InPlace",
            "OneHand_Up_Walk_R_InPlace",
            "OneHand_Up_Run_F_InPlace",
            "OneHand_Up_Run_B_InPlace",
            "OneHand_Up_Run_L_InPlace",
            "OneHand_Up_Run_R_InPlace",
            "OneHand_Up_Sprint_InPlace",
            "OneHand_Up_Shield_Block_Idle"
        };

        string[] guids = AssetDatabase.FindAssets("t:AnimationClip", new[] { DoubleLAnimDir });
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip == null) continue;

            string clipName = Path.GetFileNameWithoutExtension(path);
            bool shouldLoop = loopClips.Contains(clipName);

            var so = new SerializedObject(clip);
            var settings = so.FindProperty("m_AnimationClipSettings");
            if (settings == null) continue;

            bool modified = false;
            modified |= SetBoolProp(settings, "m_LoopTime", shouldLoop);
            modified |= SetBoolProp(settings, "m_KeepOriginalOrientation", true);
            modified |= SetBoolProp(settings, "m_KeepOriginalPositionY", true);
            modified |= SetBoolProp(settings, "m_KeepOriginalPositionXZ", true);
            if (modified)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(clip);
            }
        }
    }

    private static bool SetBoolProp(SerializedProperty parent, string childName, bool value)
    {
        var p = parent.FindPropertyRelative(childName);
        if (p == null || p.boolValue == value) return false;
        p.boolValue = value;
        return true;
    }

    private struct BuiltMaterials
    {
        public Material femaleSkin;
        public Material femaleSkinDark;
        public Material maleSkin;
        public Material maleSkinDark;
        public Material eye;
        public Material[] eyeColors;
        public Material hair;
        public Material peasantNormal;
        public Material peasantRare;
        public Material rangerEpic;
        public Material rangerLegendary;
        public Material rangerMythic;
        public Material rangerMysticLight;
        public Material rangerMysticDark;
        public Material weaponMetal;
        public Material weaponProps;
        public Material weaponNormal;
        public Material weaponRare;
        public Material weaponEpic;
        public Material weaponLegendary;
        public Material weaponMythic;
        public Material weaponMysticLight;
        public Material weaponMysticDark;
        public Material capeLegendary;
        public Material capeMythic;
        public Material capeMysticLight;
        public Material capeMysticDark;
        public Material mysticEnergyLight;
        public Material mysticEnergyDark;
    }

    private static BuiltMaterials BuildOrUpdateUrpMaterials()
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var b = new BuiltMaterials();

        string baseTex = QuaterniusRoot + "/BaseCharacters/Textures/";
        string hairTex = QuaterniusRoot + "/Hairstyles/Textures/";
        string peasantTex = QuaterniusRoot + "/ModularOutfits/Textures/Peasant/";
        string rangerTex = QuaterniusRoot + "/ModularOutfits/Textures/Ranger/";
        string wepTex = QuaterniusRoot + "/Weapons/Textures/";

        b.femaleSkin = CreateOrUpdateMat(MaterialsDir + "/Mat_Q_FemaleSkin.mat", urpLit,
            baseTex + "T_Superhero_Female_Light_BaseColor.png", baseTex + "T_Superhero_Female_Normal.png",
            Color.white, Color.black, metallic: 0.0f, smoothness: 0.24f);

        b.femaleSkinDark = CreateOrUpdateMat(MaterialsDir + "/Mat_Q_FemaleSkin_Dark.mat", urpLit,
            baseTex + "T_Superhero_Female_Dark_BaseColor.png", baseTex + "T_Superhero_Female_Normal.png",
            Color.white, Color.black, metallic: 0.0f, smoothness: 0.24f);

        b.maleSkin = CreateOrUpdateMat(MaterialsDir + "/Mat_Q_MaleSkin.mat", urpLit,
            baseTex + "T_Superhero_Male_Ligh.png", baseTex + "T_Superhero_Male_Normal.png",
            Color.white, Color.black, metallic: 0.0f, smoothness: 0.24f);

        b.maleSkinDark = CreateOrUpdateMat(MaterialsDir + "/Mat_Q_MaleSkin_Dark.mat", urpLit,
            baseTex + "T_Superhero_Male_Dark.png", baseTex + "T_Superhero_Male_Normal.png",
            Color.white, Color.black, metallic: 0.0f, smoothness: 0.24f);

        b.eye = CreateOrUpdateMat(MaterialsDir + "/Mat_Q_Eye.mat", urpLit,
            baseTex + "T_Eye_Brown.png", baseTex + "T_Eye_Normal.png",
            Color.white, Color.black, metallic: 0.05f, smoothness: 0.80f);

        // อบ Texture + Material ดวงตา 7 สี (รักษาตาขาวบริสุทธิ์ + รูม่านตาดำคม เปลี่ยนสีเฉพาะม่านตาจริง!)
        b.eyeColors = new Material[CharacterAppearanceConfig.EyeColorSwatches.Length];
        for (int ei = 0; ei < b.eyeColors.Length; ei++)
        {
            string texDest = $"{MaterialsDir}/T_Eye_Color_{ei}.png";
            string builtTex = BuildIrisRecoloredEyeTexture(baseTex + "T_Eye_Brown.png", texDest, CharacterAppearanceConfig.EyeColorSwatches[ei], keepOriginal: ei == 0);
            b.eyeColors[ei] = CreateOrUpdateMat($"{MaterialsDir}/Mat_Q_Eye_{ei}.mat", urpLit,
                builtTex, baseTex + "T_Eye_Normal.png",
                Color.white, Color.black, metallic: 0.05f, smoothness: 0.82f);
        }

        b.hair = CreateOrUpdateMat(MaterialsDir + "/Mat_Q_Hair.mat", urpLit,
            hairTex + "T_Hair_1_BaseColor.png", hairTex + "T_Hair_1_Normal.png",
            new Color(0.68f, 0.24f, 0.18f, 1f), Color.black, metallic: 0.05f, smoothness: 0.30f);

        // สร้าง Texture พื้นสีเทาเงินสว่าง (เก็บลายตะเข็บ/เกราะ/เข็มขัดเดิม 100%) เพื่อย้อมสีชุด Rare/Epic/Legendary/Mythic/Mystic ให้สดชัดไม่จมดำ!
        string peasantBright = BuildBrightenedTintableAlbedo(peasantTex + "T_Peasant_BaseColor.png", MaterialsDir + "/T_Peasant_BrightBase.png", lift: 0.42f, desat: 0.78f);
        string rangerBright = BuildBrightenedTintableAlbedo(rangerTex + "T_Ranger_BaseColor.png", MaterialsDir + "/T_Ranger_BrightBase.png", lift: 0.46f, desat: 0.85f);

        b.peasantNormal = CreateOrUpdateMat(MaterialsDir + "/Mat_Q_Peasant_Normal.mat", urpLit,
            peasantTex + "T_Peasant_BaseColor.png", peasantTex + "T_Peasant_Normal.png",
            Color.white, Color.black, metallic: 0.05f, smoothness: 0.24f);

        b.peasantRare = CreateOrUpdateMat(MaterialsDir + "/Mat_Q_Peasant_Rare.mat", urpLit,
            peasantBright, peasantTex + "T_Peasant_Normal.png",
            new Color(0.42f, 0.72f, 1.00f, 1f), new Color(0.06f, 0.20f, 0.45f, 1f) * 0.20f, metallic: 0.28f, smoothness: 0.46f);

        b.rangerEpic = CreateOrUpdateMat(MaterialsDir + "/Mat_Q_Ranger_Epic.mat", urpLit,
            rangerBright, rangerTex + "T_Ranger_Normal.png",
            new Color(0.72f, 0.44f, 1.00f, 1f), new Color(0.32f, 0.10f, 0.62f, 1f) * 0.30f, metallic: 0.36f, smoothness: 0.52f);

        b.rangerLegendary = CreateOrUpdateMat(MaterialsDir + "/Mat_Q_Ranger_Legendary.mat", urpLit,
            rangerBright, rangerTex + "T_Ranger_Normal.png",
            new Color(1.00f, 0.84f, 0.36f, 1f), new Color(0.76f, 0.50f, 0.06f, 1f) * 0.32f, metallic: 0.55f, smoothness: 0.62f);

        b.rangerMythic = CreateOrUpdateMat(MaterialsDir + "/Mat_Q_Ranger_Mythic.mat", urpLit,
            rangerBright, rangerTex + "T_Ranger_Normal.png",
            new Color(0.95f, 0.22f, 0.26f, 1f), new Color(0.85f, 0.10f, 0.16f, 1f) * 0.42f, metallic: 0.58f, smoothness: 0.66f);

        b.rangerMysticLight = CreateOrUpdateMat(MaterialsDir + "/Mat_Q_Ranger_MysticLight.mat", urpLit,
            rangerBright, rangerTex + "T_Ranger_Normal.png",
            new Color(1.00f, 0.92f, 0.76f, 1f), ItemData.MysticLightOrange * 0.42f, metallic: 0.62f, smoothness: 0.72f);

        b.rangerMysticDark = CreateOrUpdateMat(MaterialsDir + "/Mat_Q_Ranger_MysticDark.mat", urpLit,
            rangerBright, rangerTex + "T_Ranger_Normal.png",
            new Color(0.08f, 0.06f, 0.13f, 1f), new Color(0.32f, 0.08f, 0.78f, 1f) * 0.36f, metallic: 0.68f, smoothness: 0.72f);

        // Material ผ้าคลุม 3D (Double-Sided) + พลังงานวงแหวน/ปีก Mystic
        string clothNorm = wepTex + "T_Trim_Cloth_Normal.png";
        b.capeLegendary = CreateOrUpdateMat(MaterialsDir + "/Mat_Q_Cape_Legendary.mat", urpLit,
            null, clothNorm, new Color(0.76f, 0.14f, 0.14f, 1f), new Color(0.45f, 0.26f, 0.04f, 1f) * 0.25f, metallic: 0.18f, smoothness: 0.35f, bumpScale: 0.4f, doubleSided: true);
        b.capeMythic = CreateOrUpdateMat(MaterialsDir + "/Mat_Q_Cape_Mythic.mat", urpLit,
            null, clothNorm, new Color(0.32f, 0.05f, 0.07f, 1f), new Color(0.85f, 0.16f, 0.06f, 1f) * 0.45f, metallic: 0.22f, smoothness: 0.40f, bumpScale: 0.4f, doubleSided: true);
        b.capeMysticLight = CreateOrUpdateMat(MaterialsDir + "/Mat_Q_Cape_MysticLight.mat", urpLit,
            null, clothNorm, new Color(1.00f, 0.94f, 0.82f, 1f), ItemData.MysticLightOrange * 0.50f, metallic: 0.25f, smoothness: 0.48f, bumpScale: 0.35f, doubleSided: true);
        b.capeMysticDark = CreateOrUpdateMat(MaterialsDir + "/Mat_Q_Cape_MysticDark.mat", urpLit,
            null, clothNorm, new Color(0.08f, 0.06f, 0.14f, 1f), new Color(0.42f, 0.12f, 0.92f, 1f) * 0.55f, metallic: 0.30f, smoothness: 0.50f, bumpScale: 0.35f, doubleSided: true);

        b.mysticEnergyLight = CreateOrUpdateMat(MaterialsDir + "/Mat_Q_MysticEnergy_Light.mat", urpLit,
            null, null, new Color(1.00f, 0.84f, 0.42f, 1f), ItemData.MysticLightOrange * 2.25f, metallic: 0.65f, smoothness: 0.94f, bumpScale: 1f, doubleSided: true);
        b.mysticEnergyDark = CreateOrUpdateMat(MaterialsDir + "/Mat_Q_MysticEnergy_Dark.mat", urpLit,
            null, null, new Color(0.24f, 0.08f, 0.46f, 1f), new Color(0.62f, 0.16f, 1.00f, 1f) * 2.35f, metallic: 0.65f, smoothness: 0.94f, bumpScale: 1f, doubleSided: true);

        b.weaponMetal = CreateOrUpdateMat(MaterialsDir + "/Mat_Q_WeaponMetal.mat", urpLit,
            wepTex + "T_Trim_Metal_BaseColor.png", wepTex + "T_Trim_Metal_Normal.png",
            Color.white, Color.black, metallic: 0.68f, smoothness: 0.60f);

        b.weaponProps = CreateOrUpdateMat(MaterialsDir + "/Mat_Q_WeaponProps.mat", urpLit,
            wepTex + "T_Trim_Props_BaseColor.png", wepTex + "T_Trim_Props_Normal.png",
            Color.white, Color.black, metallic: 0.15f, smoothness: 0.35f);

        // Material อาวุธและโล่ URP Lit แบบ Asset จริงครบ 7 เทียร์ (โลหะขัดเงาคอนทราสต์คมชัด พร้อมรับออร่าพลังงานเฉพาะระดับ!)
        string metalNorm = wepTex + "T_Trim_Metal_Normal.png";
        b.weaponNormal = CreateOrUpdateMat(MaterialsDir + "/Mat_Q_Weapon_Normal.mat", urpLit,
            null, metalNorm, new Color(0.76f, 0.80f, 0.86f, 1f), Color.black, metallic: 0.82f, smoothness: 0.70f, bumpScale: 0.35f);
        b.weaponRare = CreateOrUpdateMat(MaterialsDir + "/Mat_Q_Weapon_Rare.mat", urpLit,
            null, metalNorm, new Color(0.46f, 0.76f, 1.00f, 1f), new Color(0.14f, 0.45f, 0.90f, 1f) * 0.35f, metallic: 0.86f, smoothness: 0.78f, bumpScale: 0.35f);
        b.weaponEpic = CreateOrUpdateMat(MaterialsDir + "/Mat_Q_Weapon_Epic.mat", urpLit,
            null, metalNorm, new Color(0.62f, 0.36f, 0.96f, 1f), new Color(0.48f, 0.14f, 0.95f, 1f) * 0.46f, metallic: 0.88f, smoothness: 0.80f, bumpScale: 0.35f);
        b.weaponLegendary = CreateOrUpdateMat(MaterialsDir + "/Mat_Q_Weapon_Legendary.mat", urpLit,
            null, metalNorm, new Color(0.95f, 0.76f, 0.28f, 1f), new Color(0.85f, 0.56f, 0.08f, 1f) * 0.48f, metallic: 0.92f, smoothness: 0.84f, bumpScale: 0.35f);
        b.weaponMythic = CreateOrUpdateMat(MaterialsDir + "/Mat_Q_Weapon_Mythic.mat", urpLit,
            null, metalNorm, new Color(0.92f, 0.20f, 0.24f, 1f), new Color(0.98f, 0.20f, 0.14f, 1f) * 0.65f, metallic: 0.90f, smoothness: 0.84f, bumpScale: 0.35f);
        b.weaponMysticLight = CreateOrUpdateMat(MaterialsDir + "/Mat_Q_Weapon_MysticLight.mat", urpLit,
            null, metalNorm, new Color(1.00f, 0.86f, 0.54f, 1f), ItemData.MysticLightOrange * 0.90f, metallic: 0.92f, smoothness: 0.88f, bumpScale: 0.35f);
        b.weaponMysticDark = CreateOrUpdateMat(MaterialsDir + "/Mat_Q_Weapon_MysticDark.mat", urpLit,
            null, metalNorm, new Color(0.10f, 0.07f, 0.18f, 1f), new Color(0.54f, 0.12f, 1.00f, 1f) * 0.88f, metallic: 0.92f, smoothness: 0.86f, bumpScale: 0.35f);

        return b;
    }

    private static string BuildIrisRecoloredEyeTexture(string sourceAssetPath, string destAssetPath, Color irisColor, bool keepOriginal)
    {
        if (keepOriginal) return sourceAssetPath;
        Texture2D src = AssetDatabase.LoadAssetAtPath<Texture2D>(sourceAssetPath);
        if (src == null) return sourceAssetPath;

        int w = Mathf.Min(512, src.width);
        int h = Mathf.Min(512, src.height);
        var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var prev = RenderTexture.active;
        try
        {
            Graphics.Blit(src, rt);
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            Color32[] px = tex.GetPixels32();
            for (int i = 0; i < px.Length; i++)
            {
                Color c = px[i];
                Color.RGBToHSV(c, out _, out float s, out float v);
                // คงตาขาว (Sclera: สว่างและอิ่มสีต่ำ) และรูม่านตา (Pupil: มืดสนิท) ไว้ 100% — เปลี่ยนสีเฉพาะวงม่านตา (Iris)!
                if ((s < 0.14f && v > 0.60f) || v < 0.14f)
                    continue;

                float irisWeight = Mathf.SmoothStep(0.10f, 0.28f, s) * Mathf.SmoothStep(0.12f, 0.26f, v);
                float detailShade = Mathf.Clamp(0.45f + v * 1.15f, 0.35f, 1.35f);
                Color recolored = new Color(
                    Mathf.Clamp01(irisColor.r * detailShade),
                    Mathf.Clamp01(irisColor.g * detailShade),
                    Mathf.Clamp01(irisColor.b * detailShade),
                    c.a);
                px[i] = Color.Lerp(c, recolored, Mathf.Clamp01(irisWeight));
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);

            byte[] png = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);
            File.WriteAllBytes(destAssetPath, png);
            AssetDatabase.ImportAsset(destAssetPath, ImportAssetOptions.ForceUpdate);
            return destAssetPath;
        }
        finally
        {
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
        }
    }

    private static string BuildBrightenedTintableAlbedo(string sourceAssetPath, string destAssetPath, float lift, float desat)
    {
        Texture2D src = AssetDatabase.LoadAssetAtPath<Texture2D>(sourceAssetPath);
        if (src == null) return sourceAssetPath;

        int w = Mathf.Min(1024, src.width);
        int h = Mathf.Min(1024, src.height);
        var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var prev = RenderTexture.active;
        try
        {
            Graphics.Blit(src, rt);
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            Color32[] px = tex.GetPixels32();
            for (int i = 0; i < px.Length; i++)
            {
                Color c = px[i];
                float lum = c.r * 0.299f + c.g * 0.587f + c.b * 0.114f;
                // รักษาคอนทราสต์ลายตะเข็บ/รอยเย็บ/เกราะ แต่ยกระดับความสว่างขึ้นเป็นฐานสีเงินอ่อนเพื่อให้ย้อมสีเทียร์ได้สดชัด!
                float r = Mathf.Lerp(c.r, lum, desat);
                float g = Mathf.Lerp(c.g, lum, desat);
                float b = Mathf.Lerp(c.b, lum, desat);
                r = Mathf.Clamp01(Mathf.Pow(r, 0.65f) * (1f - lift) + lift);
                g = Mathf.Clamp01(Mathf.Pow(g, 0.65f) * (1f - lift) + lift);
                b = Mathf.Clamp01(Mathf.Pow(b, 0.65f) * (1f - lift) + lift);
                px[i] = new Color(r, g, b, c.a);
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);

            byte[] png = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);
            File.WriteAllBytes(destAssetPath, png);
            AssetDatabase.ImportAsset(destAssetPath, ImportAssetOptions.ForceUpdate);
            return destAssetPath;
        }
        finally
        {
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
        }
    }

    private static Material CreateOrUpdateMat(string matPath, Shader shader, string albedoPath, string normalPath, Color baseColor, Color emission, float metallic, float smoothness, float bumpScale = 1.0f, bool doubleSided = false)
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else if (mat.shader != shader)
        {
            mat.shader = shader;
        }

        Texture2D albedo = !string.IsNullOrEmpty(albedoPath) ? AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath) : null;
        Texture2D normal = !string.IsNullOrEmpty(normalPath) ? AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath) : null;

        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", albedo);
        if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", albedo);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);
        if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", doubleSided ? 0f : 2f);
        if (normal != null && mat.HasProperty("_BumpMap"))
        {
            mat.EnableKeyword("_NORMALMAP");
            mat.SetTexture("_BumpMap", normal);
            if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", bumpScale);
        }
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);

        if (emission.maxColorComponent > 0.01f && mat.HasProperty("_EmissionColor"))
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission);
        }
        else if (mat.HasProperty("_EmissionColor"))
        {
            mat.DisableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", Color.black);
        }

        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static AnimatorOverrideController BuildOrUpdateDoubleLOverrideController()
    {
        var baseCtrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(BaseAnimatorControllerPath);
        if (baseCtrl == null)
        {
            Debug.LogWarning($"[QuaterniusModularHeroBuilder] Missing base controller at {BaseAnimatorControllerPath}");
            return null;
        }

        var aoc = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(OverrideControllerPath);
        if (aoc == null)
        {
            aoc = new AnimatorOverrideController(baseCtrl);
            AssetDatabase.CreateAsset(aoc, OverrideControllerPath);
        }
        else
        {
            aoc.runtimeAnimatorController = baseCtrl;
        }

        // โหลดคลิป DoubleL InPlace ทั้งหมด
        AnimationClip dlIdle = LoadClip("OneHand_Up_Idle.anim");
        AnimationClip dlWalkF = LoadClip("OneHand_Up_Walk_F_InPlace.anim");
        AnimationClip dlWalkB = LoadClip("OneHand_Up_Walk_B_InPlace.anim");
        AnimationClip dlWalkL = LoadClip("OneHand_Up_Walk_L_InPlace.anim");
        AnimationClip dlWalkR = LoadClip("OneHand_Up_Walk_R_InPlace.anim");
        AnimationClip dlRunF = LoadClip("OneHand_Up_Run_F_InPlace.anim");
        AnimationClip dlRunB = LoadClip("OneHand_Up_Run_B_InPlace.anim");
        AnimationClip dlRunL = LoadClip("OneHand_Up_Run_L_InPlace.anim");
        AnimationClip dlRunR = LoadClip("OneHand_Up_Run_R_InPlace.anim");
        AnimationClip dlSprint = LoadClip("OneHand_Up_Sprint_InPlace.anim");
        AnimationClip dlJumpB = LoadClip("OneHand_Up_Jump_B_InPlace.anim");
        AnimationClip dlAtk1 = LoadClip("OneHand_Up_Attack_1_InPlace.anim");
        AnimationClip dlAtk2 = LoadClip("OneHand_Up_Attack_2_InPlace.anim");
        AnimationClip dlAtk3 = LoadClip("OneHand_Up_Attack_3_InPlace.anim");
        AnimationClip dlHeavy1 = LoadClip("OneHand_Up_Attack_B_1_InPlace.anim");
        AnimationClip dlHeavy2 = LoadClip("OneHand_Up_Attack_B_2_InPlace.anim");
        AnimationClip dlHeavy3 = LoadClip("OneHand_Up_Attack_B_3_InPlace.anim");
        AnimationClip dlBlock = LoadClip("OneHand_Up_Shield_Block_Idle.anim");
        AnimationClip dlBlockHit = LoadClip("OneHand_Up_Shield_Block_Hit_1_InPlace.anim");
        AnimationClip dlHit = LoadClip("Hit_F_1_InPlace.anim");

        var overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>();
        aoc.GetOverrides(overrides);

        for (int i = 0; i < overrides.Count; i++)
        {
            AnimationClip orig = overrides[i].Key;
            if (orig == null) continue;

            string origPath = AssetDatabase.GetAssetPath(orig) ?? string.Empty;
            string origFile = Path.GetFileNameWithoutExtension(origPath);
            AnimationClip replacement = null;

            if (origFile.Equals("HumanF@CombatIdle2H01", StringComparison.OrdinalIgnoreCase) ||
                origPath.IndexOf("Idle Armed", StringComparison.OrdinalIgnoreCase) >= 0 ||
                origFile.Equals("Idle Look", StringComparison.OrdinalIgnoreCase) ||
                origFile.Equals("Draw Sword", StringComparison.OrdinalIgnoreCase) ||
                origFile.Equals("Sheath A Great Sword", StringComparison.OrdinalIgnoreCase))
                replacement = dlIdle;
            else if (origFile.Equals("Walk Forward", StringComparison.OrdinalIgnoreCase))
                replacement = dlWalkF;
            else if (origFile.Equals("Wallk Backward", StringComparison.OrdinalIgnoreCase) || origFile.Equals("Walk Backward", StringComparison.OrdinalIgnoreCase))
                replacement = dlWalkB;
            else if (origFile.Equals("Strafe Left", StringComparison.OrdinalIgnoreCase))
                replacement = dlWalkL;
            else if (origFile.Equals("Strafe Right", StringComparison.OrdinalIgnoreCase))
                replacement = dlWalkR;
            else if (origFile.Equals("Run Forward", StringComparison.OrdinalIgnoreCase))
                replacement = dlRunF;
            else if (origFile.Equals("Run Backward", StringComparison.OrdinalIgnoreCase))
                replacement = dlRunB;
            else if (origFile.Equals("Strafe Run Left", StringComparison.OrdinalIgnoreCase))
                replacement = dlRunL;
            else if (origFile.Equals("Strafe Run Right", StringComparison.OrdinalIgnoreCase))
                replacement = dlRunR;
            else if (origFile.IndexOf("Sprint", StringComparison.OrdinalIgnoreCase) >= 0)
                replacement = dlSprint != null ? dlSprint : dlRunF;
            else if (origFile.Equals("Slash1", StringComparison.OrdinalIgnoreCase) || origFile.Equals("Run Attack", StringComparison.OrdinalIgnoreCase))
                replacement = dlAtk1;
            else if (origFile.Equals("Slash2", StringComparison.OrdinalIgnoreCase))
                replacement = dlAtk2;
            else if (origFile.Equals("Slash3", StringComparison.OrdinalIgnoreCase) || origFile.Equals("1Hand_Up_Attack_A_3", StringComparison.OrdinalIgnoreCase))
                replacement = dlAtk3;
            else if (origFile.Equals("MeleeAttack_TwoHanded", StringComparison.OrdinalIgnoreCase) || origFile.Equals("1Hand_Up_Attack_B_1", StringComparison.OrdinalIgnoreCase))
                replacement = dlHeavy1;
            else if (origFile.Equals("1Hand_Up_Attack_B_2", StringComparison.OrdinalIgnoreCase))
                replacement = dlHeavy2;
            else if (origFile.Equals("1Hand_Up_Attack_B_3", StringComparison.OrdinalIgnoreCase))
                replacement = dlHeavy3;
            else if (origFile.Equals("BlockingLoop", StringComparison.OrdinalIgnoreCase))
                replacement = dlBlock;
            else if (origFile.Equals("1Hand_Up_Shield_Block_Hit_1", StringComparison.OrdinalIgnoreCase))
                replacement = dlBlockHit;
            else if (origFile.Equals("GetHit", StringComparison.OrdinalIgnoreCase))
                replacement = dlHit;

            // เคลียร์ Override เก่าออก (เช่น Roll*) เพื่อให้ท่ากลิ้งหลบของจริงกลับมาทำงานครบทั้ง 4 ทิศ!
            overrides[i] = new KeyValuePair<AnimationClip, AnimationClip>(orig, replacement);
        }

        aoc.ApplyOverrides(overrides);
        EditorUtility.SetDirty(aoc);
        return aoc;
    }

    private static AnimationClip LoadClip(string fileName)
    {
        return AssetDatabase.LoadAssetAtPath<AnimationClip>(DoubleLAnimDir + "/" + fileName);
    }

    private static EquipmentVisualCatalog BuildOrUpdateCatalog(BuiltMaterials mats, AnimatorOverrideController aoc, Avatar femaleAvatar, Avatar maleAvatar, BuiltBodyMeshes femaleMeshes, BuiltBodyMeshes maleMeshes, BuiltFashionMeshes fashionMeshes, CalibratedSockets femaleSockets, CalibratedSockets maleSockets)
    {
        var cat = AssetDatabase.LoadAssetAtPath<EquipmentVisualCatalog>(CatalogAssetPath);
        if (cat == null)
        {
            cat = ScriptableObject.CreateInstance<EquipmentVisualCatalog>();
            AssetDatabase.CreateAsset(cat, CatalogAssetPath);
        }

        cat.catalogVersion = EquipmentVisualCatalog.CurrentCatalogVersion;
        cat.doubleLAnimatorOverride = aoc;

        // Base & Hair (ครบทั้งหญิงและชาย + เมชไร้ผ้าทะลุทั้งสองเพศ!)
        cat.femaleBasePrefab = LoadGo(QuaterniusRoot + "/BaseCharacters/Superhero_Female_FullBody.fbx");
        cat.femaleAvatar = femaleAvatar;
        cat.femaleFullBodyMesh = femaleMeshes.fullBody;
        cat.femaleHeadOnlyMesh = femaleMeshes.headOnly;
        cat.femaleHeadAndLegsMesh = femaleMeshes.headAndLegs;
        cat.femaleHeadAndTorsoMesh = femaleMeshes.headAndTorso;
        cat.femaleBodyBoneNames = femaleMeshes.boneNames;
        cat.maleBasePrefab = LoadGo(QuaterniusRoot + "/BaseCharacters/Superhero_Male_FullBody.fbx");
        cat.maleAvatar = maleAvatar;
        cat.maleFullBodyMesh = maleMeshes.fullBody;
        cat.maleHeadOnlyMesh = maleMeshes.headOnly;
        cat.maleHeadAndLegsMesh = maleMeshes.headAndLegs;
        cat.maleHeadAndTorsoMesh = maleMeshes.headAndTorso;
        cat.maleBodyBoneNames = maleMeshes.boneNames;

        // Auto-Calibrated DoubleL -> Female & Male Quaternius Sockets
        cat.hasCalibratedSockets = femaleSockets.valid;
        if (femaleSockets.valid)
        {
            cat.swordHandLocalPos = femaleSockets.swordLocalPos;
            cat.swordHandLocalEuler = femaleSockets.swordLocalEuler;
            cat.shieldHandLocalPos = femaleSockets.shieldLocalPos;
            cat.shieldHandLocalEuler = femaleSockets.shieldLocalEuler;
            cat.shieldAttachToLeftHand = femaleSockets.shieldAttachToLeftHand;
        }
        cat.hasCalibratedBackSockets = femaleSockets.backValid;
        if (femaleSockets.backValid)
        {
            cat.swordBackLocalPos = femaleSockets.swordBackLocalPos;
            cat.swordBackLocalEuler = femaleSockets.swordBackLocalEuler;
            cat.backFashionLocalPos = femaleSockets.backFashionLocalPos;
            cat.backFashionLocalEuler = femaleSockets.backFashionLocalEuler;
        }

        cat.maleHasCalibratedSockets = maleSockets.valid;
        if (maleSockets.valid)
        {
            cat.maleSwordHandLocalPos = maleSockets.swordLocalPos;
            cat.maleSwordHandLocalEuler = maleSockets.swordLocalEuler;
            cat.maleShieldHandLocalPos = maleSockets.shieldLocalPos;
            cat.maleShieldHandLocalEuler = maleSockets.shieldLocalEuler;
            cat.maleShieldAttachToLeftHand = maleSockets.shieldAttachToLeftHand;
        }
        cat.maleHasCalibratedBackSockets = maleSockets.backValid;
        if (maleSockets.backValid)
        {
            cat.maleSwordBackLocalPos = maleSockets.swordBackLocalPos;
            cat.maleSwordBackLocalEuler = maleSockets.swordBackLocalEuler;
            cat.maleBackFashionLocalPos = maleSockets.backFashionLocalPos;
            cat.maleBackFashionLocalEuler = maleSockets.backFashionLocalEuler;
        }

        cat.bronzeSwordOffsetPos = femaleSockets.bronzeSwordOffsetPos;
        cat.bronzeSwordOffsetEuler = femaleSockets.bronzeSwordOffsetEuler;
        cat.bronzeSwordNormScale = femaleSockets.bronzeSwordNormScale > 0.001f ? femaleSockets.bronzeSwordNormScale : 1f;
        cat.greatSwordOffsetPos = femaleSockets.greatSwordOffsetPos;
        cat.greatSwordOffsetEuler = femaleSockets.greatSwordOffsetEuler;
        cat.greatSwordNormScale = femaleSockets.greatSwordNormScale > 0.001f ? femaleSockets.greatSwordNormScale : 1f;
        cat.woodenShieldOffsetPos = femaleSockets.woodenShieldOffsetPos;
        cat.woodenShieldOffsetEuler = femaleSockets.woodenShieldOffsetEuler;
        cat.woodenShieldNormScale = femaleSockets.woodenShieldNormScale > 0.001f ? femaleSockets.woodenShieldNormScale : 1f;
        cat.femaleDefaultHairPrefab = LoadGo(QuaterniusRoot + "/Hairstyles/Hair_Long.fbx");
        cat.femaleEyebrowsPrefab = LoadGo(QuaterniusRoot + "/Hairstyles/Eyebrows_Female.fbx");
        cat.femaleBunsHairPrefab = LoadGo(QuaterniusRoot + "/Hairstyles/Hair_Buns.fbx");
        cat.maleDefaultHairPrefab = LoadGo(QuaterniusRoot + "/Hairstyles/Hair_SimpleParted.fbx");
        cat.maleEyebrowsPrefab = LoadGo(QuaterniusRoot + "/Hairstyles/Eyebrows_Regular.fbx");
        cat.hairStylePrefabs = new GameObject[]
        {
            LoadGo(QuaterniusRoot + "/Hairstyles/Hair_Long.fbx"),
            LoadGo(QuaterniusRoot + "/Hairstyles/Hair_Buns.fbx"),
            LoadGo(QuaterniusRoot + "/Hairstyles/Hair_SimpleParted.fbx"),
            LoadGo(QuaterniusRoot + "/Hairstyles/Hair_Buzzed.fbx"),
            LoadGo(QuaterniusRoot + "/Hairstyles/Hair_BuzzedFemale.fbx"),
            null // 5 = Bald
        };
        cat.hairBeardPrefab = LoadGo(QuaterniusRoot + "/Hairstyles/Hair_Beard.fbx");

        // Modular Outfits - Female
        string parts = QuaterniusRoot + "/ModularOutfits/ModularParts/";
        cat.femalePeasantBody = LoadGo(parts + "Female_Peasant_Body.fbx");
        cat.femalePeasantArms = LoadGo(parts + "Female_Peasant_Arms.fbx");
        cat.femalePeasantLegs = LoadGo(parts + "Female_Peasant_Legs.fbx");
        cat.femalePeasantFeet = LoadGo(parts + "Female_Peasant_Feet.fbx");

        cat.femaleRangerBody = LoadGo(parts + "Female_Ranger_Body.fbx");
        cat.femaleRangerArms = LoadGo(parts + "Female_Ranger_Arms.fbx");
        cat.femaleRangerLegs = LoadGo(parts + "Female_Ranger_Legs.fbx");
        cat.femaleRangerFeet = LoadGo(parts + "Female_Ranger_Feet.fbx");
        cat.femaleRangerPauldrons = LoadGo(parts + "Female_Ranger_Acc_Pauldrons.fbx");
        cat.femaleRangerHood = LoadGo(parts + "Female_Ranger_Head_Hood.fbx");

        // Modular Outfits - Male
        cat.malePeasantBody = LoadGo(parts + "Male_Peasant_Body.fbx");
        cat.malePeasantArms = LoadGo(parts + "Male_Peasant_Arms.fbx");
        cat.malePeasantLegs = LoadGo(parts + "Male_Peasant_Legs.fbx");
        cat.malePeasantFeet = LoadGo(parts + "Male_Peasant_Feet.fbx");

        cat.maleRangerBody = LoadGo(parts + "Male_Ranger_Body.fbx");
        cat.maleRangerArms = LoadGo(parts + "Male_Ranger_Arms.fbx");
        cat.maleRangerLegs = LoadGo(parts + "Male_Ranger_Legs.fbx");
        cat.maleRangerFeet = LoadGo(parts + "Male_Ranger_Feet_Boots.fbx");
        cat.maleRangerPauldrons = LoadGo(parts + "Male_Ranger_Acc_Pauldron.fbx");
        cat.maleRangerHood = LoadGo(parts + "Male_Ranger_Head_Hood.fbx");

        // Weapons & Shields (ครบทั้ง 3 ทรง: Normal Bronze -> Knight -> Mythic/Mystic GreatSword)
        cat.swordBronzePrefab = LoadGo(QuaterniusRoot + "/Weapons/Sword_Bronze.fbx");
        cat.axeBronzePrefab = LoadGo(QuaterniusRoot + "/Weapons/Axe_Bronze.fbx");
        cat.swordKnightPrefab = LoadGo(DoubleLModelDir + "/SM_Wep_Sword_03.fbx");
        cat.greatSwordTitanPrefab = LoadGo(GreatSwordTitanPath);
        cat.shieldWoodenPrefab = LoadGo(QuaterniusRoot + "/Weapons/Shield_Wooden.fbx");
        cat.shieldKnightPrefab = LoadGo(DoubleLModelDir + "/SM_Wep_Shield_01.fbx");

        // 3D Fashion Accessories (ผ้าคลุม / วงแหวน / ปีก Mystic)
        cat.royalCapeMesh = fashionMeshes.royalCape;
        cat.mysticHaloMesh = fashionMeshes.mysticHalo;
        cat.mysticWingsMesh = fashionMeshes.mysticWings;
        cat.capeMatLegendary = mats.capeLegendary;
        cat.capeMatMythic = mats.capeMythic;
        cat.capeMatMysticLight = mats.capeMysticLight;
        cat.capeMatMysticDark = mats.capeMysticDark;
        cat.mysticEnergyLightMat = mats.mysticEnergyLight;
        cat.mysticEnergyDarkMat = mats.mysticEnergyDark;

        // AAA Weapon & Armor Aura VFX (yeen VFX Textures + Custom URP Blade Energy Shell Shader)
        const string yeenTex = "Assets/yeen VFX/03_VFX_Prefabs_And_Assets/Textures/";
        cat.weaponBladeAuraShader = AssetDatabase.LoadAssetAtPath<Shader>(QuaterniusRoot + "/Shaders/SHADER_WeaponBladeAura.shader")
                                 ?? Shader.Find("KingdomOfTheTitans/URP/WeaponBladeAura");
        cat.vfxMistTex = AssetDatabase.LoadAssetAtPath<Texture2D>(yeenTex + "TEX_SwordSlash_WindMist.png");
        cat.vfxSparkTex = AssetDatabase.LoadAssetAtPath<Texture2D>(yeenTex + "TEX_SwordSlash_WindSpark.png");
        cat.vfxFlareTex = AssetDatabase.LoadAssetAtPath<Texture2D>(yeenTex + "TEX_SwordSlash_AirFlare.png");
        cat.vfxStreakTex = AssetDatabase.LoadAssetAtPath<Texture2D>(yeenTex + "TEX_SwordSlash_WhiteWindStreaks.png");
        cat.vfxTrailTex = AssetDatabase.LoadAssetAtPath<Texture2D>(yeenTex + "TEX_SwordSlash_WindTrail.png");
        cat.vfxSlipstreamTex = AssetDatabase.LoadAssetAtPath<Texture2D>(yeenTex + "TEX_Sprint_BodyWindSlipstream.png");

        // Magic Effects FREE (Hovl Studio URP-Upgraded Prefabs)
        const string hovlPrefabs = "Assets/Hovl Studio/Magic effects pack/Prefabs/";
        cat.hovlStarAuraPrefab = LoadGo(hovlPrefabs + "Character auras/Star aura.prefab");
        cat.hovlLightningAuraPrefab = LoadGo(hovlPrefabs + "Character auras/Lightning aura.prefab");
        cat.hovlBuffAuraPrefab = LoadGo(hovlPrefabs + "Character auras/Buff.prefab");
        cat.hovlPlexusAuraPrefab = LoadGo(hovlPrefabs + "Character auras/Plexus.prefab");
        cat.hovlSmokeVortexPrefab = LoadGo(hovlPrefabs + "Smoke effects/Smoke vortex.prefab");
        cat.hovlMagicCircleLightPrefab = LoadGo(hovlPrefabs + "Magic circles/Magic circle.prefab");
        cat.hovlMagicCircleDarkPrefab = LoadGo(hovlPrefabs + "Magic circles/Magic circle 2.prefab");
        cat.hovlAoeSlashOrangePrefab = LoadGo(hovlPrefabs + "AoE effects/AoE slash orange.prefab");
        cat.hovlChargeSlashPurplePrefab = LoadGo(hovlPrefabs + "Slash effects/Charge slash purple.prefab");
        cat.hovlChargeSlashRedPrefab = LoadGo(hovlPrefabs + "Slash effects/Charge slash red.prefab");
        cat.hovlMagicShieldYellowPrefab = LoadGo(hovlPrefabs + "Magic shields/Magic shield yellow.prefab");
        cat.hovlMagicShieldPinkPrefab = LoadGo(hovlPrefabs + "Magic shields/Magic shield pink.prefab");
        cat.hovlGroundAoeExplosionPrefab = LoadGo(hovlPrefabs + "AoE effects/Ground AOE explosion.prefab");
        cat.hovlRedEnergyExplosionPrefab = LoadGo(hovlPrefabs + "AoE effects/Red energy explosion.prefab");
        cat.hovlSmokeAoeExplosionPrefab = LoadGo(hovlPrefabs + "AoE effects/Smoke AOE explosion.prefab");
        cat.hovlHolyHitPrefab = LoadGo(hovlPrefabs + "Hits and explosions/Holy hit.prefab");
        cat.hovlElectroHitPrefab = LoadGo(hovlPrefabs + "Hits and explosions/Electro hit.prefab");

        // Materials
        cat.femaleSkinMaterial = mats.femaleSkin;
        cat.femaleSkinDarkMaterial = mats.femaleSkinDark;
        cat.maleSkinMaterial = mats.maleSkin;
        cat.maleSkinDarkMaterial = mats.maleSkinDark;
        cat.eyeMaterial = mats.eye;
        cat.eyeColorMaterials = mats.eyeColors;
        cat.hairMaterial = mats.hair;
        cat.peasantMatNormal = mats.peasantNormal;
        cat.peasantMatRare = mats.peasantRare;
        cat.rangerMatEpic = mats.rangerEpic;
        cat.rangerMatLegendary = mats.rangerLegendary;
        cat.rangerMatMythic = mats.rangerMythic;
        cat.rangerMatMysticLight = mats.rangerMysticLight;
        cat.rangerMatMysticDark = mats.rangerMysticDark;
        cat.weaponTrimMetalMaterial = mats.weaponMetal;
        cat.weaponTrimPropsMaterial = mats.weaponProps;
        cat.weaponMatNormal = mats.weaponNormal;
        cat.weaponMatRare = mats.weaponRare;
        cat.weaponMatEpic = mats.weaponEpic;
        cat.weaponMatLegendary = mats.weaponLegendary;
        cat.weaponMatMythic = mats.weaponMythic;
        cat.weaponMatMysticLight = mats.weaponMysticLight;
        cat.weaponMatMysticDark = mats.weaponMysticDark;

        EditorUtility.SetDirty(cat);
        return cat;
    }

    private static void UpgradeHeroPrefab(string prefabPath, string backupPath, EquipmentVisualCatalog catalog, Avatar femaleAvatar, AnimatorOverrideController aoc)
    {
        if (catalog == null || catalog.femaleBasePrefab == null || !File.Exists(prefabPath))
            return;

        // สำรอง Prefab เดิมเก็บไว้เสมอ (ครั้งแรกครั้งเดียว) เผื่อย้อนกลับเทียบ
        if (!File.Exists(backupPath))
            AssetDatabase.CopyAsset(prefabPath, backupPath);

        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            // ย้าย WeaponHitbox / BladeBase / BladeTip ชั่วคราวมาพักไว้ที่ Root ก่อนลบ Visual เก่า
            Transform existingHitbox = FindChildRecursive(root.transform, "WeaponHitbox");
            if (existingHitbox != null) existingHitbox.SetParent(root.transform, false);
            Transform existingBladeBase = FindChildRecursive(root.transform, "BladeBase");
            if (existingBladeBase != null) existingBladeBase.SetParent(root.transform, false);
            Transform existingBladeTip = FindChildRecursive(root.transform, "BladeTip");
            if (existingBladeTip != null) existingBladeTip.SetParent(root.transform, false);

            // ลบ Visual เก่า (Greek9 mesh / QuaterniusHeroVisual เก่า) โดยไม่แตะ NameLabel, BlockShieldVFX หรือ Root scripts!
            var toRemove = new List<GameObject>();
            for (int i = 0; i < root.transform.childCount; i++)
            {
                Transform ch = root.transform.GetChild(i);
                if (ch == null) continue;
                string n = ch.name;
                if (n.Equals("NameLabel", StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("BlockShieldVFX", StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("WeaponHitbox", StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("BladeBase", StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("BladeTip", StringComparison.OrdinalIgnoreCase))
                    continue;
                toRemove.Add(ch.gameObject);
            }
            for (int i = 0; i < toRemove.Count; i++)
                UnityEngine.Object.DestroyImmediate(toRemove[i]);

            // ลบคอมโพเนนต์เก่าของโมเดลดาบสองมือ Greek9 ที่ไม่ใช้กับ DoubleL OneHand_Up (ป้องกันมือซ้ายโดนดึงผิดท่า/Warning)
            foreach (var oldIk in root.GetComponentsInChildren<GreatSwordLeftHandIK>(true))
                UnityEngine.Object.DestroyImmediate(oldIk);
            foreach (var mb in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb != null && mb.GetType().Name.Equals("GreekSecondaryMotion", StringComparison.Ordinal))
                    UnityEngine.Object.DestroyImmediate(mb);
            }

            // ลบ Animator เปล่าบน Root (ถ้ามีและไม่มี Controller) เพื่อไม่ให้ GetComponentInChildren<Animator>() หยิบตัวเปล่าผิด
            var rootEmptyAnim = root.GetComponent<Animator>();
            if (rootEmptyAnim != null && rootEmptyAnim.runtimeAnimatorController == null)
                UnityEngine.Object.DestroyImmediate(rootEmptyAnim);

            // สร้างโมเดลตัวเปล่า Quaternius (Superhero_Female_FullBody) เป็น Child หลัก
            // หมุน Y = 180° เพราะ Quaternius Rig ที่ Export จาก Blender หันหน้าไปทาง -Z เมื่อเล่น Humanoid Animator
            // การหมุน 180° ทำให้ตัวละครหันหน้าเข้ากล้องทุกหน้าจอ (หน้าเริ่ม / เลือกตัวละคร / Lobby) และวิ่งไปข้างหน้า +Z ถูกต้องในเกม!
            GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(catalog.femaleBasePrefab, root.transform);
            visual.name = "QuaterniusHeroVisual";
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            visual.transform.localScale = Vector3.one;

            // ตั้ง Material URP Lit ให้ผิวหนังและดวงตา + สลับ Mesh ตัวเปล่าเป็น Female_HeadOnly (เหลือเฉพาะหัว+คอ กันตัวทะลุชุดเกราะ 100%)
            foreach (var smr in visual.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                smr.updateWhenOffscreen = true;
                bool isEyeObj = smr.name.IndexOf("Eye", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isEyeObj && catalog.femaleHeadOnlyMesh != null)
                    smr.sharedMesh = catalog.femaleHeadOnlyMesh;

                Material[] mats = smr.sharedMaterials;
                for (int m = 0; m < mats.Length; m++)
                {
                    string matName = mats[m] != null ? mats[m].name : smr.name;
                    bool isEye = isEyeObj || matName.IndexOf("Eye", StringComparison.OrdinalIgnoreCase) >= 0;
                    mats[m] = isEye && catalog.eyeMaterial != null ? catalog.eyeMaterial : catalog.femaleSkinMaterial;
                }
                smr.sharedMaterials = mats;
            }

            // ตั้งค่า Animator เพศหญิง (Humanoid + AOC_Aurelia_DoubleL — เสถียร 100% เฉพาะตัวหญิงตามที่ผู้เล่นต้องการ)
            Animator anim = visual.GetComponent<Animator>();
            if (anim == null) anim = visual.AddComponent<Animator>();
            if (femaleAvatar != null) anim.avatar = femaleAvatar;
            if (aoc != null) anim.runtimeAnimatorController = aoc;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            // ติดตั้ง PlayerEquipmentVisuals + สร้าง Socket บนกระดูก Humanoid จริง
            var eqVis = root.GetComponent<PlayerEquipmentVisuals>();
            if (eqVis == null) eqVis = root.AddComponent<PlayerEquipmentVisuals>();
            eqVis.ConfigureDualRigs(anim, null);
            eqVis.ApplyLoadout("iron_sword", "wooden_buckler", "hunter_vest", "leather_greaves", 0, force: true);
            eqVis.SetCombatStance(true);

            // ย้าย WeaponHitbox / BladeBase / BladeTip เข้าไปเกาะใต้ Sword_Hand ใหม่
            Transform swordHand = eqVis.SwordHandSocket;
            Transform swordBack = eqVis.SwordBackSocket;
            if (existingHitbox != null && swordHand != null)
            {
                existingHitbox.SetParent(swordHand, false);
                existingHitbox.localPosition = new Vector3(0f, 0.55f, 0f);
                existingHitbox.localRotation = Quaternion.identity;
                existingHitbox.localScale = Vector3.one;
            }
            if (existingBladeBase != null && swordHand != null)
            {
                existingBladeBase.SetParent(swordHand, false);
                existingBladeBase.localPosition = new Vector3(0f, 0.12f, 0f);
                existingBladeBase.localRotation = Quaternion.identity;
                existingBladeBase.localScale = Vector3.one;
            }
            if (existingBladeTip != null && swordHand != null)
            {
                existingBladeTip.SetParent(swordHand, false);
                existingBladeTip.localPosition = new Vector3(0f, 1.15f, 0f);
                existingBladeTip.localRotation = Quaternion.identity;
                existingBladeTip.localScale = Vector3.one;
            }

            // อัปเดตการอ้างอิง Animator / CharacterVisual / Sockets บนทุกคอมโพเนนต์ของ Root
            var netAnim = root.GetComponent<NetworkMecanimAnimator>();
            if (netAnim != null)
            {
                netAnim.Animator = anim;
                EditorUtility.SetDirty(netAnim);
            }

            var capsule = root.GetComponent<PlayerCapsule>();
            if (capsule != null)
            {
                var so = new SerializedObject(capsule);
                AssignObjProp(so, "characterVisual", visual.transform);
                AssignObjProp(so, "animator", anim);
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            var combat = root.GetComponent<PlayerCombat>();
            if (combat != null)
            {
                var so = new SerializedObject(combat);
                AssignObjProp(so, "animator", anim);
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            var driver = root.GetComponent<PlayerAnimationDriver>();
            if (driver != null)
            {
                var so = new SerializedObject(driver);
                AssignObjProp(so, "animator", anim);
                if (swordHand != null) AssignObjProp(so, "swordHand", swordHand.gameObject);
                if (swordBack != null) AssignObjProp(so, "swordBack", swordBack.gameObject);
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            var sweep = root.GetComponent<BladeSweepDetector>();
            if (sweep != null)
            {
                var so = new SerializedObject(sweep);
                if (existingBladeBase != null) AssignObjProp(so, "bladeBase", existingBladeBase);
                if (existingBladeTip != null) AssignObjProp(so, "bladeTip", existingBladeTip);
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            // คงการตั้งค่า NetworkTransform + Kinematic Rigidbody ที่แก้บัควาปไว้ 100%
            var nt = root.GetComponent<NetworkTransform>();
            if (nt != null)
                nt.ConfigFlags |= NetworkTransform.NetworkTransformFlags.DisableSharedModeInterpolation;
            var rb = root.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.isKinematic = true;
                rb.useGravity = false;
            }

            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void AssignObjProp(SerializedObject so, string propName, UnityEngine.Object value)
    {
        var p = so.FindProperty(propName);
        if (p != null) p.objectReferenceValue = value;
    }

    private static Transform FindChildRecursive(Transform parent, string targetName)
    {
        if (parent == null) return null;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform ch = parent.GetChild(i);
            if (ch.name.Equals(targetName, StringComparison.OrdinalIgnoreCase)) return ch;
            Transform nested = FindChildRecursive(ch, targetName);
            if (nested != null) return nested;
        }
        return null;
    }

    private static GameObject LoadGo(string path)
    {
        return AssetDatabase.LoadAssetAtPath<GameObject>(path);
    }

    private static void EnsureFolder(string assetFolderPath)
    {
        if (AssetDatabase.IsValidFolder(assetFolderPath)) return;
        string[] parts = assetFolderPath.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }
}
