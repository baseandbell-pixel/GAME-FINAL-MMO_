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
