using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public struct FishPrefabEntry
{
    public string fishId;
    public GameObject prefab;
}

/// <summary>
/// คลังอ้างอิงพรีแฟบจริงของระบบตกปลา (rod06.prefab + ปลา 20 สายพันธุ์จาก Assets/Fish/)
/// วางไว้ใน Resources/Fishing/FishingAssetCatalog.asset เพื่อให้โหลดได้ทั้งใน Unity Editor และ Standalone Build 100%
/// </summary>
public sealed class FishingAssetCatalog : ScriptableObject
{
    public const string ResourcesLoadPath = "Fishing/FishingAssetCatalog";

    public GameObject rodPrefab;
    public GameObject anglerNpcPrefab;
    public RuntimeAnimatorController anglerNpcController;
    public Material anglerBodyMat;
    public Material anglerTopMat;
    public Material anglerBotMat;
    public Material anglerHairMat;
    public Material anglerBeardMat;
    public Material anglerMoustacheMat;
    public Material anglerShoeMat;
    public List<FishPrefabEntry> fishPrefabs = new List<FishPrefabEntry>(20);

    private static FishingAssetCatalog s_cached;
    private Dictionary<string, GameObject> _lookup;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatic() => s_cached = null;

    public static FishingAssetCatalog Instance
    {
        get
        {
            if (s_cached == null)
                s_cached = Resources.Load<FishingAssetCatalog>(ResourcesLoadPath);
            return s_cached;
        }
    }

    public static GameObject ResolveRodPrefab()
    {
        var inst = Instance;
        if (inst != null && inst.rodPrefab != null)
            return inst.rodPrefab;
#if UNITY_EDITOR
        return UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Rod/Prefab/rod06.prefab");
#else
        return null;
#endif
    }

    public static GameObject ResolveAnglerNpcPrefab()
    {
        var inst = Instance;
        if (inst != null && inst.anglerNpcPrefab != null)
            return inst.anglerNpcPrefab;
#if UNITY_EDITOR
        return UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Organ/Models/NPC_Qestion/Man 1/Civilian 3.prefab");
#else
        return null;
#endif
    }

    public static RuntimeAnimatorController ResolveAnglerNpcController()
    {
        var inst = Instance;
        if (inst != null && inst.anglerNpcController != null)
            return inst.anglerNpcController;
#if UNITY_EDITOR
        return UnityEditor.AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/_Project/Animations/NPC_TownCivilian.controller");
#else
        return null;
#endif
    }

    public static Material ResolveAnglerMaterial(string slotHint)
    {
        string key = (slotHint ?? string.Empty).ToLowerInvariant();
        var inst = Instance;

        if (key.Contains("moust") || key.Contains("mus") || key.Contains("stache"))
        {
            if (inst != null && inst.anglerMoustacheMat != null) return inst.anglerMoustacheMat;
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Organ/Models/NPC_Qestion/Man 1/Mus.mat");
#endif
        }
        if (key.Contains("beard") || key.Contains("chin"))
        {
            if (inst != null && inst.anglerBeardMat != null) return inst.anglerBeardMat;
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Organ/Models/NPC_Qestion/Man 1/beard.mat");
#endif
        }
        if (key.Contains("hair") || key.Contains("brow"))
        {
            if (inst != null && inst.anglerHairMat != null) return inst.anglerHairMat;
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Organ/Models/NPC_Qestion/Man 1/Hair.mat");
#endif
        }
        if (key.Contains("shoe") || key.Contains("boot") || key.Contains("foot") || key.Contains("feet"))
        {
            if (inst != null && inst.anglerShoeMat != null) return inst.anglerShoeMat;
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Organ/Models/NPC_Qestion/Man 1/Shoe.mat");
#endif
        }
        if (key.Contains("bot") || key.Contains("pant") || key.Contains("trouser") || key.Contains("short") || key.Contains("leg"))
        {
            if (inst != null && inst.anglerBotMat != null) return inst.anglerBotMat;
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Organ/Models/NPC_Qestion/Man 1/Bot.mat");
#endif
        }
        if (key.Contains("top") || key.Contains("shirt") || key.Contains("coat") || key.Contains("jacket") || key.Contains("cloth") || key.Contains("vest") || key.Contains("torso"))
        {
            if (inst != null && inst.anglerTopMat != null) return inst.anglerTopMat;
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Organ/Models/NPC_Qestion/Man 1/Top.mat");
#endif
        }
        if (inst != null && inst.anglerBodyMat != null) return inst.anglerBodyMat;
#if UNITY_EDITOR
        return UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Organ/Models/NPC_Qestion/Man 1/Body.mat");
#else
        return null;
#endif
    }

    public static GameObject ResolveFishPrefab(string fishId)
    {
        if (string.IsNullOrEmpty(fishId)) return null;
        var inst = Instance;
        if (inst != null)
        {
            if (inst._lookup == null)
            {
                inst._lookup = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < inst.fishPrefabs.Count; i++)
                {
                    if (!string.IsNullOrEmpty(inst.fishPrefabs[i].fishId) && inst.fishPrefabs[i].prefab != null)
                        inst._lookup[inst.fishPrefabs[i].fishId] = inst.fishPrefabs[i].prefab;
                }
            }
            if (inst._lookup.TryGetValue(fishId, out var pf) && pf != null)
                return pf;
        }
#if UNITY_EDITOR
        var def = FishingCatalog.GetFish(fishId);
        if (def != null && !string.IsNullOrEmpty(def.prefabAssetPath))
            return UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(def.prefabAssetPath);
#endif
        return null;
    }
}
