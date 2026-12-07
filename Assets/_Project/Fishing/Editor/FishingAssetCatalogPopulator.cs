#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// เติมพรีแฟบ rod06.prefab และปลาทั้ง 20 ชนิดจาก Assets/Fish/ ลงใน Resources/Fishing/FishingAssetCatalog.asset อัตโนมัติ
/// เพื่อให้เวลาสร้าง Build จริง (Standalone .exe) เกมยังโหลดโมเดล 3D ปลาและเบ็ดได้ครบโดยไม่ต้องแก้โครงสร้างไฟล์ของเพื่อน
/// </summary>
[InitializeOnLoad]
public sealed class FishingAssetCatalogPopulator : IPreprocessBuildWithReport
{
    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report)
    {
        EnsurePopulated();
    }

    private const string AssetPath = "Assets/_Project/Fishing/Resources/Fishing/FishingAssetCatalog.asset";

    static FishingAssetCatalogPopulator()
    {
        EditorApplication.delayCall += EnsurePopulated;
    }

    [MenuItem("Tools/Fishing/Sync Fishing Asset Catalog")]
    public static void EnsurePopulated()
    {
        string dir = Path.GetDirectoryName(AssetPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        var catalog = AssetDatabase.LoadAssetAtPath<FishingAssetCatalog>(AssetPath);
        bool created = false;
        if (catalog == null)
        {
            catalog = ScriptableObject.CreateInstance<FishingAssetCatalog>();
            AssetDatabase.CreateAsset(catalog, AssetPath);
            created = true;
        }

        bool dirty = created;
        var rod = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Rod/Prefab/rod06.prefab");
        if (rod != null && catalog.rodPrefab != rod)
        {
            catalog.rodPrefab = rod;
            dirty = true;
        }

        var anglerNpc = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Organ/Models/NPC_Qestion/Man 1/Civilian 3.prefab");
        if (anglerNpc != null && catalog.anglerNpcPrefab != anglerNpc)
        {
            catalog.anglerNpcPrefab = anglerNpc;
            dirty = true;
        }

        var anglerCtrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/_Project/Animations/NPC_TownCivilian.controller");
        if (anglerCtrl != null && catalog.anglerNpcController != anglerCtrl)
        {
            catalog.anglerNpcController = anglerCtrl;
            dirty = true;
        }

        dirty |= AssignMat(ref catalog.anglerBodyMat, "Assets/Organ/Models/NPC_Qestion/Man 1/Body.mat");
        dirty |= AssignMat(ref catalog.anglerTopMat, "Assets/Organ/Models/NPC_Qestion/Man 1/Top.mat");
        dirty |= AssignMat(ref catalog.anglerBotMat, "Assets/Organ/Models/NPC_Qestion/Man 1/Bot.mat");
        dirty |= AssignMat(ref catalog.anglerHairMat, "Assets/Organ/Models/NPC_Qestion/Man 1/Hair.mat");
        dirty |= AssignMat(ref catalog.anglerBeardMat, "Assets/Organ/Models/NPC_Qestion/Man 1/beard.mat");
        dirty |= AssignMat(ref catalog.anglerMoustacheMat, "Assets/Organ/Models/NPC_Qestion/Man 1/Mus.mat");
        dirty |= AssignMat(ref catalog.anglerShoeMat, "Assets/Organ/Models/NPC_Qestion/Man 1/Shoe.mat");

        if (catalog.fishPrefabs.Count != FishingCatalog.AllFish.Length)
            dirty = true;

        var newList = new System.Collections.Generic.List<FishPrefabEntry>(FishingCatalog.AllFish.Length);
        for (int i = 0; i < FishingCatalog.AllFish.Length; i++)
        {
            var spec = FishingCatalog.AllFish[i];
            var pf = AssetDatabase.LoadAssetAtPath<GameObject>(spec.prefabAssetPath);
            if (!dirty && (i >= catalog.fishPrefabs.Count ||
                catalog.fishPrefabs[i].fishId != spec.fishId ||
                catalog.fishPrefabs[i].prefab != pf))
            {
                dirty = true;
            }
            newList.Add(new FishPrefabEntry { fishId = spec.fishId, prefab = pf });
        }

        if (dirty)
        {
            catalog.fishPrefabs = newList;
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
        }
    }

    private static bool AssignMat(ref Material field, string assetPath)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
        if (mat != null && field != mat)
        {
            field = mat;
            return true;
        }
        return false;
    }
}
#endif
