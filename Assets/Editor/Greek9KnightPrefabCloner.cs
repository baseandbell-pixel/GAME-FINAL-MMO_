using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor utility that creates/updates Greek9_Knight.prefab by cloning all components,
/// Animator controller, added child sockets/hitboxes/IK/NameLabel, and bone/component references
/// from Greek9.prefab onto the Greek9_Knight.fbx model.
/// </summary>
public static class Greek9KnightPrefabCloner
{
    private const string SourcePrefabPath =
        "Assets/Organ/Models/Prefab/Role/GreatSwordPrefab/PrefabFinal/Greek9.prefab";

    private const string TargetModelPath =
        "Assets/Organ/Models/Prefab/Role/GreatSwordPrefab/GreatSword2/Greek9_Knight.fbx";

    private const string OutputPrefabPath =
        "Assets/Organ/Models/Prefab/Role/GreatSwordPrefab/PrefabFinal/Greek9_Knight.prefab";

    private const string TargetModelV2Path =
        "Assets/Organ/Models/Prefab/Role/GreatSwordPrefab/GreatSword2/Greek9_Knight_v2.fbx";

    private const string OutputPrefabV2Path =
        "Assets/Organ/Models/Prefab/Role/GreatSwordPrefab/PrefabFinal/Greek9_Knight_v2.prefab";

    [MenuItem("Tools/Greek9/Create Greek9_Knight_v2 Prefab (Clone from Greek9)")]
    public static void CreateGreek9KnightV2Prefab()
    {
        CloneModelFromGreek9(TargetModelV2Path, OutputPrefabV2Path, "Greek9_Knight_v2");
    }

    [MenuItem("Tools/Greek9/Create Greek9_Knight Prefab (Clone from Greek9)")]
    public static void CreateGreek9KnightPrefab()
    {
        CloneModelFromGreek9(TargetModelPath, OutputPrefabPath, "Greek9_Knight");
    }

    [MenuItem("Tools/Greek9/Apply Task 2 Skirt Anti-Flutter Preset (Greek9_Knight_v2)")]
    public static void ApplyTask2AntiFlutterPresetV2()
    {
        GameObject prefabRoot = PrefabUtility.LoadPrefabContents(OutputPrefabV2Path);
        if (prefabRoot == null)
        {
            Debug.LogError($"[Greek9KnightPrefabCloner] Prefab not found at: {OutputPrefabV2Path}. Run Task 1 first.");
            return;
        }

        try
        {
            GreekSecondaryMotion motion = prefabRoot.GetComponent<GreekSecondaryMotion>();
            if (motion == null)
            {
                Debug.LogError("[Greek9KnightPrefabCloner] GreekSecondaryMotion component not found on Greek9_Knight_v2.prefab.");
                return;
            }

            motion.useFrontBackSideConstraint = false;
            motion.useSweptCapsuleCollision = false;
            motion.allowRootPushOut = false;
            motion.useHorizontalBridgeCollision = false;
            motion.capsuleScale = 0.8f;

            Animator anim = prefabRoot.GetComponent<Animator>();
            if (anim != null)
            {
                anim.updateMode = AnimatorUpdateMode.Normal;
            }

            PrefabUtility.SaveAsPrefabAsset(prefabRoot, OutputPrefabV2Path);
            AssetDatabase.SaveAssets();
            Debug.Log("[Greek9KnightPrefabCloner] Applied Task 2 anti-flutter preset (a-e) to Greek9_Knight_v2.prefab.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }
    }

    private static void CloneModelFromGreek9(string targetModelPath, string outputPrefabPath, string prefabName)
    {
        GameObject sourcePrefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePrefabPath);
        if (sourcePrefabAsset == null)
        {
            Debug.LogError($"[Greek9KnightPrefabCloner] Source prefab not found at: {SourcePrefabPath}");
            return;
        }

        GameObject targetModelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(targetModelPath);
        if (targetModelAsset == null)
        {
            Debug.LogError($"[Greek9KnightPrefabCloner] Target FBX model not found at: {targetModelPath}");
            return;
        }

        GameObject sourceInstance = null;
        GameObject targetInstance = null;

        try
        {
            sourceInstance = (GameObject)PrefabUtility.InstantiatePrefab(sourcePrefabAsset);
            targetInstance = (GameObject)PrefabUtility.InstantiatePrefab(targetModelAsset);

            if (sourceInstance == null || targetInstance == null)
            {
                Debug.LogError("[Greek9KnightPrefabCloner] Failed to instantiate source prefab or target model.");
                return;
            }

            sourceInstance.name = sourcePrefabAsset.name;
            targetInstance.name = prefabName;

            // Copy basic GameObject metadata on root
            targetInstance.tag = sourceInstance.tag;
            targetInstance.layer = sourceInstance.layer;
            targetInstance.isStatic = sourceInstance.isStatic;

            // Build lookup maps for bones/transforms
            var boneMapper = new BoneMapper(sourceInstance, targetInstance);

            // Map of every source UnityEngine.Object -> corresponding target UnityEngine.Object
            var refMap = new Dictionary<UnityEngine.Object, UnityEngine.Object>();
            refMap[sourceInstance] = targetInstance;
            refMap[sourceInstance.transform] = targetInstance.transform;

            // Copy Animator settings while preserving Greek9_Knight's own Avatar
            CopyAnimatorSettings(sourceInstance, targetInstance, refMap);

            // Keep Greek9_Knight.fbx's own materials untouched (do not overwrite materials)

            // 1) Clone all added child GameObjects (NameLabel, SwordSocket, BackSwordSocket, LeftElbowHint, etc.)
            int addedChildrenCount = 0;
            var addedChildrenLog = new List<string>();
            CloneAddedChildGameObjects(sourceInstance, targetInstance, boneMapper, refMap, ref addedChildrenCount, addedChildrenLog);

            // 2) Copy all root components from sourceInstance to targetInstance
            int copiedComponentsCount = CopyRootComponents(sourceInstance, targetInstance, refMap);

            // 3) Remap all serialized ObjectReferences on targetInstance & its cloned children
            int remappedRefsCount = 0;
            var unresolvedWarnings = new List<string>();
            RemapAllSerializedReferences(sourceInstance, targetInstance, boneMapper, refMap, ref remappedRefsCount, unresolvedWarnings);

            // 4) Ensure Photon Fusion NetworkObject gets a distinct SortKey (if present)
            AssignDistinctNetworkObjectSortKey(targetInstance, prefabName);

            // 5) Ensure Animator Update Mode is Normal and run AutoSetupColliders + Build on GreekSecondaryMotion
            Animator targetAnim = targetInstance.GetComponent<Animator>();
            bool isHumanAvatar = false;
            AnimatorUpdateMode animUpdateMode = AnimatorUpdateMode.Normal;
            if (targetAnim != null)
            {
                targetAnim.updateMode = AnimatorUpdateMode.Normal;
                isHumanAvatar = targetAnim.isHuman;
                animUpdateMode = targetAnim.updateMode;
            }

            GreekSecondaryMotion motion = targetInstance.GetComponent<GreekSecondaryMotion>();
            if (motion != null)
            {
                motion.AutoSetupColliders();
                motion.Build();
            }

            // 6) Save output prefab
            string outputDir = Path.GetDirectoryName(outputPrefabPath);
            if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
            {
                Directory.CreateDirectory(outputDir);
            }

            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(targetInstance, outputPrefabPath, out bool success);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (!success || savedPrefab == null)
            {
                Debug.LogError($"[Greek9KnightPrefabCloner] Failed to save prefab to: {outputPrefabPath}");
                return;
            }

            Selection.activeObject = savedPrefab;
            EditorGUIUtility.PingObject(savedPrefab);

            // Log diagnostics on Knight meshes vs sockets so we can confirm visibility and scale
            int knightSkinnedMeshes = targetInstance.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length;
            int totalRenderers = targetInstance.GetComponentsInChildren<Renderer>(true).Length;

            string report =
                $"[Greek9KnightPrefabCloner] Successfully created {outputPrefabPath}\n" +
                $"- Animator: isHuman={isHumanAvatar}, updateMode={animUpdateMode}\n" +
                $"- Knight SkinnedMeshRenderers: {knightSkinnedMeshes}, Total Renderers: {totalRenderers}\n" +
                $"- Root components copied: {copiedComponentsCount}\n" +
                $"- Added child subtrees cloned: {addedChildrenCount} ({string.Join(", ", addedChildrenLog)})\n" +
                $"- Internal references remapped: {remappedRefsCount}\n" +
                $"- GreekSecondaryMotion: AutoSetupColliders + Build completed";

            Debug.Log(report, savedPrefab);

            foreach (string warning in unresolvedWarnings)
            {
                Debug.LogWarning($"[Greek9KnightPrefabCloner] {warning}", savedPrefab);
            }

            if (!Application.isBatchMode)
            {
                EditorUtility.DisplayDialog(
                    $"{prefabName} Prefab Created",
                    $"สร้าง Prefab เรียบร้อยแล้ว!\n\n" +
                    $"Path: {outputPrefabPath}\n" +
                    $"Humanoid Avatar: {(isHumanAvatar ? "OK" : "MISSING!")}\n" +
                    $"Animator UpdateMode: {animUpdateMode}\n" +
                    $"Knight Meshes: {knightSkinnedMeshes}\n" +
                    $"Components: {copiedComponentsCount}\n" +
                    $"Child Objects: {addedChildrenCount}\n" +
                    $"AutoSetupColliders + Rebuild Chains: OK\n" +
                    (unresolvedWarnings.Count > 0
                        ? $"\nWarnings: {unresolvedWarnings.Count} (ดูรายละเอียดใน Console)"
                        : "\nไม่พบ Warning — Reference เชื่อมครบทั้งหมด"),
                    "OK");
            }
        }
        finally
        {
            if (sourceInstance != null)
            {
                UnityEngine.Object.DestroyImmediate(sourceInstance);
            }

            if (targetInstance != null)
            {
                UnityEngine.Object.DestroyImmediate(targetInstance);
            }
        }
    }

    private static void CopyAnimatorSettings(
        GameObject sourceRoot,
        GameObject targetRoot,
        Dictionary<UnityEngine.Object, UnityEngine.Object> refMap)
    {
        Animator srcAnim = sourceRoot.GetComponent<Animator>();
        if (srcAnim == null)
            return;

        Animator dstAnim = targetRoot.GetComponent<Animator>();
        if (dstAnim == null)
            dstAnim = targetRoot.AddComponent<Animator>();

        Avatar originalTargetAvatar = dstAnim.avatar;
        EditorUtility.CopySerialized(srcAnim, dstAnim);

        // Preserve Greek9_Knight's own Avatar so humanoid animation retargeting works properly
        if (originalTargetAvatar != null)
        {
            dstAnim.avatar = originalTargetAvatar;
        }

        refMap[srcAnim] = dstAnim;
    }

    private static void CloneAddedChildGameObjects(
        GameObject sourceRoot,
        GameObject targetRoot,
        BoneMapper boneMapper,
        Dictionary<UnityEngine.Object, UnityEngine.Object> refMap,
        ref int addedChildrenCount,
        List<string> addedChildrenLog)
    {
        // Identify top-level added GameObjects inside Greek9.prefab
        // (i.e. GameObjects that do not originate from the Greek9.fbx base model, and whose parent DOES originate from the base model)
        var addedRoots = new List<Transform>();
        CollectAddedSubtreeRoots(sourceRoot.transform, sourceRoot.transform, addedRoots);

        foreach (Transform srcAdded in addedRoots)
        {
            Transform srcParent = srcAdded.parent;
            Transform dstParent = boneMapper.MapTransform(srcParent);
            if (dstParent == null)
            {
                dstParent = targetRoot.transform;
                Debug.LogWarning(
                    $"[Greek9KnightPrefabCloner] Could not find matching parent bone '{srcParent?.name}' for '{srcAdded.name}'. Attached to root instead.");
            }

            GameObject cloned = UnityEngine.Object.Instantiate(srcAdded.gameObject, dstParent, false);
            cloned.name = srcAdded.name;

            // Compensate if parent bone lossyScale differs between Greek9.fbx and Greek9_Knight.fbx (e.g. Blender 100x Armature scale)
            Vector3 srcParentScale = srcParent != null ? srcParent.lossyScale : Vector3.one;
            Vector3 dstParentScale = dstParent.lossyScale;
            Vector3 scaleRatio = new Vector3(
                Mathf.Abs(dstParentScale.x) > 1e-5f ? srcParentScale.x / dstParentScale.x : 1f,
                Mathf.Abs(dstParentScale.y) > 1e-5f ? srcParentScale.y / dstParentScale.y : 1f,
                Mathf.Abs(dstParentScale.z) > 1e-5f ? srcParentScale.z / dstParentScale.z : 1f);

            cloned.transform.localPosition = Vector3.Scale(srcAdded.localPosition, scaleRatio);
            cloned.transform.localRotation = srcAdded.localRotation;
            cloned.transform.localScale = Vector3.Scale(srcAdded.localScale, scaleRatio);
            cloned.SetActive(srcAdded.gameObject.activeSelf);

            RegisterSubtreeMapping(srcAdded, cloned.transform, refMap);

            addedChildrenCount++;
            addedChildrenLog.Add($"{cloned.name} -> {dstParent.name} (scaleRatio={scaleRatio.x:F3})");
        }
    }

    private static void CollectAddedSubtreeRoots(
        Transform current,
        Transform prefabRoot,
        List<Transform> results)
    {
        for (int i = 0; i < current.childCount; i++)
        {
            Transform child = current.GetChild(i);
            bool isFromBaseFbx = IsFromSourceModelFbx(child.gameObject, prefabRoot.gameObject);

            if (!isFromBaseFbx)
            {
                results.Add(child);
                // Do not recurse into added subtrees; Instantiate clones the entire subtree
            }
            else
            {
                CollectAddedSubtreeRoots(child, prefabRoot, results);
            }
        }
    }

    private static bool IsFromSourceModelFbx(GameObject go, GameObject prefabRoot)
    {
        // Check if this object corresponds to an object inside the FBX model asset
        GameObject original = PrefabUtility.GetCorrespondingObjectFromOriginalSource(go);
        if (original == null)
            return false;

        string assetPath = AssetDatabase.GetAssetPath(original);
        if (string.IsNullOrEmpty(assetPath))
            return false;

        GameObject rootOriginal = PrefabUtility.GetCorrespondingObjectFromOriginalSource(prefabRoot);
        string rootAssetPath = rootOriginal != null ? AssetDatabase.GetAssetPath(rootOriginal) : string.Empty;

        return !string.IsNullOrEmpty(rootAssetPath) &&
               string.Equals(assetPath, rootAssetPath, StringComparison.OrdinalIgnoreCase);
    }

    private static void RegisterSubtreeMapping(
        Transform srcTransform,
        Transform dstTransform,
        Dictionary<UnityEngine.Object, UnityEngine.Object> refMap)
    {
        refMap[srcTransform.gameObject] = dstTransform.gameObject;
        refMap[srcTransform] = dstTransform;

        Component[] srcComps = srcTransform.GetComponents<Component>();
        Component[] dstComps = dstTransform.GetComponents<Component>();
        int count = Mathf.Min(srcComps.Length, dstComps.Length);
        for (int i = 0; i < count; i++)
        {
            if (srcComps[i] != null && dstComps[i] != null && srcComps[i].GetType() == dstComps[i].GetType())
            {
                refMap[srcComps[i]] = dstComps[i];
            }
        }

        int childCount = Mathf.Min(srcTransform.childCount, dstTransform.childCount);
        for (int i = 0; i < childCount; i++)
        {
            RegisterSubtreeMapping(srcTransform.GetChild(i), dstTransform.GetChild(i), refMap);
        }
    }

    private static int CopyRootComponents(
        GameObject sourceRoot,
        GameObject targetRoot,
        Dictionary<UnityEngine.Object, UnityEngine.Object> refMap)
    {
        Component[] srcComponents = sourceRoot.GetComponents<Component>();
        int copied = 0;

        foreach (Component srcComp in srcComponents)
        {
            if (srcComp == null) continue;
            if (srcComp is Transform) continue;
            if (srcComp is Animator) continue; // Already copied with preserved Avatar

            Type compType = srcComp.GetType();
            Component dstComp = targetRoot.GetComponent(compType);
            if (dstComp == null)
            {
                dstComp = targetRoot.AddComponent(compType);
            }

            if (dstComp == null)
            {
                Debug.LogWarning($"[Greek9KnightPrefabCloner] Could not add component {compType.FullName}");
                continue;
            }

            EditorUtility.CopySerialized(srcComp, dstComp);
            refMap[srcComp] = dstComp;
            copied++;
        }

        return copied;
    }

    private static void RemapAllSerializedReferences(
        GameObject sourceRoot,
        GameObject targetRoot,
        BoneMapper boneMapper,
        Dictionary<UnityEngine.Object, UnityEngine.Object> refMap,
        ref int remappedCount,
        List<string> unresolvedWarnings)
    {
        Component[] allTargetComponents = targetRoot.GetComponentsInChildren<Component>(true);
        foreach (Component targetComp in allTargetComponents)
        {
            if (targetComp == null) continue;

            var so = new SerializedObject(targetComp);
            SerializedProperty prop = so.GetIterator();
            bool modified = false;

            bool enterChildren = true;
            while (prop.Next(enterChildren))
            {
                enterChildren = true;

                if (prop.propertyType != SerializedPropertyType.ObjectReference)
                    continue;

                // Skip Unity's internal script/gameObject/prefab references
                if (prop.name == "m_Script" ||
                    prop.name == "m_GameObject" ||
                    prop.name == "m_PrefabInstance" ||
                    prop.name == "m_PrefabAsset" ||
                    prop.name == "m_CorrespondingSourceObject" ||
                    prop.name == "m_Father")
                {
                    continue;
                }

                UnityEngine.Object refVal = prop.objectReferenceValue;
                if (refVal == null)
                    continue;

                if (!IsInsideHierarchy(refVal, sourceRoot.transform))
                    continue;

                UnityEngine.Object mapped = ResolveReference(refVal, boneMapper, refMap);
                if (mapped != null)
                {
                    prop.objectReferenceValue = mapped;
                    modified = true;
                    remappedCount++;
                }
                else
                {
                    unresolvedWarnings.Add(
                        $"Unresolved reference on {targetComp.gameObject.name}.{targetComp.GetType().Name}.{prop.propertyPath} -> '{refVal.name}' ({refVal.GetType().Name})");
                }
            }

            if (modified)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }

    private static bool IsInsideHierarchy(UnityEngine.Object obj, Transform root)
    {
        if (obj is GameObject go)
            return go.transform == root || go.transform.IsChildOf(root);

        if (obj is Component comp && comp != null)
            return comp.transform == root || comp.transform.IsChildOf(root);

        return false;
    }

    private static UnityEngine.Object ResolveReference(
        UnityEngine.Object srcObj,
        BoneMapper boneMapper,
        Dictionary<UnityEngine.Object, UnityEngine.Object> refMap)
    {
        if (refMap.TryGetValue(srcObj, out UnityEngine.Object direct))
            return direct;

        if (srcObj is Transform srcTransform)
            return boneMapper.MapTransform(srcTransform);

        if (srcObj is GameObject srcGo)
        {
            Transform mappedT = boneMapper.MapTransform(srcGo.transform);
            return mappedT != null ? mappedT.gameObject : null;
        }

        if (srcObj is Component srcComp)
        {
            Transform mappedT = boneMapper.MapTransform(srcComp.transform);
            if (mappedT != null)
            {
                return mappedT.GetComponent(srcComp.GetType());
            }
        }

        return null;
    }

    private static void AssignDistinctNetworkObjectSortKey(GameObject targetRoot, string prefabName)
    {
        foreach (Component comp in targetRoot.GetComponents<Component>())
        {
            if (comp == null) continue;
            if (comp.GetType().FullName == "Fusion.NetworkObject")
            {
                var so = new SerializedObject(comp);
                SerializedProperty sortKeyProp = so.FindProperty("SortKey");
                if (sortKeyProp != null && sortKeyProp.propertyType == SerializedPropertyType.Integer)
                {
                    // Safe positive int distinct from Greek9's SortKey
                    int newKey = ($"{prefabName}_PrefabFinal").GetHashCode() & 0x7FFFFFFF;
                    if (newKey == 0) newKey = 1092967992;
                    sortKeyProp.intValue = newKey;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
                break;
            }
        }
    }

    private sealed class BoneMapper
    {
        private readonly Transform _sourceRoot;
        private readonly Transform _targetRoot;
        private readonly Dictionary<string, Transform> _targetByPath = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Transform> _targetByName = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Transform> _targetByNormalizedName = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<Transform, HumanBodyBones> _sourceHumanBones = new Dictionary<Transform, HumanBodyBones>();
        private readonly Dictionary<HumanBodyBones, Transform> _targetHumanBones = new Dictionary<HumanBodyBones, Transform>();

        public BoneMapper(GameObject sourceRoot, GameObject targetRoot)
        {
            _sourceRoot = sourceRoot.transform;
            _targetRoot = targetRoot.transform;

            IndexTransforms(_targetRoot, string.Empty);

            Animator srcAnim = sourceRoot.GetComponent<Animator>();
            Animator dstAnim = targetRoot.GetComponent<Animator>();

            if (srcAnim != null && srcAnim.isHuman && dstAnim != null && dstAnim.isHuman)
            {
                foreach (HumanBodyBones bone in Enum.GetValues(typeof(HumanBodyBones)))
                {
                    if (bone == HumanBodyBones.LastBone) continue;

                    Transform sBone = srcAnim.GetBoneTransform(bone);
                    Transform dBone = dstAnim.GetBoneTransform(bone);
                    if (sBone != null && !_sourceHumanBones.ContainsKey(sBone))
                    {
                        _sourceHumanBones[sBone] = bone;
                    }
                    if (dBone != null && !_targetHumanBones.ContainsKey(bone))
                    {
                        _targetHumanBones[bone] = dBone;
                    }
                }
            }
        }

        private void IndexTransforms(Transform current, string parentPath)
        {
            string relPath = current == _targetRoot
                ? string.Empty
                : (string.IsNullOrEmpty(parentPath) ? current.name : $"{parentPath}/{current.name}");

            if (!_targetByPath.ContainsKey(relPath))
                _targetByPath[relPath] = current;

            if (!_targetByName.ContainsKey(current.name))
                _targetByName[current.name] = current;

            string norm = NormalizeBoneName(current.name);
            if (!_targetByNormalizedName.ContainsKey(norm))
                _targetByNormalizedName[norm] = current;

            for (int i = 0; i < current.childCount; i++)
            {
                IndexTransforms(current.GetChild(i), relPath);
            }
        }

        public Transform MapTransform(Transform srcTransform)
        {
            if (srcTransform == null)
                return null;

            if (srcTransform == _sourceRoot)
                return _targetRoot;

            // 1. Exact relative path match
            string relPath = GetRelativePath(srcTransform, _sourceRoot);
            if (_targetByPath.TryGetValue(relPath, out Transform byPath))
                return byPath;

            // 2. Humanoid Avatar bone match (handles renamed rigs cleanly)
            if (_sourceHumanBones.TryGetValue(srcTransform, out HumanBodyBones humanBone) &&
                _targetHumanBones.TryGetValue(humanBone, out Transform byHumanBone))
            {
                return byHumanBone;
            }

            // 3. Exact name match
            if (_targetByName.TryGetValue(srcTransform.name, out Transform byName))
                return byName;

            // 4. Normalized name match (strips mixamorig: etc.)
            string norm = NormalizeBoneName(srcTransform.name);
            if (_targetByNormalizedName.TryGetValue(norm, out Transform byNorm))
                return byNorm;

            return null;
        }

        private static string GetRelativePath(Transform target, Transform root)
        {
            var stack = new Stack<string>();
            Transform current = target;
            while (current != null && current != root)
            {
                stack.Push(current.name);
                current = current.parent;
            }
            return string.Join("/", stack);
        }

        private static string NormalizeBoneName(string name)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;
            int colonIndex = name.LastIndexOf(':');
            if (colonIndex >= 0 && colonIndex + 1 < name.Length)
            {
                name = name.Substring(colonIndex + 1);
            }
            return name.Replace(" ", string.Empty).Replace("_", string.Empty).Replace(".", string.Empty);
        }
    }
}
