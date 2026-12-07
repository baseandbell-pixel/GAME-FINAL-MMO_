#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class MMORPGMapGraphicsSetup
{
    private const string MenuPath = "Tools/Apply MMORPG Map Graphics";
    private const string SsaoTypeFullName = "UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusion";

    // Exact values read from Assets/Settings/PC_RPAsset.asset
    private const bool TargetMainLightShadows = true;
    private const int TargetMainLightShadowResolution = 4096;
    private const float TargetShadowDistance = 350f;
    private const int TargetShadowCascadeCount = 4;
    private static readonly Vector3 TargetCascade4Split = new Vector3(0.06285714f, 0.18571429f, 0.44285715f);
    private const float TargetCascadeBorder = 0.25641027f;
    private const float TargetShadowDepthBias = 0.5f;
    private const float TargetShadowNormalBias = 0.8f;
    private const bool TargetSoftShadowsSupported = true;
    private const int TargetSoftShadowQuality = 3; // SoftShadowQuality.High
    private const bool TargetConservativeEnclosingSphere = true;
    private const bool TargetRequireDepthTexture = true;
    private const bool TargetRequireOpaqueTexture = true;
    private const int TargetOpaqueDownsampling = 1; // Downsampling._2xBilinear

    // Exact values read from Assets/Settings/PC_Renderer.asset -> ScreenSpaceAmbientOcclusion
    private const int TargetSsaoMethod = 0;                 // BlueNoise
    private const bool TargetSsaoDownsample = false;
    private const bool TargetSsaoAfterOpaque = false;
    private const int TargetSsaoSource = 1;                 // DepthNormals
    private const int TargetSsaoNormalSamples = 1;          // Medium
    private const float TargetSsaoIntensity = 0.85f;
    private const float TargetSsaoDirectLightingStrength = 0.25f;
    private const float TargetSsaoRadius = 0.8f;
    private const int TargetSsaoSamples = 0;                // High (12 samples)
    private const int TargetSsaoBlurQuality = 0;            // High (Bilateral)
    private const float TargetSsaoFalloff = 100f;
    private const int TargetSsaoLegacySampleCount = -1;

    [MenuItem(MenuPath)]
    public static void ApplyMMORPGMapGraphics()
    {
        // 1. Locate the currently active URP Asset without replacing it
        RenderPipelineAsset activeRp = QualitySettings.renderPipeline != null
            ? QualitySettings.renderPipeline
            : GraphicsSettings.defaultRenderPipeline;

        UniversalRenderPipelineAsset urpAsset = activeRp as UniversalRenderPipelineAsset;
        if (urpAsset == null)
        {
            string foundName = activeRp != null ? $"{activeRp.name} ({activeRp.GetType().Name})" : "None (Built-in)";
            EditorUtility.DisplayDialog(
                "URP Asset Not Found",
                $"Could not find an active UniversalRenderPipelineAsset.\n\n" +
                $"Currently active Render Pipeline: {foundName}\n\n" +
                "Please assign a URP Asset in Project Settings > Quality or Project Settings > Graphics first, then run this tool again.",
                "OK"
            );
            return;
        }

        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Apply MMORPG Map Graphics");

        // 2. Apply exact URP Asset settings via SerializedObject
        ApplyUrpAssetSettings(urpAsset);

        // 3. Locate the active UniversalRendererData and configure/attach SSAO
        UniversalRendererData rendererData = GetActiveUniversalRendererData(urpAsset);
        string ssaoStatus;

        if (rendererData != null)
        {
            ssaoStatus = ConfigureOrAddSsao(rendererData);
        }
        else
        {
            ssaoStatus = "Skipped (active default renderer is not a UniversalRendererData)";
            Debug.LogWarning(
                $"[MMORPGMapGraphicsSetup] Active renderer on '{urpAsset.name}' is not a UniversalRendererData. " +
                "URP Asset shadow/texture settings were applied, but SSAO was skipped."
            );
        }

        Undo.CollapseUndoOperations(undoGroup);
        AssetDatabase.SaveAssets();
        SceneView.RepaintAll();

        string urpPath = AssetDatabase.GetAssetPath(urpAsset);
        string rendererSummary = rendererData != null
            ? $"{rendererData.name} ({AssetDatabase.GetAssetPath(rendererData)})"
            : "None";

        Debug.Log(
            $"[MMORPGMapGraphicsSetup] Applied MMORPG map graphics successfully!\n" +
            $"  URP Asset: {urpAsset.name} ({urpPath})\n" +
            $"  Renderer: {rendererSummary}\n" +
            $"  SSAO: {ssaoStatus}"
        );

        EditorUtility.DisplayDialog(
            "MMORPG Map Graphics Applied",
            $"Updated Active URP Asset:\n  {urpAsset.name}\n  ({urpPath})\n\n" +
            $"Updated Active Renderer:\n  {rendererSummary}\n\n" +
            $"SSAO Feature:\n  {ssaoStatus}\n\n" +
            "Applied Settings:\n" +
            "  • Main Light Shadows: On (4096), Soft Shadows: High\n" +
            "  • Shadow Distance: 350, 4 Cascades (22m / 65m / 155m), Border: 50m\n" +
            "  • Depth Bias: 0.5, Normal Bias: 0.8\n" +
            "  • Depth Texture: On, Opaque Texture: On (2x Bilinear)\n" +
            "  • SSAO: Blue Noise, Intensity 0.85, Radius 0.8, Falloff 100\n\n" +
            "All existing URP Assets and Renderer Features were preserved.",
            "OK"
        );
    }

    private static void ApplyUrpAssetSettings(UniversalRenderPipelineAsset urpAsset)
    {
        Undo.RecordObject(urpAsset, "Apply MMORPG Map URP Settings");

        SerializedObject urpSo = new SerializedObject(urpAsset);
        urpSo.Update();

        // Shadows & Main Light
        SetBool(urpSo, "m_MainLightShadowsSupported", TargetMainLightShadows);
        SetBool(urpSo, "m_AnyShadowsSupported", TargetMainLightShadows);
        SetInt(urpSo, "m_MainLightShadowmapResolution", TargetMainLightShadowResolution);
        SetFloat(urpSo, "m_ShadowDistance", TargetShadowDistance);
        SetInt(urpSo, "m_ShadowCascadeCount", TargetShadowCascadeCount);
        SetVector3(urpSo, "m_Cascade4Split", TargetCascade4Split);
        SetFloat(urpSo, "m_CascadeBorder", TargetCascadeBorder);
        SetFloat(urpSo, "m_ShadowDepthBias", TargetShadowDepthBias);
        SetFloat(urpSo, "m_ShadowNormalBias", TargetShadowNormalBias);
        SetBool(urpSo, "m_SoftShadowsSupported", TargetSoftShadowsSupported);
        SetInt(urpSo, "m_SoftShadowQuality", TargetSoftShadowQuality);
        SetBool(urpSo, "m_ConservativeEnclosingSphere", TargetConservativeEnclosingSphere);

        // Textures (required for stylized water shader & SSAO)
        SetBool(urpSo, "m_RequireDepthTexture", TargetRequireDepthTexture);
        SetBool(urpSo, "m_RequireOpaqueTexture", TargetRequireOpaqueTexture);
        SetInt(urpSo, "m_OpaqueDownsampling", TargetOpaqueDownsampling);

        urpSo.ApplyModifiedProperties();
        EditorUtility.SetDirty(urpAsset);
    }

    private static UniversalRendererData GetActiveUniversalRendererData(UniversalRenderPipelineAsset urpAsset)
    {
        SerializedObject urpSo = new SerializedObject(urpAsset);
        SerializedProperty listProp = urpSo.FindProperty("m_RendererDataList");
        SerializedProperty defaultIndexProp = urpSo.FindProperty("m_DefaultRendererIndex");

        if (listProp == null || !listProp.isArray || listProp.arraySize == 0)
            return null;

        int defaultIndex = defaultIndexProp != null ? defaultIndexProp.intValue : 0;
        if (defaultIndex < 0 || defaultIndex >= listProp.arraySize)
            defaultIndex = 0;

        SerializedProperty defaultElem = listProp.GetArrayElementAtIndex(defaultIndex);
        UniversalRendererData activeRenderer = defaultElem.objectReferenceValue as UniversalRendererData;
        if (activeRenderer != null)
            return activeRenderer;

        // Fallback: search for first valid UniversalRendererData if default slot was empty
        for (int i = 0; i < listProp.arraySize; i++)
        {
            UniversalRendererData candidate = listProp.GetArrayElementAtIndex(i).objectReferenceValue as UniversalRendererData;
            if (candidate != null)
                return candidate;
        }

        return null;
    }

    private static string ConfigureOrAddSsao(UniversalRendererData rendererData)
    {
        Type ssaoType = typeof(UniversalRendererData).Assembly.GetType(SsaoTypeFullName);
        if (ssaoType == null || !typeof(ScriptableRendererFeature).IsAssignableFrom(ssaoType))
        {
            Debug.LogError($"[MMORPGMapGraphicsSetup] Could not locate URP type '{SsaoTypeFullName}'.");
            return "Failed (ScreenSpaceAmbientOcclusion type not found in URP assembly)";
        }

        SerializedObject rendererSo = new SerializedObject(rendererData);
        rendererSo.Update();

        SerializedProperty featuresProp = rendererSo.FindProperty("m_RendererFeatures");
        SerializedProperty featureMapProp = rendererSo.FindProperty("m_RendererFeatureMap");

        if (featuresProp == null || !featuresProp.isArray)
        {
            Debug.LogError($"[MMORPGMapGraphicsSetup] Could not access m_RendererFeatures on '{rendererData.name}'.");
            return "Failed (m_RendererFeatures property missing)";
        }

        // Look for an existing SSAO feature on this renderer
        ScriptableRendererFeature ssaoFeature = null;
        for (int i = 0; i < featuresProp.arraySize; i++)
        {
            UnityEngine.Object obj = featuresProp.GetArrayElementAtIndex(i).objectReferenceValue;
            if (obj != null && obj.GetType() == ssaoType)
            {
                ssaoFeature = obj as ScriptableRendererFeature;
                break;
            }
        }

        bool createdNew = false;

        if (ssaoFeature == null)
        {
            Undo.RecordObject(rendererData, "Add ScreenSpaceAmbientOcclusion Feature");

            ssaoFeature = (ScriptableRendererFeature)ScriptableObject.CreateInstance(ssaoType);
            ssaoFeature.name = ssaoType.Name;
            ssaoFeature.hideFlags |= HideFlags.HideInHierarchy;
            Undo.RegisterCreatedObjectUndo(ssaoFeature, "Create ScreenSpaceAmbientOcclusion");

            if (EditorUtility.IsPersistent(rendererData))
                AssetDatabase.AddObjectToAsset(ssaoFeature, rendererData);

            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(ssaoFeature, out _, out long localId);

            int newIndex = featuresProp.arraySize;
            featuresProp.arraySize++;
            featuresProp.GetArrayElementAtIndex(newIndex).objectReferenceValue = ssaoFeature;

            // Keep m_RendererFeatureMap synchronized with m_RendererFeatures (matching URP's ScriptableRendererDataEditor)
            if (featureMapProp != null && featureMapProp.isArray)
            {
                while (featureMapProp.arraySize < featuresProp.arraySize)
                {
                    int idx = featureMapProp.arraySize;
                    featureMapProp.arraySize++;
                    UnityEngine.Object existingObj = featuresProp.GetArrayElementAtIndex(idx).objectReferenceValue;
                    long existingLocalId = 0;
                    if (existingObj != null)
                        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(existingObj, out _, out existingLocalId);
                    featureMapProp.GetArrayElementAtIndex(idx).longValue = existingLocalId;
                }

                featureMapProp.GetArrayElementAtIndex(newIndex).longValue = localId;
            }

            rendererSo.ApplyModifiedProperties();
            createdNew = true;
        }

        ApplySsaoSettings(ssaoFeature);

        // Invalidate the ScriptableRendererData so URP rebuilds render passes immediately
        rendererData.SetDirty();
        EditorUtility.SetDirty(rendererData);

        return createdNew
            ? "Added new ScreenSpaceAmbientOcclusion feature & applied settings"
            : "Enabled & updated existing ScreenSpaceAmbientOcclusion feature";
    }

    private static void ApplySsaoSettings(ScriptableRendererFeature ssaoFeature)
    {
        Undo.RecordObject(ssaoFeature, "Apply MMORPG Map SSAO Settings");

        ssaoFeature.SetActive(true);

        SerializedObject ssaoSo = new SerializedObject(ssaoFeature);
        ssaoSo.Update();

        SetBool(ssaoSo, "m_Active", true);

        SerializedProperty settingsProp = ssaoSo.FindProperty("m_Settings");
        if (settingsProp != null)
        {
            SetRelativeInt(settingsProp, "AOMethod", TargetSsaoMethod);
            SetRelativeBool(settingsProp, "Downsample", TargetSsaoDownsample);
            SetRelativeBool(settingsProp, "AfterOpaque", TargetSsaoAfterOpaque);
            SetRelativeInt(settingsProp, "Source", TargetSsaoSource);
            SetRelativeInt(settingsProp, "NormalSamples", TargetSsaoNormalSamples);
            SetRelativeFloat(settingsProp, "Intensity", TargetSsaoIntensity);
            SetRelativeFloat(settingsProp, "DirectLightingStrength", TargetSsaoDirectLightingStrength);
            SetRelativeFloat(settingsProp, "Radius", TargetSsaoRadius);
            SetRelativeInt(settingsProp, "Samples", TargetSsaoSamples);
            SetRelativeInt(settingsProp, "BlurQuality", TargetSsaoBlurQuality);
            SetRelativeFloat(settingsProp, "Falloff", TargetSsaoFalloff);
            SetRelativeInt(settingsProp, "SampleCount", TargetSsaoLegacySampleCount);
        }
        else
        {
            Debug.LogWarning("[MMORPGMapGraphicsSetup] Could not locate 'm_Settings' on ScreenSpaceAmbientOcclusion.");
        }

        ssaoSo.ApplyModifiedProperties();
        EditorUtility.SetDirty(ssaoFeature);
    }

    private static void SetBool(SerializedObject so, string name, bool value)
    {
        SerializedProperty prop = so.FindProperty(name);
        if (prop != null)
            prop.boolValue = value;
    }

    private static void SetInt(SerializedObject so, string name, int value)
    {
        SerializedProperty prop = so.FindProperty(name);
        if (prop != null)
            prop.intValue = value;
    }

    private static void SetFloat(SerializedObject so, string name, float value)
    {
        SerializedProperty prop = so.FindProperty(name);
        if (prop != null)
            prop.floatValue = value;
    }

    private static void SetVector3(SerializedObject so, string name, Vector3 value)
    {
        SerializedProperty prop = so.FindProperty(name);
        if (prop != null)
            prop.vector3Value = value;
    }

    private static void SetRelativeBool(SerializedProperty parent, string name, bool value)
    {
        SerializedProperty prop = parent.FindPropertyRelative(name);
        if (prop != null)
            prop.boolValue = value;
    }

    private static void SetRelativeInt(SerializedProperty parent, string name, int value)
    {
        SerializedProperty prop = parent.FindPropertyRelative(name);
        if (prop != null)
            prop.intValue = value;
    }

    private static void SetRelativeFloat(SerializedProperty parent, string name, float value)
    {
        SerializedProperty prop = parent.FindPropertyRelative(name);
        if (prop != null)
            prop.floatValue = value;
    }
}
#endif
