#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

/// <summary>
/// ล้าง Keyword เก่าที่ค้างในไฟล์ Material (เช่น _FLIPBOOKBLENDING_OFF หลังอัปเกรด URP / Unity 6)
/// เพื่อยุติ Error "State comes from an incompatible keyword space / Keyword state size mismatch (29 vs 50 keywords)".
/// ทำงานครั้งเดียวต่อ Session และเรียกซ้ำได้ผ่าน Tools/TogetherWeStrong/Clean Stale VFX Material Keywords.
/// </summary>
[InitializeOnLoad]
public static class UrpMaterialKeywordCleaner
{
    private const string SessionKey = "TWS_UrpMatKeywordCleaned_v1";

    static UrpMaterialKeywordCleaner()
    {
        EditorApplication.delayCall += RunAutomaticPassOnce;
    }

    private static void RunAutomaticPassOnce()
    {
        if (SessionState.GetBool(SessionKey, false)) return;
        SessionState.SetBool(SessionKey, true);
        CleanAllVfxMaterialKeywords(interactive: false);
    }

    [MenuItem("Tools/TogetherWeStrong/Clean Stale VFX Material Keywords")]
    public static void CleanFromMenu()
    {
        CleanAllVfxMaterialKeywords(interactive: true);
    }

    public static void CleanAllVfxMaterialKeywords(bool interactive)
    {
        string[] searchFolders = { "Assets/yeen VFX", "Assets/_Project", "Assets/Organ" };
        string[] guids = AssetDatabase.FindAssets("t:Material", searchFolders);
        int fixedCount = 0;

        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path)) continue;
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null || mat.shader == null) continue;

            string shaderName = mat.shader.name ?? string.Empty;
            if (!shaderName.Contains("Particles/Unlit", StringComparison.Ordinal))
                continue;

            bool needsClean = false;
            var space = mat.shader.keywordSpace;
            string[] activeNames = mat.shaderKeywords;
            if (activeNames != null)
            {
                for (int i = 0; i < activeNames.Length; i++)
                {
                    if (!space.FindKeyword(activeNames[i]).isValid)
                    {
                        needsClean = true;
                        break;
                    }
                }
            }

            // บังคับรีเซ็ต LocalKeywordState บนไฟล์ที่มาจาก AssetVersion เก่า หรือมีคีย์เวิร์ดไม่ตรง KeywordSpace
            var so = new SerializedObject(mat);
            var invalidProp = so.FindProperty("m_InvalidKeywords");
            if (invalidProp != null && invalidProp.isArray && invalidProp.arraySize > 0)
            {
                invalidProp.ClearArray();
                needsClean = true;
            }

            if (needsClean)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                Shader sh = mat.shader;
                bool isTransparent = mat.HasProperty("_Surface") && mat.GetFloat("_Surface") >= 0.5f;
                bool isAdd = mat.HasProperty("_Blend") && Mathf.RoundToInt(mat.GetFloat("_Blend")) == 2;
                mat.shaderKeywords = Array.Empty<string>();
                mat.shader = sh;
                if (isTransparent) mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                if (isAdd) mat.EnableKeyword("_BLENDMODE_ADD");
                EditorUtility.SetDirty(mat);
                fixedCount++;
            }
        }

        if (fixedCount > 0)
        {
            AssetDatabase.SaveAssets();
            Debug.Log($"[UrpMaterialKeywordCleaner] Cleaned stale keyword spaces on {fixedCount} Particles/Unlit material(s).");
        }
        else if (interactive)
        {
            Debug.Log("[UrpMaterialKeywordCleaner] All scanned VFX materials already have valid keyword spaces.");
        }
    }
}
#endif
