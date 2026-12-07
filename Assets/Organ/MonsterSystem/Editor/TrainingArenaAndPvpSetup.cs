#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Fusion;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Standalone Editor Setup for the Town Training Arena (2D_South_Training_Arena_And_Tavern) &amp; Blink DummyTarget Prefab.
/// Completely independent from FiveBossesWorldBuilder -> NEVER touches or overwrites user's manual Boss / NavMesh edits!
/// </summary>
public static class TrainingArenaAndPvpSetup
{
    private const string DummySourcePrefabPath = "Assets/Blink/Art/NPCs/Stylized/DummyTarget/DummyTarget.prefab";
    private const string OutputDummyPrefabPath = "Assets/Organ/MonsterSystem/Prefabs/Monsters/Enemy_TrainingDummy.prefab";
    private const string DevKulpatScenePath = "Assets/Scenes/MMORPG_WorldMap.unity";
    private const string LegacyDevKulpatScenePath = "Assets/Scenes/Dev_Kulpat.unity";
    private const string AuditPath = "Assets/Organ/MonsterSystem/TrainingArenaAuditReport.txt";
    private const string Stamp = "TrainingArena-SceneDummyTarget-PvP-v2";

    private static bool _autoScheduled;

    [InitializeOnLoadMethod]
    private static void AutoSetupOnce()
    {
        if (_autoScheduled) return;
        _autoScheduled = true;
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            bool done = File.Exists(AuditPath) && File.ReadAllText(AuditPath).Contains(Stamp);
            if (!done)
                BuildTrainingDummyAndPlaceInTownArena();
        };
    }

    [MenuItem("Tools/ระบบมอนสเตอร์ (Monster System)/9. สร้างหุ่นซ้อมดาเมจ (Blink DummyTarget) & วางในลานฝึกในเมือง")]
    public static void BuildTrainingDummyAndPlaceInTownArena()
    {
        var log = new StringBuilder();
        log.AppendLine($"=== TRAINING ARENA & BLINK DUMMY SETUP ({Stamp}) ===");

        // 1. Open Dev_Kulpat.unity first so we can clone the user's exact scene 'DummyTarget' object!
        Scene prevScene = SceneManager.GetActiveScene();
        string prevPath = prevScene.IsValid() ? prevScene.path : "";
        bool openedTemp = false;

        string targetScenePath = File.Exists(DevKulpatScenePath) ? DevKulpatScenePath : LegacyDevKulpatScenePath;
        if (!prevPath.Equals(targetScenePath, StringComparison.OrdinalIgnoreCase))
        {
            if (!File.Exists(targetScenePath)) return;
            if (!string.IsNullOrEmpty(prevPath) && prevScene.isDirty)
                EditorSceneManager.SaveScene(prevScene);
            EditorSceneManager.OpenScene(targetScenePath, OpenSceneMode.Single);
            openedTemp = true;
        }

        try
        {
            Physics.SyncTransforms();

            // 2. Build networked Enemy_TrainingDummy.prefab directly from the user's scene 'DummyTarget' (fallback to Blink prefab)
            GameObject sceneDummy = GameObject.Find("DummyTarget");
            EnemyNPC dummyPrefab = BuildTrainingDummyPrefab(sceneDummy, log);
            if (dummyPrefab == null)
            {
                Debug.LogError("[TrainingArenaSetup] Failed to build Enemy_TrainingDummy.prefab!");
                return;
            }

            // Cleanly remove the original standalone scene DummyTarget now that it's cloned into Enemy_TrainingDummy.prefab & spawned in the arena
            if (sceneDummy != null)
            {
                UnityEngine.Object.DestroyImmediate(sceneDummy);
                log.AppendLine("[PASS] Promoted user's scene 'DummyTarget' into Enemy_TrainingDummy.prefab and removed standalone scene copy.");
            }

            // 3. Wire Town_TrainingArenaZone with the updated Enemy_TrainingDummy.prefab
            PlaceTrainingArenaInTown(dummyPrefab, log);

            Scene active = SceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(active);
            EditorSceneManager.SaveScene(active);
        }
        finally
        {
            if (openedTemp && !string.IsNullOrEmpty(prevPath) && File.Exists(prevPath))
                EditorSceneManager.OpenScene(prevPath, OpenSceneMode.Single);
        }

        // 3. Rebuild Fusion Prefab Table so Enemy_TrainingDummy.prefab is registered cleanly!
        try { EditorApplication.ExecuteMenuItem("Tools/Fusion/Rebuild Prefab Table"); }
        catch (Exception ex) { Debug.LogWarning($"[TrainingArenaSetup] Rebuild Prefab Table warning: {ex.Message}"); }

        File.WriteAllText(AuditPath, log.ToString(), new UTF8Encoding(false));
        AssetDatabase.ImportAsset(AuditPath, ImportAssetOptions.ForceUpdate);
        Debug.Log(log.ToString());
    }

    private static EnemyNPC BuildTrainingDummyPrefab(GameObject sceneDummyTemplate, StringBuilder log)
    {
        GameObject src = sceneDummyTemplate != null
            ? sceneDummyTemplate
            : AssetDatabase.LoadAssetAtPath<GameObject>(DummySourcePrefabPath);
        if (src == null)
        {
            log.AppendLine($"[FAIL] Missing DummyTarget source (scene & '{DummySourcePrefabPath}')");
            return null;
        }

        bool usedSceneDummy = sceneDummyTemplate != null;
        GameObject root = new GameObject("Enemy_TrainingDummy");
        try
        {
            var netObj = root.AddComponent<NetworkObject>();

            // Clone the user's exact DummyTarget as VisualRoot (preserving their exact scale, materials, and children!)
            GameObject visual = usedSceneDummy
                ? UnityEngine.Object.Instantiate(sceneDummyTemplate, root.transform)
                : (GameObject)PrefabUtility.InstantiatePrefab(src, root.transform);
            visual.name = "VisualRoot";
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            if (!usedSceneDummy)
                visual.transform.localScale = Vector3.one;
            else
                visual.transform.localScale = sceneDummyTemplate.transform.lossyScale;

            // Transfer any Collider configured on user's scene DummyTarget cleanly onto the root (so EnemyNPC.BodyCollider uses it!)
            Collider rootCol = null;
            SphereCollider srcSphere = visual.GetComponent<SphereCollider>();
            CapsuleCollider srcCap = visual.GetComponent<CapsuleCollider>();
            if (srcSphere != null)
            {
                var copySphere = root.AddComponent<SphereCollider>();
                float maxS = Mathf.Max(visual.transform.localScale.x, visual.transform.localScale.y, visual.transform.localScale.z);
                copySphere.radius = Mathf.Clamp(srcSphere.radius * maxS, 0.45f, 1.8f);
                copySphere.center = Vector3.Scale(srcSphere.center, visual.transform.localScale);
                copySphere.isTrigger = false;
                rootCol = copySphere;
                UnityEngine.Object.DestroyImmediate(srcSphere);
            }
            else if (srcCap != null)
            {
                var copyCap = root.AddComponent<CapsuleCollider>();
                float maxS = Mathf.Max(visual.transform.localScale.x, visual.transform.localScale.z);
                copyCap.radius = Mathf.Clamp(srcCap.radius * maxS, 0.40f, 1.5f);
                copyCap.height = Mathf.Clamp(srcCap.height * visual.transform.localScale.y, 1.2f, 3.5f);
                copyCap.center = Vector3.Scale(srcCap.center, visual.transform.localScale);
                copyCap.isTrigger = false;
                rootCol = copyCap;
                UnityEngine.Object.DestroyImmediate(srcCap);
            }

            // Strip any duplicate NetworkObject/EnemyNPC/Colliders from VisualRoot children so root owns physics & networking cleanly
            foreach (var extraCol in visual.GetComponentsInChildren<Collider>(true))
                UnityEngine.Object.DestroyImmediate(extraCol);
            foreach (var extraNet in visual.GetComponentsInChildren<NetworkObject>(true))
                UnityEngine.Object.DestroyImmediate(extraNet);
            foreach (var extraNpc in visual.GetComponentsInChildren<EnemyNPC>(true))
                UnityEngine.Object.DestroyImmediate(extraNpc);

            // Compute exact visual bounds & ground bottom cleanly at Y = 0
            Renderer[] rends = visual.GetComponentsInChildren<Renderer>(true);
            float visualHeight = 1.85f;
            if (rends.Length > 0)
            {
                Bounds b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                if (!usedSceneDummy)
                {
                    float curH = Mathf.Max(0.2f, b.size.y);
                    visual.transform.localScale = Vector3.one * (1.85f / curH);
                    b = rends[0].bounds;
                    for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                }
                float yLift = -b.min.y;
                visual.transform.localPosition = new Vector3(0f, yLift, 0f);
                visualHeight = Mathf.Max(1.0f, b.size.y);

                // Adjust root collider center so it matches the grounded visual!
                if (rootCol is SphereCollider sc)
                    sc.center = new Vector3(0f, visualHeight * 0.52f, 0f);
                else if (rootCol is CapsuleCollider cc)
                    cc.center = new Vector3(0f, visualHeight * 0.50f, 0f);
            }

            if (rootCol == null)
            {
                var cap = root.AddComponent<CapsuleCollider>();
                cap.center = new Vector3(0f, visualHeight * 0.5f, 0f);
                cap.radius = 0.58f;
                cap.height = visualHeight;
            }

            // LockPoint at chest height for smooth TargetLock & Mage Soft-Aim
            var lockPt = new GameObject("LockPoint");
            lockPt.transform.SetParent(root.transform, false);
            lockPt.transform.localPosition = new Vector3(0f, visualHeight * 0.62f, 0f);

            var dummyNpc = root.AddComponent<TrainingDummyNPC>();
            var so = new SerializedObject(dummyNpc);
            var vpProp = so.FindProperty("visualPivot");
            if (vpProp != null) vpProp.objectReferenceValue = visual.transform;
            var lpProp = so.FindProperty("lockPoint");
            if (lpProp != null) lpProp.objectReferenceValue = lockPt.transform;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, OutputDummyPrefabPath);
            log.AppendLine($"[PASS] Built '{OutputDummyPrefabPath}' from {(usedSceneDummy ? "User Scene 'DummyTarget'" : "Blink DummyTarget.prefab")} (Height={visualHeight:0.00}m, NetworkObject + TrainingDummyNPC).");
            return AssetDatabase.LoadAssetAtPath<EnemyNPC>(OutputDummyPrefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static void PlaceTrainingArenaInTown(EnemyNPC dummyPrefab, StringBuilder log)
    {
        GameObject worldRoot = GameObject.Find("MMORPG_Map_V4_Final") ?? GameObject.Find("FinalTestv1");
        Transform arenaRoot = worldRoot != null
            ? (FindChildRecursive(worldRoot.transform, "2D_South_Training_Arena_And_Tavern")
               ?? FindChildRecursive(worldRoot.transform, "2D_South_Training_Arena_And_Tavern_01"))
            : null;

        // 1. Find old straw dummy positions & hide/remove old placeholder dummies cleanly!
        var detectedDummyPositions = new List<Vector3>();
        int hiddenOldDummies = 0;

        if (arenaRoot != null)
        {
            // Check child objects first (if dummies are separate child transforms)
            Transform[] children = arenaRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < children.Length; i++)
            {
                Transform ch = children[i];
                if (ch == null || ch == arenaRoot) continue;
                if (ch.name.IndexOf("Dummy", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    detectedDummyPositions.Add(ch.position);
                    ch.gameObject.SetActive(false);
                    EditorUtility.SetDirty(ch.gameObject);
                    hiddenOldDummies++;
                }
            }

            // If old dummies are baked into sub-meshes of a combined mesh using 'Dummy_Straw' material, locate their exact clusters & hide that sub-mesh cleanly!
            MeshFilter[] mfs = arenaRoot.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < mfs.Length; i++)
            {
                MeshFilter mf = mfs[i];
                MeshRenderer mr = mf != null ? mf.GetComponent<MeshRenderer>() : null;
                if (mf == null || mr == null || mf.sharedMesh == null) continue;
                Material[] mats = mr.sharedMaterials;
                bool hasStrawDummyMat = false;
                int strawSubMeshIdx = -1;
                for (int m = 0; m < mats.Length; m++)
                {
                    if (mats[m] != null && mats[m].name.IndexOf("Dummy", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        hasStrawDummyMat = true;
                        strawSubMeshIdx = m;
                        break;
                    }
                }
                if (!hasStrawDummyMat) continue;

                // Extract cluster centers of the baked straw dummy submesh so our Blink dummies stand in the EXACT 5 spots!
                if (detectedDummyPositions.Count == 0 && strawSubMeshIdx >= 0 && strawSubMeshIdx < mf.sharedMesh.subMeshCount)
                {
                    ExtractBakedDummyClusters(mf.sharedMesh, strawSubMeshIdx, mf.transform, detectedDummyPositions);
                }

                // Make the old baked straw-dummy submesh invisible (transparent zero-alpha clone) without destroying the stone ring wall/floor!
                Shader urpUnlit = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
                string invisMatPath = "Assets/Organ/MonsterSystem/Materials/Mat_HiddenOldDummy.mat";
                Material invisMat = AssetDatabase.LoadAssetAtPath<Material>(invisMatPath);
                if (invisMat == null && urpUnlit != null)
                {
                    invisMat = new Material(urpUnlit);
                    invisMat.color = new Color(0f, 0f, 0f, 0f);
                    AssetDatabase.CreateAsset(invisMat, invisMatPath);
                }
                if (invisMat != null)
                {
                    bool changed = false;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        if (mats[m] != null && mats[m].name.IndexOf("Dummy", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            mats[m] = invisMat;
                            changed = true;
                            hiddenOldDummies++;
                        }
                    }
                    if (changed)
                    {
                        mr.sharedMaterials = mats;
                        EditorUtility.SetDirty(mr);
                    }
                }
            }
        }

        // Also hide any stray loose old DummyTarget objects the user tested earlier near the arena
        // (only leave our clean TrainingArenaZone spawner in charge!)

        // 2. Compute Training Ring Center & Radius from detected dummy positions (or landmark bounds)
        Vector3 ringCenter;
        float ringRadius = 15.5f;
        if (detectedDummyPositions.Count >= 3)
        {
            Vector3 sum = Vector3.zero;
            for (int i = 0; i < detectedDummyPositions.Count; i++) sum += detectedDummyPositions[i];
            ringCenter = sum / detectedDummyPositions.Count;
            float maxDist = 0f;
            for (int i = 0; i < detectedDummyPositions.Count; i++)
            {
                float d = Vector2.Distance(new Vector2(ringCenter.x, ringCenter.z), new Vector2(detectedDummyPositions[i].x, detectedDummyPositions[i].z));
                if (d > maxDist) maxDist = d;
            }
            ringRadius = Mathf.Clamp(maxDist + 6.5f, 12.5f, 22.0f);
        }
        else if (arenaRoot != null)
        {
            Renderer[] rends = arenaRoot.GetComponentsInChildren<Renderer>(true);
            Bounds b = rends.Length > 0 ? rends[0].bounds : new Bounds(arenaRoot.position, Vector3.one * 20f);
            for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
            ringCenter = b.center;
            ringRadius = 15.0f;
        }
        else
        {
            ringCenter = new Vector3(0f, 0f, -95f);
        }

        // Ground ring center accurately onto the sand floor
        if (Physics.Raycast(new Vector3(ringCenter.x, ringCenter.y + 18f, ringCenter.z), Vector3.down, out RaycastHit hit, 40f, ~0, QueryTriggerInteraction.Ignore))
            ringCenter = hit.point;

        // Build canonical 5 dummy positions (use exact detected old dummy positions if found, else 5-point ring layout matching รูป 3!)
        Vector3[] finalDummyPoints;
        if (detectedDummyPositions.Count >= 3 && detectedDummyPositions.Count <= 8)
        {
            finalDummyPoints = new Vector3[detectedDummyPositions.Count];
            for (int i = 0; i < detectedDummyPositions.Count; i++)
            {
                Vector3 p = detectedDummyPositions[i];
                if (Physics.Raycast(new Vector3(p.x, ringCenter.y + 12f, p.z), Vector3.down, out RaycastHit dh, 25f, ~0, QueryTriggerInteraction.Ignore))
                    p = dh.point;
                else
                    p.y = ringCenter.y;
                finalDummyPoints[i] = p;
            }
        }
        else
        {
            finalDummyPoints = new[]
            {
                ringCenter,
                ringCenter + new Vector3(-5.0f, 0f,  4.5f),
                ringCenter + new Vector3( 5.0f, 0f,  4.5f),
                ringCenter + new Vector3(-4.5f, 0f, -4.5f),
                ringCenter + new Vector3( 4.5f, 0f, -4.5f)
            };
        }

        // 3. Place/Update Town_TrainingArenaZone cleanly inside MonsterSystem_Manager (or scene root)
        GameObject zoneGo = GameObject.Find("Town_TrainingArenaZone");
        if (zoneGo == null)
        {
            zoneGo = new GameObject("Town_TrainingArenaZone");
            MonsterSystemManager mgr = UnityEngine.Object.FindAnyObjectByType<MonsterSystemManager>(FindObjectsInactive.Include);
            if (mgr != null) zoneGo.transform.SetParent(mgr.transform, worldPositionStays: true);
        }
        zoneGo.transform.position = ringCenter;
        zoneGo.transform.rotation = Quaternion.identity;

        TrainingArenaZone zone = zoneGo.GetComponent<TrainingArenaZone>();
        if (zone == null) zone = zoneGo.AddComponent<TrainingArenaZone>();
        zone.Configure(ringRadius, dummyPrefab, finalDummyPoints);
        EditorUtility.SetDirty(zone);

        log.AppendLine($"[PASS] Town_TrainingArenaZone placed at {ringCenter} (Radius={ringRadius:0.0}m) | Hidden Old Dummies={hiddenOldDummies} | Spawn Slots={finalDummyPoints.Length}");
    }

    private static void ExtractBakedDummyClusters(Mesh mesh, int subMeshIdx, Transform tr, List<Vector3> outCenters)
    {
        try
        {
            int[] tris = mesh.GetTriangles(subMeshIdx);
            Vector3[] verts = mesh.vertices;
            var clusters = new List<(Vector3 sum, int count)>();
            for (int i = 0; i < tris.Length; i += 3)
            {
                Vector3 wp = tr.TransformPoint(verts[tris[i]]);
                bool merged = false;
                for (int c = 0; c < clusters.Count; c++)
                {
                    Vector3 avg = clusters[c].sum / clusters[c].count;
                    if (Vector2.Distance(new Vector2(avg.x, avg.z), new Vector2(wp.x, wp.z)) < 2.2f)
                    {
                        clusters[c] = (clusters[c].sum + wp, clusters[c].count + 1);
                        merged = true;
                        break;
                    }
                }
                if (!merged) clusters.Add((wp, 1));
            }
            for (int c = 0; c < clusters.Count; c++)
                outCenters.Add(clusters[c].sum / Mathf.Max(1, clusters[c].count));
        }
        catch { /* Non-readable mesh fallback uses clean 5-point layout */ }
    }

    private static Transform FindChildRecursive(Transform root, string targetName)
    {
        if (root == null) return null;
        if (root.name.Equals(targetName, StringComparison.OrdinalIgnoreCase)) return root;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform hit = FindChildRecursive(root.GetChild(i), targetName);
            if (hit != null) return hit;
        }
        return null;
    }
}
#endif
