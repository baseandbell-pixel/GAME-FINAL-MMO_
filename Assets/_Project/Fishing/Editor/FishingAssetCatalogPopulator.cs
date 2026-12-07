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

        EnsureDraggableAnglerPrefab(false);
    }

    private const string DraggableAnglerPrefabPath = "Assets/_Project/Fishing/Prefabs/NPC_Angler_Kai.prefab";

    [MenuItem("Tools/Fishing/Create or Rebuild Uncle Kai Prefab")]
    public static void RebuildDraggableAnglerPrefabMenu()
    {
        EnsureDraggableAnglerPrefab(true);
        var pf = AssetDatabase.LoadAssetAtPath<GameObject>(DraggableAnglerPrefabPath);
        if (pf != null)
        {
            Selection.activeObject = pf;
            EditorGUIUtility.PingObject(pf);
        }
    }

    public static void EnsureDraggableAnglerPrefab(bool forceRebuild)
    {
        if (!forceRebuild && AssetDatabase.LoadAssetAtPath<GameObject>(DraggableAnglerPrefabPath) != null)
            return;

        GameObject baseModel = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Organ/Models/NPC_Qestion/Man 1/Civilian 3.prefab");
        if (baseModel == null) return;

        string dir = Path.GetDirectoryName(DraggableAnglerPrefabPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        GameObject root = new GameObject("NPC_Angler_Kai");
        try
        {
            root.AddComponent<AnglerNpcInteractable>();
            CapsuleCollider cap = root.AddComponent<CapsuleCollider>();
            cap.center = new Vector3(0f, 1.0f, 0f);
            cap.radius = 0.42f;
            cap.height = 2.0f;

            GameObject body = new GameObject("AnglerBody");
            body.transform.SetParent(root.transform, false);

            GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(baseModel, body.transform);
            model.name = "AnglerCharacterModel";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;

            foreach (Collider c in model.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(c);
            foreach (Rigidbody rb in model.GetComponentsInChildren<Rigidbody>(true))
                Object.DestroyImmediate(rb);

            // ใส่สี + เท็กซ์เจอร์ URP ทั้ง 7 ชิ้นลงใน Prefab โดยตรง (เห็นสีครบตั้งแต่ใน Scene View!)
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                Material[] shared = r.sharedMaterials;
                if (shared == null || shared.Length == 0) continue;
                Material[] mapped = new Material[shared.Length];
                for (int m = 0; m < shared.Length; m++)
                {
                    string matName = shared[m] != null ? shared[m].name : string.Empty;
                    Material resolved = FishingAssetCatalog.ResolveAnglerMaterial($"{r.name} {matName}");
                    mapped[m] = resolved != null ? resolved : shared[m];
                }
                r.sharedMaterials = mapped;
            }

            RuntimeAnimatorController ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/_Project/Animations/NPC_TownCivilian.controller");
            Animator anim = model.GetComponentInChildren<Animator>(true);
            if (anim != null)
            {
                anim.applyRootMotion = false;
                anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                if (ctrl != null) anim.runtimeAnimatorController = ctrl;
            }

            Bounds b = new Bounds(model.transform.position, Vector3.zero);
            bool hasBounds = false;
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
            {
                if (!hasBounds) { b = r.bounds; hasBounds = true; }
                else b.Encapsulate(r.bounds);
            }
            if (hasBounds && b.size.y > 0.01f)
            {
                float scaleFix = Mathf.Clamp(1.74f / b.size.y, 0.05f, 30f);
                model.transform.localScale *= scaleFix;

                b = new Bounds(model.transform.position, Vector3.zero);
                hasBounds = false;
                foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
                {
                    if (!hasBounds) { b = r.bounds; hasBounds = true; }
                    else b.Encapsulate(r.bounds);
                }
                if (hasBounds)
                {
                    float yShift = root.transform.position.y - b.min.y;
                    model.transform.position += new Vector3(0f, yShift, 0f);
                }
            }

            PrefabUtility.SaveAsPrefabAsset(root, DraggableAnglerPrefabPath);
            AssetDatabase.SaveAssets();
        }
        finally
        {
            Object.DestroyImmediate(root);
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
