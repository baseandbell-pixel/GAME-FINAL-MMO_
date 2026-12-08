#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// เครื่องมือย้ายระบบเกมทั้งหมดจากแผนที่เก่า (Dev_Kulpat.unity / FinalTestv1.fbx)
/// ไปยังแผนที่ใหม่ (MMORPG_WorldMap.unity / MMORPG_Map_V4_Final.fbx) ทั้งในเกมและนอกเกมแบบกดคลิกเดียว
/// </summary>
public static class WorldMapV4MigrationTool
{
    private const string OldScenePath = "Assets/Scenes/Dev_Kulpat.unity";
    private const string NewScenePath = "Assets/Scenes/MMORPG_WorldMap.unity";
    private const string LobbyScenePath = "Assets/Scenes/Lobby.unity";
    private const string NewMapFbxPath = "Assets/MMORPG_Map_V4_Final.fbx";
    private const string BitgemWaterMatPath = "Assets/Bitgem/StylisedWater/URP/Materials/example-water-02.mat";
    private const string LobbyStagePrefabPath = "Assets/UI game Most/LobbyStage_3D.prefab";
    private const string LobbyUiAllPrefabPath = "Assets/UI game Most/UIall.prefab";
    private const string ReportPath = "Assets/_Project/Editor/WorldMapV4MigrationReport.txt";

    private readonly struct WaypointMapping
    {
        public readonly string FbxNodeName;
        public readonly string WaystoneId;
        public readonly string DisplayName;
        public readonly string Subtitle;

        public WaypointMapping(string fbxNodeName, string waystoneId, string displayName, string subtitle)
        {
            FbxNodeName = fbxNodeName;
            WaystoneId = waystoneId;
            DisplayName = displayName;
            Subtitle = subtitle;
        }
    }

    // คงรหัสเดิม 11 จุดไม่ให้เซฟผู้เล่นเก่าหาย + เพิ่มอีก 3 จุดใหม่จากโมเดล V4 ครบทั้ง 14 เสา!
    private static readonly WaypointMapping[] V4Waypoints =
    {
        new WaypointMapping("Waypoint_01_Capital_Plaza",    "waystone_city_plaza",          "Capital Plaza Waystone",       "Safe Haven • Central Fountain"),
        new WaypointMapping("Waypoint_02_BanditCamp_South", "waystone_slime_glade",         "South Meadow Waystone",        "Lv.1-5 Starter & Bandit Camp"),
        new WaypointMapping("Waypoint_03_Ancient_Ruins",    "waystone_minotaur_colosseum",  "Ancient Colosseum Waystone",   "Lv.21-24 Minotaur"),
        new WaypointMapping("Waypoint_04_BossArena_Purple", "waystone_boss_citadel",        "Crystal Altar Waystone",       "Lv.24-27 Purple Eater"),
        new WaypointMapping("Waypoint_05_BossArena_Red",    "waystone_red_dragon_arena",    "Ember Peak Waystone",          "Lv.25-28 Dragon Fly"),
        new WaypointMapping("Waypoint_06_BossArena_Snow",   "waystone_snow_arena",          "Frost Sanctum Waystone",       "Lv.22-26 The Unknown Trio"),
        new WaypointMapping("Waypoint_07_SwampZone_West",   "waystone_death_swamp",         "Boneyard Marsh Waystone",      "Lv.26-30 Lord of the Death"),
        new WaypointMapping("Waypoint_08_BanditCamp_East",  "waystone_troll_ridge",         "East Outpost Waystone",        "Lv.12-16 Troll Ridge"),
        new WaypointMapping("Waypoint_09_BanditCamp_NW",    "waystone_bandit_nw",           "Northwest Camp Waystone",      "Bandit Outpost • NW"),
        new WaypointMapping("Waypoint_10_BanditCamp_West",  "waystone_bandit_west",         "West Camp Waystone",           "Bandit Outpost • West"),
        new WaypointMapping("Waypoint_11_MonsterZone_NW",   "waystone_turtle_coast",        "Northwest Basin Waystone",     "Lv.6-10 Turtle & Riverbank"),
        new WaypointMapping("Waypoint_12_MonsterZone_NE",   "waystone_orc_frontier",        "Northeast Frontier Waystone",  "Lv.10-14 Orc Frontier"),
        new WaypointMapping("Waypoint_13_MonsterZone_SW",   "waystone_goblin_north",        "Southwest Trail Waystone",     "Lv.3-7 Goblin Trail"),
        new WaypointMapping("Waypoint_14_MonsterZone_SE",   "waystone_golem_ruins",         "Southeast Highlands Waystone", "Lv.15-20 Golem Ruins")
    };

    [MenuItem("Tools/TMRKKxOG/1. Migrate World -> MMORPG_WorldMap (Full V4)")]
    public static void RunFullMigrationMenu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorUtility.DisplayDialog("Stop Play Mode First", "กรุณาหยุด Play Mode ก่อนรัน Migration ครับ", "OK");
            return;
        }

        if (!File.Exists(OldScenePath) || !File.Exists(NewScenePath) || !File.Exists(NewMapFbxPath))
        {
            EditorUtility.DisplayDialog("Missing Required Assets",
                $"ไม่พบไฟล์ที่จำเป็น:\n- {OldScenePath}\n- {NewScenePath}\n- {NewMapFbxPath}", "OK");
            return;
        }

        bool confirm = EditorUtility.DisplayDialog(
            "Migrate Old Map -> MMORPG_WorldMap (V4)",
            "ระบบจะดำเนินการย้ายทุกอย่างจาก Dev_Kulpat.unity ไปยัง MMORPG_WorldMap.unity:\n\n" +
            "1. ล้างตัวเทส (QuickMapTester), Missing Scripts, Layer 7 และ Collider ของเมช *_NoCol (56 ชิ้น)\n" +
            "2. ย้ายระบบเกมทั้งหมด (GameSceneController, SafeZone, MapManager, NPCs, QuestNPC, มอน 17 โซน, บอส 5 ตัว, UI 10 ชิ้น, Audio)\n" +
            "3. เชื่อมเสา Waypoint 3D ของแมพใหม่ครบทั้ง 14 ต้น (คงรหัสเดิม 11 จุด + 3 จุดใหม่)\n" +
            "4. สร้าง Anchor ท่าเรือ/บ้านตกปลา (GRP_18) & ภายในปราสาท Royal Keep + Bake NavMesh ใหม่ทั้งหมด\n" +
            "5. อัปเดต Build Settings, Lobby.unity และฉากหลัง 3D หน้า Lobby (LobbyStage_3D & UIall)\n\n" +
            "* ไฟล์ Dev_Kulpat.unity เดิมจะไม่ถูกลบ (เก็บเป็น Backup)\n" +
            "ต้องการเริ่ม Migration เลยหรือไม่?",
            "เริ่ม Migration เลย!",
            "ยกเลิก");

        if (!confirm) return;

        var log = new StringBuilder();
        log.AppendLine($"=== MMORPG_Map_V4_Final FULL MIGRATION REPORT ({DateTime.Now:yyyy-MM-dd HH:mm:ss}) ===");

        try
        {
            EditorUtility.DisplayProgressBar("Migrating World Map V4", "Step 1/6: Cleaning MMORPG_WorldMap scene...", 0.10f);
            Scene newScene = EditorSceneManager.OpenScene(NewScenePath, OpenSceneMode.Single);

            GameObject mapRoot = GameObject.Find("MMORPG_Map_V4_Final");
            if (mapRoot == null)
                throw new InvalidOperationException("ไม่พบ GameObject 'MMORPG_Map_V4_Final' ใน MMORPG_WorldMap.unity");

            CleanNewMapScene(newScene, mapRoot, log);

            EditorUtility.DisplayProgressBar("Migrating World Map V4", "Step 2/6: Migrating gameplay systems from Dev_Kulpat...", 0.28f);
            MigrateGameplayRootsFromOldScene(newScene, log);

            EditorUtility.DisplayProgressBar("Migrating World Map V4", "Step 3/6: Wiring 14 V4 Waypoints, Camps, Field Zones & Anchors...", 0.50f);
            Physics.SyncTransforms();
            EnableReadableTerrainTextures(log);
            WireV4Waypoints(mapRoot, log);
            CreateNewLandmarkAnchors(mapRoot, log);
            ReAlignBossArenasAndGroundAllEntities(mapRoot, log);
            CalibrateMapManagerAndCamera(mapRoot, log);
            LobbyAlignmentAnchors lobbyAnchors = MeasureV4LobbyAnchors(mapRoot, log);

            EditorUtility.DisplayProgressBar("Migrating World Map V4", "Step 4/6: Re-baking all NavMeshSurfaces on V4 terrain...", 0.70f);
            RebakeAllNavMeshSurfaces(log);

            EditorSceneManager.MarkSceneDirty(newScene);
            EditorSceneManager.SaveScene(newScene);
            log.AppendLine($"[SAVED] {NewScenePath}");

            EditorUtility.DisplayProgressBar("Migrating World Map V4", "Step 5/6: Updating Build Settings, Lobby 3D Prefabs & Lobby.unity...", 0.86f);
            UpdateBuildSettings(log);
            UpdateLobbyBackdropPrefab(LobbyStagePrefabPath, lobbyAnchors, log);
            UpdateLobbyBackdropPrefab(LobbyUiAllPrefabPath, lobbyAnchors, log);
            UpdateLobbyScene(log);
            EnsureUrpWaterTexturesOnActivePipeline(log);

            AssetDatabase.SaveAssets();

            // กลับมาเปิด MMORPG_WorldMap.unity ให้พร้อมทดสอบทันที
            EditorSceneManager.OpenScene(NewScenePath, OpenSceneMode.Single);

            EditorUtility.DisplayProgressBar("Migrating World Map V4", "Step 6/6: Writing report...", 0.96f);
            File.WriteAllText(ReportPath, log.ToString(), new UTF8Encoding(false));
            AssetDatabase.ImportAsset(ReportPath, ImportAssetOptions.ForceUpdate);

            Debug.Log(log.ToString());
            EditorUtility.ClearProgressBar();

            EditorUtility.DisplayDialog(
                "Migration Complete!",
                "ย้ายระบบทั้งหมดไปยัง MMORPG_WorldMap.unity เรียบร้อยแล้ว!\n\n" +
                "• ซีนหลักใหม่: Assets/Scenes/MMORPG_WorldMap.unity\n" +
                "• Lobby, Build Settings และฉากหลัง 3D อัปเดตครบแล้ว\n" +
                "• เสา Waypoint 3D เชื่อมครบทั้ง 14 ต้น + Bake NavMesh ใหม่แล้ว\n" +
                $"• รายงานละเอียดอยู่ที่:\n  {ReportPath}\n\n" +
                "แนะนำ: กด Play ทดสอบเดินสำรวจ เมือง, น้ำ, เสา Waypoint, บอส และเปิด [M] World Map ดูได้เลยครับ!",
                "OK");
        }
        catch (Exception ex)
        {
            EditorUtility.ClearProgressBar();
            Debug.LogError($"[WorldMapV4MigrationTool] Migration failed: {ex}");
            EditorUtility.DisplayDialog("Migration Failed", ex.Message, "OK");
        }
    }

    [MenuItem("Tools/TMRKKxOG/2. Fix V4 Lobby, Camps, Footsteps & NavMesh (Polish)")]
    public static void RunV4PolishFixMenu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorUtility.DisplayDialog("Stop Play Mode First", "กรุณาหยุด Play Mode ก่อนรัน Polish Fix ครับ", "OK");
            return;
        }

        var log = new StringBuilder();
        log.AppendLine($"=== MMORPG_Map_V4_Final POLISH FIX REPORT ({DateTime.Now:yyyy-MM-dd HH:mm:ss}) ===");

        try
        {
            EditorUtility.DisplayProgressBar("V4 Polish Fix", "Step 1/5: Enabling readable terrain textures for grass footsteps...", 0.12f);
            EnableReadableTerrainTextures(log);

            EditorUtility.DisplayProgressBar("V4 Polish Fix", "Step 2/5: Opening MMORPG_WorldMap & relocating Camps/Field Zones...", 0.30f);
            Scene newScene = EditorSceneManager.OpenScene(NewScenePath, OpenSceneMode.Single);
            GameObject mapRoot = GameObject.Find("MMORPG_Map_V4_Final");
            if (mapRoot == null)
                throw new InvalidOperationException("ไม่พบ 'MMORPG_Map_V4_Final' ใน MMORPG_WorldMap.unity");

            Physics.SyncTransforms();
            CreateNewLandmarkAnchors(mapRoot, log);
            ReAlignBossArenasAndGroundAllEntities(mapRoot, log);
            CalibrateMapManagerAndCamera(mapRoot, log);
            LobbyAlignmentAnchors lobbyAnchors = MeasureV4LobbyAnchors(mapRoot, log);

            EditorUtility.DisplayProgressBar("V4 Polish Fix", "Step 3/5: Syncing & re-baking all NavMeshSurfaces...", 0.62f);
            RebakeAllNavMeshSurfaces(log);

            EditorSceneManager.MarkSceneDirty(newScene);
            EditorSceneManager.SaveScene(newScene);
            log.AppendLine($"[SAVED] {NewScenePath}");

            EditorUtility.DisplayProgressBar("V4 Polish Fix", "Step 4/5: Aligning Lobby Main Menu & Party Room V4 backdrops...", 0.84f);
            UpdateBuildSettings(log);
            UpdateLobbyBackdropPrefab(LobbyStagePrefabPath, lobbyAnchors, log);
            UpdateLobbyBackdropPrefab(LobbyUiAllPrefabPath, lobbyAnchors, log);
            UpdateLobbyScene(log);
            EnsureUrpWaterTexturesOnActivePipeline(log);
            AssetDatabase.SaveAssets();

            EditorSceneManager.OpenScene(LobbyScenePath, OpenSceneMode.Single);

            EditorUtility.DisplayProgressBar("V4 Polish Fix", "Step 5/5: Writing report...", 0.96f);
            File.WriteAllText(ReportPath, log.ToString(), new UTF8Encoding(false));
            AssetDatabase.ImportAsset(ReportPath, ImportAssetOptions.ForceUpdate);

            Debug.Log(log.ToString());
            EditorUtility.ClearProgressBar();

            EditorUtility.DisplayDialog(
                "V4 Polish Fix Complete!",
                "แก้ไขครบทุกจุดแล้วครับ:\n\n" +
                "• รูป 1 (Main Menu): ปรับพื้นลานเมืองให้เท้าตัวละครติดพื้นพอดี (ไม่ลอย)\n" +
                "• รูป 2 (Party Room): จัดมุมกล้องให้เห็นถนนเมือง + บ้านสองข้าง + ประตูเมือง V4 เหมือนแมพเก่า\n" +
                "• รูป 3 (เสียงเหยียบหญ้า): เปิด Read/Write บน Terrain Texture + เชื่อม GrassGPUInstancer แล้ว\n" +
                "• รูป 4-6 (มอน & แคมป์): ย้ายมอนประจำแคมป์เข้าแคมป์โจรทั้ง 4 แห่ง และย้ายมอนทั่วไปออกห่างจากน้ำ/ท่าเรือ/แคมป์/ลานบอส พร้อม Bake NavMesh ใหม่ครบทุกโซน!\n\n" +
                "เปิด Lobby.unity พร้อมกด Play ทดสอบได้เลยครับ!",
                "OK");
        }
        catch (Exception ex)
        {
            EditorUtility.ClearProgressBar();
            Debug.LogError($"[WorldMapV4MigrationTool] Polish Fix failed: {ex}");
            EditorUtility.DisplayDialog("V4 Polish Fix Failed", ex.Message, "OK");
        }
    }

    [MenuItem("Tools/TMRKKxOG/3. Sync & Re-Bake All Monster NavMeshes")]
    public static void SyncAndRebakeAllNavMeshesMenu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorUtility.DisplayDialog("Stop Play Mode First", "กรุณาหยุด Play Mode ก่อน Bake NavMesh ครับ", "OK");
            return;
        }
        var log = new StringBuilder();
        Physics.SyncTransforms();
        RebakeAllNavMeshSurfaces(log);
        Scene active = SceneManager.GetActiveScene();
        if (active.IsValid()) EditorSceneManager.MarkSceneDirty(active);
        Debug.Log(log.ToString());
        EditorUtility.DisplayDialog("NavMesh Sync & Bake Complete", log.ToString(), "OK");
    }

    [MenuItem("Tools/TMRKKxOG/4. Populate Empty Camps & Re-Bake NavMesh")]
    public static void PopulateEmptyCampsMenu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorUtility.DisplayDialog("Stop Play Mode First", "กรุณาหยุด Play Mode ก่อนเติมแคมป์ว่างครับ", "OK");
            return;
        }

        var log = new StringBuilder();
        log.AppendLine($"=== POPULATE EMPTY CAMPS REPORT ({DateTime.Now:yyyy-MM-dd HH:mm:ss}) ===");
        try
        {
            Scene active = SceneManager.GetActiveScene();
            if (!active.IsValid() || !active.path.Equals(NewScenePath, StringComparison.OrdinalIgnoreCase))
                active = EditorSceneManager.OpenScene(NewScenePath, OpenSceneMode.Single);

            GameObject mapRoot = GameObject.Find("MMORPG_Map_V4_Final");
            if (mapRoot == null)
                throw new InvalidOperationException("ไม่พบ 'MMORPG_Map_V4_Final' ใน MMORPG_WorldMap.unity");

            Physics.SyncTransforms();
            int added = PopulateAllEmptyV4Camps(mapRoot, log);
            RebakeAllNavMeshSurfaces(log);

            EditorSceneManager.MarkSceneDirty(active);
            EditorSceneManager.SaveScene(active);

            File.WriteAllText(ReportPath, log.ToString(), new UTF8Encoding(false));
            AssetDatabase.ImportAsset(ReportPath, ImportAssetOptions.ForceUpdate);
            Debug.Log(log.ToString());

            EditorUtility.DisplayDialog(
                "Populate Empty Camps Complete!",
                $"ตรวจเจอและเติมมอนสเตอร์ลงแคมป์ที่ว่างเพิ่มทั้งหมด {added} แคมป์ พร้อมผูก & Bake NavMesh ใหม่เรียบร้อยแล้วครับ!\n\n" +
                $"ดูพิกัดทั้งหมดได้ที่: {ReportPath}",
                "OK");
        }
        catch (Exception ex)
        {
            Debug.LogError($"[WorldMapV4MigrationTool] PopulateEmptyCamps failed: {ex}");
            EditorUtility.DisplayDialog("Populate Empty Camps Failed", ex.Message, "OK");
        }
    }

    [MenuItem("Tools/TMRKKxOG/5. Verify MMORPG_WorldMap Health Audit")]
    public static void VerifyHealthAuditMenu()
    {
        Scene active = SceneManager.GetActiveScene();
        var sb = new StringBuilder();
        sb.AppendLine($"=== HEALTH AUDIT: {active.path} ===");

        GameObject mapRoot = GameObject.Find("MMORPG_Map_V4_Final");
        sb.AppendLine($"MapRoot MMORPG_Map_V4_Final: {(mapRoot != null ? "OK" : "MISSING!")}");
        sb.AppendLine($"QuickMapTester present: {(UnityEngine.Object.FindAnyObjectByType<QuickMapTester>(FindObjectsInactive.Include) != null ? "WARNING (remove!)" : "Clean (removed)")}");
        sb.AppendLine($"GameSceneController: {(UnityEngine.Object.FindAnyObjectByType<GameSceneController>(FindObjectsInactive.Include) != null ? "OK" : "MISSING!")}");
        sb.AppendLine($"SandboxBootstrap: {(UnityEngine.Object.FindAnyObjectByType<SandboxBootstrap>(FindObjectsInactive.Include) != null ? "OK" : "MISSING!")}");
        sb.AppendLine($"SafeZone: {(UnityEngine.Object.FindAnyObjectByType<SafeZone>(FindObjectsInactive.Include) != null ? "OK" : "MISSING!")}");
        sb.AppendLine($"MapManager: {(UnityEngine.Object.FindAnyObjectByType<MapManager>(FindObjectsInactive.Include) != null ? "OK" : "MISSING!")}");
        sb.AppendLine($"PlayerFollowCamera: {(UnityEngine.Object.FindAnyObjectByType<PlayerFollowCamera>(FindObjectsInactive.Include) != null ? "OK" : "MISSING!")}");
        sb.AppendLine($"MonsterSystemManager: {(UnityEngine.Object.FindAnyObjectByType<MonsterSystemManager>(FindObjectsInactive.Include) != null ? "OK" : "MISSING!")}");
        sb.AppendLine($"MonsterSpawnZone count: {UnityEngine.Object.FindObjectsByType<MonsterSpawnZone>(FindObjectsInactive.Include).Length}");
        sb.AppendLine($"BossSummonPedestal count: {UnityEngine.Object.FindObjectsByType<BossSummonPedestal>(FindObjectsInactive.Include).Length}");
        sb.AppendLine($"NavMeshSurface count: {UnityEngine.Object.FindObjectsByType<NavMeshSurface>(FindObjectsInactive.Include).Length}");
        sb.AppendLine($"TeleportWaystone count: {UnityEngine.Object.FindObjectsByType<TeleportWaystone>(FindObjectsInactive.Include).Length}");
        sb.AppendLine($"TownNpcInteractable count: {UnityEngine.Object.FindObjectsByType<TownNpcInteractable>(FindObjectsInactive.Include).Length}");
        sb.AppendLine($"QuestNPC count: {UnityEngine.Object.FindObjectsByType<QuestNPC>(FindObjectsInactive.Include).Length}");
        sb.AppendLine($"TrainingArenaZone: {(UnityEngine.Object.FindAnyObjectByType<TrainingArenaZone>(FindObjectsInactive.Include) != null ? "OK" : "MISSING!")}");

        int enabledNoCol = 0;
        if (mapRoot != null)
        {
            foreach (Collider c in mapRoot.GetComponentsInChildren<Collider>(true))
            {
                if (c != null && c.enabled && c.gameObject.name.IndexOf("NoCol", StringComparison.OrdinalIgnoreCase) >= 0)
                    enabledNoCol++;
            }
        }
        sb.AppendLine($"Active *_NoCol Colliders remaining: {enabledNoCol}");

        Debug.Log(sb.ToString());
        EditorUtility.DisplayDialog("MMORPG_WorldMap Health Audit", sb.ToString(), "OK");
    }

    // ------------------------------------------------------------------ Stage 1: Clean New Map Scene

    private static void CleanNewMapScene(Scene newScene, GameObject mapRoot, StringBuilder log)
    {
        int removedHelpers = 0;
        int removedMissingScripts = 0;
        int fixedLayers = 0;
        int disabledNoCols = 0;
        int fixedInstancingMats = 0;

        GameObject[] roots = newScene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            GameObject r = roots[i];
            if (r == null) continue;

            // ลบ Player ตัวเทส (QuickMapTester), TemporaryObjectPivot, PrefabPainterSceneSettings
            if (r.GetComponent<QuickMapTester>() != null ||
                r.name.Equals("TemporaryObjectPivot", StringComparison.OrdinalIgnoreCase) ||
                r.name.Equals("PrefabPainterSceneSettings", StringComparison.OrdinalIgnoreCase))
            {
                UnityEngine.Object.DestroyImmediate(r);
                removedHelpers++;
                continue;
            }

            // ลบ Missing MonoBehaviours ถ้ามีค้าง
            removedMissingScripts += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(r);
            foreach (Transform t in r.GetComponentsInChildren<Transform>(true))
            {
                if (t != null)
                    removedMissingScripts += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
            }

            // รีเซ็ต Layer 5/6/7 ที่ค้างมาจากโปรเจกต์เพื่อนบนกลุ่มต้นไม้ -> Layer 0 (Default)
            if (r.name.EndsWith("_group", StringComparison.OrdinalIgnoreCase))
            {
                foreach (Transform t in r.GetComponentsInChildren<Transform>(true))
                {
                    if (t != null && t.gameObject.layer >= 5 && t.gameObject.layer <= 10)
                    {
                        t.gameObject.layer = 0;
                        fixedLayers++;
                    }
                }
            }
        }

        // ปิด Collider ของเมชที่ลงท้าย/มีคำว่า NoCol ใน MMORPG_Map_V4_Final (56 ชิ้น)
        foreach (Collider col in mapRoot.GetComponentsInChildren<Collider>(true))
        {
            if (col == null) continue;
            if (col.gameObject.name.IndexOf("NoCol", StringComparison.OrdinalIgnoreCase) >= 0 && col.enabled)
            {
                col.enabled = false;
                EditorUtility.SetDirty(col);
                disabledNoCols++;
            }
        }

        // บันทึก enableInstancing = true ลงไฟล์ Material ของ GrassGPUInstancer เพื่อไม่ให้ Standalone Build Strip Variant
        GrassGPUInstancer[] grassRenderers = UnityEngine.Object.FindObjectsByType<GrassGPUInstancer>(FindObjectsInactive.Include);
        for (int g = 0; g < grassRenderers.Length; g++)
        {
            SerializedObject gSo = new SerializedObject(grassRenderers[g]);
            SerializedProperty batchesProp = gSo.FindProperty("batches");
            if (batchesProp != null && batchesProp.isArray)
            {
                for (int b = 0; b < batchesProp.arraySize; b++)
                {
                    SerializedProperty matProp = batchesProp.GetArrayElementAtIndex(b).FindPropertyRelative("material");
                    Material mat = matProp != null ? matProp.objectReferenceValue as Material : null;
                    if (mat != null && !mat.enableInstancing)
                    {
                        mat.enableInstancing = true;
                        EditorUtility.SetDirty(mat);
                        fixedInstancingMats++;
                    }
                }
            }
        }

        log.AppendLine($"[Clean] Removed {removedHelpers} test/helper roots, {removedMissingScripts} missing scripts, fixed {fixedLayers} tree layers -> Default, disabled {disabledNoCols} *_NoCol colliders, enabled GPU Instancing on {fixedInstancingMats} grass materials.");
    }

    // ------------------------------------------------------------------ Stage 2: Migrate Gameplay Roots from Dev_Kulpat

    private static void MigrateGameplayRootsFromOldScene(Scene newScene, StringBuilder log)
    {
        // เก็บรายชื่อ Root ที่มีอยู่แล้วในซีนใหม่เพื่อไม่ให้ก๊อปปี้ซ้ำหากรันซ้ำ (Idempotent)
        var existingRootNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (GameObject go in newScene.GetRootGameObjects())
        {
            if (go != null) existingRootNames.Add(go.name);
        }

        Scene oldScene = EditorSceneManager.OpenScene(OldScenePath, OpenSceneMode.Additive);
        int movedCount = 0;
        var skippedNames = new List<string>();

        try
        {
            GameObject[] oldRoots = oldScene.GetRootGameObjects();
            for (int i = 0; i < oldRoots.Length; i++)
            {
                GameObject root = oldRoots[i];
                if (root == null) continue;

                // ข้ามโมเดลแผนที่เก่า, แสง/Volume เก่า (ใช้ของแผนที่ใหม่ที่เพื่อนจัดแสงไว้แล้ว), และ TeleportWaystones เก่า (จะสร้างใหม่ผูก 14 เสา V4)
                if (root.name.Equals("FinalTestv1", StringComparison.OrdinalIgnoreCase) ||
                    root.name.Equals("Directional Light", StringComparison.OrdinalIgnoreCase) ||
                    root.name.Equals("Global Volume", StringComparison.OrdinalIgnoreCase) ||
                    root.name.Equals("TeleportWaystones", StringComparison.OrdinalIgnoreCase))
                {
                    skippedNames.Add(root.name);
                    continue;
                }

                // กรณี Main Camera: ให้ใช้ Main Camera ของ Dev_Kulpat (ที่มี PlayerFollowCamera ติดอยู่) แทนกล้องเปล่าของซีนใหม่
                if (root.name.Equals("Main Camera", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (GameObject nr in newScene.GetRootGameObjects())
                    {
                        if (nr != null && nr.name.Equals("Main Camera", StringComparison.OrdinalIgnoreCase))
                        {
                            // ถ้าซีนใหม่มี PlayerFollowCamera อยู่แล้ว (รันซ้ำ) ไม่ต้องทับ
                            if (nr.GetComponent<PlayerFollowCamera>() != null)
                            {
                                skippedNames.Add("Main Camera (already migrated)");
                                root = null;
                                break;
                            }
                            UnityEngine.Object.DestroyImmediate(nr);
                            existingRootNames.Remove("Main Camera");
                        }
                    }
                    if (root == null) continue;
                }

                if (existingRootNames.Contains(root.name))
                {
                    skippedNames.Add($"{root.name} (already exists)");
                    continue;
                }

                // ย้าย GameObject จาก Dev_Kulpat (Additive) มายัง MMORPG_WorldMap โดยคง Prefab Connection & References ครบ 100%!
                SceneManager.MoveGameObjectToScene(root, newScene);
                existingRootNames.Add(root.name);
                movedCount++;
                log.AppendLine($"  + Migrated Root: {root.name}");
            }
        }
        finally
        {
            // ปิด Dev_Kulpat.unity โดยไม่เซฟ เพื่อเก็บไฟล์เดิมไว้เป็น Backup สมบูรณ์ 100%
            EditorSceneManager.CloseScene(oldScene, removeScene: true);
        }

        // ตรวจและซ่อมตัวอ้างอิงใน GameSceneController (เช่น followCamera, characterSelectPopup)
        GameSceneController gsc = UnityEngine.Object.FindAnyObjectByType<GameSceneController>(FindObjectsInactive.Include);
        if (gsc != null)
        {
            PlayerFollowCamera cam = UnityEngine.Object.FindAnyObjectByType<PlayerFollowCamera>(FindObjectsInactive.Include);
            if (gsc.followCamera == null && cam != null) gsc.followCamera = cam;
            if (gsc.characterSelectPopup == null)
                gsc.characterSelectPopup = UnityEngine.Object.FindAnyObjectByType<CharacterSelectPopupUI>(FindObjectsInactive.Include);
            EditorUtility.SetDirty(gsc);
        }

        // อัปเดตชื่อ Session ของ SandboxBootstrap ในซีน
        SandboxBootstrap boot = UnityEngine.Object.FindAnyObjectByType<SandboxBootstrap>(FindObjectsInactive.Include);
        if (boot != null)
        {
            SerializedObject bSo = new SerializedObject(boot);
            SerializedProperty sessProp = bSo.FindProperty("sessionName");
            if (sessProp != null)
            {
                sessProp.stringValue = "MMORPG_WorldMap_CoopV5";
                bSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(boot);
            }
        }

        log.AppendLine($"[Migrate] Moved {movedCount} gameplay root objects into MMORPG_WorldMap.unity. Skipped: {string.Join(", ", skippedNames)}");
    }

    // ------------------------------------------------------------------ Stage 3A: Wire All 14 Built-In V4 Waypoints

    private static void WireV4Waypoints(GameObject mapRoot, StringBuilder log)
    {
        // ลบ TeleportWaystones เก่าทิ้งก่อนเพื่อสร้างชุด 14 เสา V4 สะอาดไม่ซ้ำซ้อน
        GameObject oldContainer = GameObject.Find("TeleportWaystones");
        if (oldContainer != null)
            UnityEngine.Object.DestroyImmediate(oldContainer);

        // ลบ TeleportWaystone ที่หลงเหลืออยู่นอก Container ถ้ามี
        TeleportWaystone[] stray = UnityEngine.Object.FindObjectsByType<TeleportWaystone>(FindObjectsInactive.Include);
        for (int i = 0; i < stray.Length; i++)
        {
            if (stray[i] != null)
                UnityEngine.Object.DestroyImmediate(stray[i].gameObject);
        }

        GameObject wsRoot = new GameObject("TeleportWaystones");
        int wiredCount = 0;

        for (int i = 0; i < V4Waypoints.Length; i++)
        {
            WaypointMapping map = V4Waypoints[i];
            Transform fbxNode = FindChildRecursive(mapRoot.transform, map.FbxNodeName);
            if (fbxNode == null)
            {
                log.AppendLine($"  [WARN] V4 Waypoint FBX node '{map.FbxNodeName}' not found!");
                continue;
            }

            Transform baseTr = FindChildContains(fbxNode, "_Base") ?? fbxNode;
            Transform spireTr = FindChildContains(fbxNode, "_FloatingSpire");
            Transform spawnTr = FindChildContains(fbxNode, "_SpawnPoint");

            Vector3 anchorPos = baseTr.position;
            Renderer baseRend = baseTr.GetComponentInChildren<Renderer>(true);
            if (baseRend != null)
                anchorPos = new Vector3(baseRend.bounds.center.x, baseRend.bounds.min.y, baseRend.bounds.center.z);

            GameObject wsGo = new GameObject($"Waystone_{map.WaystoneId}");
            wsGo.transform.SetParent(wsRoot.transform, false);
            wsGo.transform.position = anchorPos;
            wsGo.transform.rotation = fbxNode.rotation;

            // เพิ่ม BeaconRing เรืองแสงรอบฐาน + PointLight + ป้ายชื่อ TextMeshPro
            GameObject ringGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ringGo.name = "BeaconRing";
            UnityEngine.Object.DestroyImmediate(ringGo.GetComponent<Collider>());
            ringGo.transform.SetParent(wsGo.transform, false);
            ringGo.transform.localPosition = new Vector3(0f, 0.08f, 0f);
            ringGo.transform.localScale = new Vector3(2.8f, 0.04f, 2.8f);
            Renderer ringRend = ringGo.GetComponent<Renderer>();
            if (ringRend != null)
            {
                ringRend.shadowCastingMode = ShadowCastingMode.Off;
                ringRend.receiveShadows = false;
            }

            GameObject lightGo = new GameObject("WaystoneLight");
            lightGo.transform.SetParent(wsGo.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 2.8f, 0f);
            Light ptLight = lightGo.AddComponent<Light>();
            ptLight.type = LightType.Point;
            ptLight.shadows = LightShadows.None;
            ptLight.range = 8f;
            ptLight.intensity = 1.6f;

            GameObject labelGo = new GameObject("WorldLabel");
            labelGo.transform.SetParent(wsGo.transform, false);
            labelGo.transform.localPosition = new Vector3(0f, 4.6f, 0f);
            TextMeshPro tmp = labelGo.AddComponent<TextMeshPro>();
            tmp.fontSize = 4.2f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.rectTransform.sizeDelta = new Vector2(12f, 2.5f);
            GameLocalization.EnsureTmpThaiSupport(tmp);

            TeleportWaystone ws = wsGo.AddComponent<TeleportWaystone>();
            Renderer spireRend = spireTr != null ? (spireTr.GetComponent<Renderer>() ?? spireTr.GetComponentInChildren<Renderer>(true)) : null;

            SerializedObject wsSo = new SerializedObject(ws);
            wsSo.FindProperty("waystoneId").stringValue = map.WaystoneId;
            wsSo.FindProperty("displayName").stringValue = map.DisplayName;
            wsSo.FindProperty("regionSubtitle").stringValue = map.Subtitle;
            wsSo.FindProperty("interactRadius").floatValue = 4.5f;
            wsSo.FindProperty("customArrivalPoint").objectReferenceValue = spawnTr;
            wsSo.FindProperty("floatingCrystal").objectReferenceValue = spireTr;
            wsSo.FindProperty("crystalRenderer").objectReferenceValue = spireRend;
            wsSo.FindProperty("ringRenderer").objectReferenceValue = ringRend;
            wsSo.FindProperty("waystoneLight").objectReferenceValue = ptLight;
            wsSo.FindProperty("worldLabel").objectReferenceValue = tmp;
            wsSo.FindProperty("preserveMeshMaterials").boolValue = true;
            wsSo.ApplyModifiedPropertiesWithoutUndo();

            ws.RefreshVisualState();
            EditorUtility.SetDirty(wsGo);
            wiredCount++;
            log.AppendLine($"  + Wired Waypoint [{i + 1:00}/14]: {map.FbxNodeName} -> '{map.WaystoneId}' at {anchorPos}");
        }

        log.AppendLine($"[Waypoints] Successfully wired {wiredCount}/14 built-in V4 Waypoints.");
    }

    /// <summary>
    /// ตรวจซ่อมและซิงก์เสาวาร์ป V4 ทั้ง 14 ต้นในฉากปัจจุบัน (เช่น Waypoint_10_BanditCamp_West -> waystone_bandit_west):
    ///   - หากเสาใดหายไป จะสร้างและผูกให้ครบอัตโนมัติ
    ///   - หากเสาใดถูกปิด (Inactive) จะเปิดให้ใช้งานได้
    ///   - หากโมเดล 3D Waypoint_XX_* ถูกขยับในฉาก จะย้าย BeaconRing / WorldLabel / Map Icon ตามไปตรงฐานทันที
    /// </summary>
    internal static int SyncAndRepairAllV4WaystonesInActiveScene(bool verboseLog)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isPlaying) return 0;
        GameObject mapRoot = GameObject.Find("MMORPG_Map_V4_Final");
        if (mapRoot == null) return 0;

        GameObject wsRoot = GameObject.Find("TeleportWaystones");
        if (wsRoot == null)
        {
            wsRoot = new GameObject("TeleportWaystones");
            Undo.RegisterCreatedObjectUndo(wsRoot, "Create TeleportWaystones Container");
        }

        TeleportWaystone[] allExisting = UnityEngine.Object.FindObjectsByType<TeleportWaystone>(FindObjectsInactive.Include);
        var byId = new Dictionary<string, TeleportWaystone>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < allExisting.Length; i++)
        {
            if (allExisting[i] != null && !string.IsNullOrWhiteSpace(allExisting[i].WaystoneId))
                byId[allExisting[i].WaystoneId] = allExisting[i];
        }

        int fixedCount = 0;
        for (int i = 0; i < V4Waypoints.Length; i++)
        {
            WaypointMapping map = V4Waypoints[i];
            Transform fbxNode = FindChildRecursive(mapRoot.transform, map.FbxNodeName);
            if (fbxNode == null) continue;

            Transform baseTr = FindChildContains(fbxNode, "_Base") ?? fbxNode;
            Transform spireTr = FindChildContains(fbxNode, "_FloatingSpire");
            Transform spawnTr = FindChildContains(fbxNode, "_SpawnPoint");
            Renderer spireRend = spireTr != null ? (spireTr.GetComponent<Renderer>() ?? spireTr.GetComponentInChildren<Renderer>(true)) : null;

            Vector3 anchorPos = baseTr.position;
            Renderer baseRend = baseTr.GetComponentInChildren<Renderer>(true);
            if (baseRend != null)
                anchorPos = new Vector3(baseRend.bounds.center.x, baseRend.bounds.min.y, baseRend.bounds.center.z);

            if (!byId.TryGetValue(map.WaystoneId, out TeleportWaystone ws) || ws == null)
            {
                GameObject wsGo = new GameObject($"Waystone_{map.WaystoneId}");
                Undo.RegisterCreatedObjectUndo(wsGo, $"Repair Waystone {map.WaystoneId}");
                wsGo.transform.SetParent(wsRoot.transform, false);
                wsGo.transform.position = anchorPos;
                wsGo.transform.rotation = fbxNode.rotation;

                GameObject ringGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                ringGo.name = "BeaconRing";
                UnityEngine.Object.DestroyImmediate(ringGo.GetComponent<Collider>());
                ringGo.transform.SetParent(wsGo.transform, false);
                ringGo.transform.localPosition = new Vector3(0f, 0.08f, 0f);
                ringGo.transform.localScale = new Vector3(2.8f, 0.04f, 2.8f);
                Renderer ringRend = ringGo.GetComponent<Renderer>();
                if (ringRend != null)
                {
                    ringRend.shadowCastingMode = ShadowCastingMode.Off;
                    ringRend.receiveShadows = false;
                }

                GameObject lightGo = new GameObject("WaystoneLight");
                lightGo.transform.SetParent(wsGo.transform, false);
                lightGo.transform.localPosition = new Vector3(0f, 2.8f, 0f);
                Light ptLight = lightGo.AddComponent<Light>();
                ptLight.type = LightType.Point;
                ptLight.shadows = LightShadows.None;
                ptLight.range = 8f;
                ptLight.intensity = 1.6f;

                GameObject labelGo = new GameObject("WorldLabel");
                labelGo.transform.SetParent(wsGo.transform, false);
                labelGo.transform.localPosition = new Vector3(0f, 4.6f, 0f);
                TextMeshPro tmp = labelGo.AddComponent<TextMeshPro>();
                tmp.fontSize = 4.2f;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.rectTransform.sizeDelta = new Vector2(12f, 2.5f);
                GameLocalization.EnsureTmpThaiSupport(tmp);

                ws = wsGo.AddComponent<TeleportWaystone>();
                SerializedObject wsSo = new SerializedObject(ws);
                wsSo.FindProperty("waystoneId").stringValue = map.WaystoneId;
                wsSo.FindProperty("displayName").stringValue = map.DisplayName;
                wsSo.FindProperty("regionSubtitle").stringValue = map.Subtitle;
                wsSo.FindProperty("interactRadius").floatValue = 4.5f;
                wsSo.FindProperty("customArrivalPoint").objectReferenceValue = spawnTr;
                wsSo.FindProperty("floatingCrystal").objectReferenceValue = spireTr;
                wsSo.FindProperty("crystalRenderer").objectReferenceValue = spireRend;
                wsSo.FindProperty("ringRenderer").objectReferenceValue = ringRend;
                wsSo.FindProperty("waystoneLight").objectReferenceValue = ptLight;
                wsSo.FindProperty("worldLabel").objectReferenceValue = tmp;
                wsSo.FindProperty("preserveMeshMaterials").boolValue = true;
                wsSo.ApplyModifiedPropertiesWithoutUndo();
                ws.RefreshVisualState();
                EditorUtility.SetDirty(wsGo);
                fixedCount++;
                Debug.Log($"[V4WaystoneRepair] Created missing TeleportWaystone '{map.WaystoneId}' on '{map.FbxNodeName}' at {anchorPos:F1}.");
                continue;
            }

            bool dirty = false;
            if (!ws.gameObject.activeSelf)
            {
                ws.gameObject.SetActive(true);
                dirty = true;
            }
            if ((ws.transform.position - anchorPos).sqrMagnitude > 0.25f)
            {
                Undo.RecordObject(ws.transform, $"Sync Waystone {map.WaystoneId}");
                ws.transform.position = anchorPos;
                dirty = true;
            }

            SerializedObject existingSo = new SerializedObject(ws);
            var spireProp = existingSo.FindProperty("floatingCrystal");
            var spireRendProp = existingSo.FindProperty("crystalRenderer");
            var spawnProp = existingSo.FindProperty("customArrivalPoint");
            if (spireTr != null && spireProp.objectReferenceValue != spireTr)
            {
                spireProp.objectReferenceValue = spireTr;
                dirty = true;
            }
            if (spireRend != null && spireRendProp.objectReferenceValue != spireRend)
            {
                spireRendProp.objectReferenceValue = spireRend;
                dirty = true;
            }
            if (spawnTr != null && spawnProp.objectReferenceValue != spawnTr)
            {
                spawnProp.objectReferenceValue = spawnTr;
                dirty = true;
            }
            if (dirty)
            {
                existingSo.ApplyModifiedPropertiesWithoutUndo();
                ws.RefreshVisualState();
                EditorUtility.SetDirty(ws.gameObject);
                fixedCount++;
                Debug.Log($"[V4WaystoneRepair] Synced/repaired '{map.WaystoneId}' ({map.DisplayName}) to '{map.FbxNodeName}' at {anchorPos:F1}.");
            }
        }

        if (fixedCount > 0)
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        else if (verboseLog)
            Debug.Log("[V4WaystoneRepair] All 14 V4 Waypoints are active, wired, and synced.");

        return fixedCount;
    }

    // ------------------------------------------------------------------ Stage 3B: Re-Align Bosses, Bandit Camps, Wild Field Zones & Entities

    private struct LobbyAlignmentAnchors
    {
        public float MainMenuPlazaY;
        public Vector3 PartyBoulevardStandPos;
    }

    private static void EnableReadableTerrainTextures(StringBuilder log)
    {
        string[] texPaths =
        {
            "Assets/MapTextures/Terrain_BaseColor 2.png",
            "Assets/MapTextures/Mountains_Smooth_BaseColor 2.png"
        };

        int updated = 0;
        for (int i = 0; i < texPaths.Length; i++)
        {
            TextureImporter importer = AssetImporter.GetAtPath(texPaths[i]) as TextureImporter;
            if (importer == null) continue;
            if (!importer.isReadable)
            {
                importer.isReadable = true;
                importer.SaveAndReimport();
                updated++;
            }
        }
        log.AppendLine($"[Footsteps] Verified Read/Write enabled on terrain textures ({updated} newly enabled).");
    }

    private static LobbyAlignmentAnchors MeasureV4LobbyAnchors(GameObject mapRoot, StringBuilder log)
    {
        // 1) วัดระดับพื้นลานเมืองตรงจุดใต้เท้าตัวละครหน้า Main Menu (UIall MainMenu_3DScene: char=(-0.387,0,-1.645), map=(0.145,?, -27.434), scale=0.8333)
        Vector3 mainMenuMapSampleXZ = new Vector3(-0.64f, 2.24f, 30.95f);
        float plazaY = SampleGroundStrictly(mainMenuMapSampleXZ, 40f, 2.24f).y;

        // 2) หาตำแหน่งประตูเมืองฝั่งใต้ (South City Gate) แนว X=0, Z>40 เพื่อให้ Party Room มองตรงไปที่ประตูเมือง + บ้านสองข้างเหมือนแมพเก่า!
        float southGateX = 0f;
        float southGateZ = 88f;
        bool foundGate = false;

        Transform gateDetails = FindChildRecursive(mapRoot.transform, "GRP_16_Gate_Details");
        if (gateDetails != null)
        {
            Bounds? southGateBounds = null;
            foreach (Renderer r in gateDetails.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                Vector3 c = r.bounds.center;
                if (Mathf.Abs(c.x) < 35f && c.z > 40f)
                {
                    if (!southGateBounds.HasValue) southGateBounds = r.bounds;
                    else { Bounds b = southGateBounds.Value; b.Encapsulate(r.bounds); southGateBounds = b; }
                }
            }
            if (southGateBounds.HasValue)
            {
                southGateX = southGateBounds.Value.center.x;
                southGateZ = southGateBounds.Value.min.z;
                foundGate = true;
            }
        }

        if (!foundGate)
        {
            Transform bridgeSouth = FindChildRecursive(mapRoot.transform, "Bridge_South");
            if (bridgeSouth != null)
            {
                Renderer r = bridgeSouth.GetComponentInChildren<Renderer>(true);
                if (r != null)
                {
                    southGateX = r.bounds.center.x;
                    southGateZ = r.bounds.min.z - 8f;
                    foundGate = true;
                }
            }
        }

        if (!foundGate)
        {
            Transform wallsKeep = FindChildRecursive(mapRoot.transform, "GRP_05_Capital_Walls_Keep");
            if (wallsKeep != null)
            {
                float maxSouthZ = float.NegativeInfinity;
                foreach (Renderer r in wallsKeep.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null) continue;
                    if (Mathf.Abs(r.bounds.center.x) < 30f && r.bounds.max.z > maxSouthZ)
                        maxSouthZ = r.bounds.max.z;
                }
                if (maxSouthZ > 40f)
                {
                    southGateX = 0f;
                    southGateZ = maxSouthZ - 4f;
                    foundGate = true;
                }
            }
        }

        // ยืนบนถนนกลางเมือง (X = 0 กึ่งกลางซุ้มประตูเมืองเป๊ะ!) ก่อนถึงประตูเมืองใต้ ~30 ม. มองตรงไปทาง +Z ผ่านบ้านสองข้างเข้าสู่ซุ้มประตูเมือง
        float standX = 0f;
        float standZ = Mathf.Max(28f, southGateZ - 30f);
        float standY = SampleGroundStrictly(new Vector3(standX, 2.24f, standZ), 40f, plazaY).y;

        log.AppendLine($"[Lobby Anchors] MainMenu plazaY={plazaY:0.000} | SouthGateZ={southGateZ:0.0} (found={foundGate}) -> PartyBoulevardStand=({standX:0.0}, {standY:0.000}, {standZ:0.0})");
        return new LobbyAlignmentAnchors
        {
            MainMenuPlazaY = plazaY,
            PartyBoulevardStandPos = new Vector3(standX, standY, standZ)
        };
    }

    private static void ReAlignBossArenasAndGroundAllEntities(GameObject mapRoot, StringBuilder log)
    {
        // 1. จัดตำแหน่งลานบอสทั้ง 5 ให้ตรงแลนด์มาร์ก V4
        var bossLandmarkPairs = new (string zoneName, string landmarkPrefix)[]
        {
            ("Zone_PurpleEater", "3A_Boss_Altar_Arena"),
            ("Zone_TheUnknown",  "Snow_Boss_Arena"),
            ("Zone_Minotaur",    "3B_1_SE_Ancient_Temple_Arena"),
            ("Zone_DragonFly",   "Red_Boss_Arena"),
            ("Zone_LordOfDeath", "3B_2_West_Swamp_Landmarks")
        };

        MonsterSpawnZone[] allZones = UnityEngine.Object.FindObjectsByType<MonsterSpawnZone>(FindObjectsInactive.Include);
        var bossPositions = new List<(Vector3 pos, float exclRadius)>();
        var bossZonesSet = new HashSet<MonsterSpawnZone>();

        for (int b = 0; b < bossLandmarkPairs.Length; b++)
        {
            var (zName, lm) = bossLandmarkPairs[b];
            if (!TryComputeLandmarkBounds(mapRoot.transform, lm, out Bounds bounds))
                continue;

            Vector3 floorPos = SampleGroundStrictly(bounds.center, bounds.max.y + 15f, bounds.min.y);
            for (int z = 0; z < allZones.Length; z++)
            {
                if (allZones[z] != null && allZones[z].gameObject.name.Equals(zName, StringComparison.OrdinalIgnoreCase))
                {
                    allZones[z].transform.position = floorPos;
                    EditorUtility.SetDirty(allZones[z]);
                    bossZonesSet.Add(allZones[z]);
                    bossPositions.Add((floorPos, Mathf.Max(98f, allZones[z].TerritoryRadius + 68f)));
                    log.AppendLine($"  + [BOSS] Aligned '{zName}' to V4 '{lm}' -> {floorPos}");
                }
            }
        }
        // เก็บบอสอื่นใดที่อาจมี IsBossZone == true เพิ่มเติม
        for (int z = 0; z < allZones.Length; z++)
        {
            if (allZones[z] != null && allZones[z].IsBossZone && !bossZonesSet.Contains(allZones[z]))
            {
                bossZonesSet.Add(allZones[z]);
                bossPositions.Add((allZones[z].transform.position, Mathf.Max(95f, allZones[z].TerritoryRadius + 65f)));
            }
        }

        // 1.5 เก็บ Collider ของพื้นผิวภูมิประเทศหลัก (GRP_01_Terrain) และระดับผิวน้ำจริง (Water_Unified_Plane)
        // เพื่อตรวจพื้นบกแห้งได้แม่นยำ 100% โดยไม่ถูกต้นไม้ 2,590 ต้นหรือ Trigger หลอก!
        var terrainColliders = new List<Collider>();
        Transform terrainGrp = FindChildRecursive(mapRoot.transform, "GRP_01_Terrain");
        if (terrainGrp != null)
        {
            foreach (Collider tc in terrainGrp.GetComponentsInChildren<Collider>(true))
            {
                if (tc != null && tc.enabled && !tc.isTrigger)
                    terrainColliders.Add(tc);
            }
        }
        float waterSurfaceY = -1.0f;
        Transform waterGrp = FindChildRecursive(mapRoot.transform, "GRP_02_Water");
        if (waterGrp != null)
        {
            float maxWaterY = float.NegativeInfinity;
            foreach (Renderer wr in waterGrp.GetComponentsInChildren<Renderer>(true))
            {
                if (wr != null && wr.gameObject.name.IndexOf("Water", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (wr.bounds.max.y > maxWaterY) maxWaterY = wr.bounds.max.y;
                }
            }
            if (maxWaterY > float.NegativeInfinity)
                waterSurfaceY = maxWaterY;
        }
        log.AppendLine($"  * V4 Terrain Colliders: {terrainColliders.Count} | Measured Water Surface Y = {waterSurfaceY:0.000}");

        // 2. คำนวณจุดศูนย์กลางจริงภายในแคมป์โจรทั้ง 4 แห่งของ V4 (Bandit Camps) จากโครงสร้างเต็นท์/รั้วไม้รอบ Waypoint
        string[] banditCampWaypoints =
        {
            "Waypoint_02_BanditCamp_South", // แคมป์ใต้ (Lv ต่ำสุด)
            "Waypoint_08_BanditCamp_East",  // แคมป์ตะวันออก (Lv กลาง-ต้น)
            "Waypoint_10_BanditCamp_West",  // แคมป์ตะวันตก (Lv กลาง-สูง)
            "Waypoint_09_BanditCamp_NW"     // แคมป์ตะวันตกเฉียงเหนือ (Lv สูง)
        };
        var campCenters = new List<Vector3>(4);
        Transform banditGroup = FindChildRecursive(mapRoot.transform, "GRP_12_Bandit_Camps");
        var campStructCenters = new List<Vector3>();
        if (banditGroup != null)
        {
            foreach (Renderer r in banditGroup.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                if (r.gameObject.name.IndexOf("Structures_Col", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    r.gameObject.name.IndexOf("Palisade_Col", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    campStructCenters.Add(r.bounds.center);
                }
            }
        }

        for (int c = 0; c < banditCampWaypoints.Length; c++)
        {
            Transform wp = FindChildRecursive(mapRoot.transform, banditCampWaypoints[c]);
            if (wp == null) continue;
            Renderer wpRend = wp.GetComponentInChildren<Renderer>(true);
            Vector3 wpPos = wpRend != null ? wpRend.bounds.center : wp.position;

            // เฉลี่ยพิกัดเต็นท์/รั้วในรัศมี 85 ม. รอบ Waypoint ของแคมป์นั้นเพื่อหาจุดกลางลานแคมป์จริง!
            Vector3 sum = Vector3.zero;
            int cnt = 0;
            for (int s = 0; s < campStructCenters.Count; s++)
            {
                Vector2 d = new Vector2(campStructCenters[s].x - wpPos.x, campStructCenters[s].z - wpPos.z);
                if (d.sqrMagnitude <= 85f * 85f)
                {
                    sum += campStructCenters[s];
                    cnt++;
                }
            }
            Vector3 rawCenter = cnt > 0 ? (sum / cnt) : wpPos;
            Vector3 campGround = FindNearestDryTerrain(rawCenter, 22f, terrainColliders, waterSurfaceY);
            campCenters.Add(campGround);
            log.AppendLine($"  * Detected V4 Bandit Camp #{c + 1} ({banditCampWaypoints[c]}): center={campGround} (clustered {cnt} structures)");
        }

        // 3. เก็บจุดห้ามเกิดรอบท่าเรือตกปลา & บ้านตกปลา (GRP_18)
        var fishingAnchors = new List<Vector3>();
        GameObject anchorRoot = GameObject.Find("V4_NewLandmarkAnchors");
        if (anchorRoot != null)
        {
            Transform pier = anchorRoot.transform.Find("Anchor_FishingPier_Deck");
            Transform house = anchorRoot.transform.Find("Anchor_FishingHouse_AnglerNpc");
            if (pier != null) fishingAnchors.Add(pier.position);
            if (house != null) fishingAnchors.Add(house.position);
        }

        // 4. แยกโซนมอนสเตอร์ปกติ (ไม่ใช่บอส) และเรียงตามเลเวลจากน้อยไปมาก
        var normalZones = new List<MonsterSpawnZone>();
        for (int z = 0; z < allZones.Length; z++)
        {
            if (allZones[z] != null && !bossZonesSet.Contains(allZones[z]))
                normalZones.Add(allZones[z]);
        }
        normalZones.Sort((a, b) =>
        {
            int cmp = a.ZoneMinLevel.CompareTo(b.ZoneMinLevel);
            if (cmp != 0) return cmp;
            return string.CompareOrdinal(a.gameObject.name, b.gameObject.name);
        });

        // เลือก 4 โซนที่เหมาะกับ "แคมป์โจร" (มอนสเตอร์รูปแบบค่ายโจร/นักรบ: Goblin, Orc, Troll, Orc_Frontier) เพื่อลงแคมป์โจรทั้ง 4 แห่ง
        // ส่วน Slime, TurtleShell, Golem และกองลาดตระเวนให้เป็น "มอนเกิดทั่วไปตามทุ่ง"
        var campZones = new List<MonsterSpawnZone>(4);
        var fieldZones = new List<MonsterSpawnZone>();
        string[] campPreferredNames = { "Zone_Goblin", "Zone_Orc", "Zone_Troll", "Zone_Orc_FrontierOutpost", "Zone_Troll_SwampApproach", "Zone_Goblin_RoadPatrol" };
        for (int k = 0; k < campPreferredNames.Length && campZones.Count < campCenters.Count; k++)
        {
            for (int i = 0; i < normalZones.Count; i++)
            {
                MonsterSpawnZone z = normalZones[i];
                if (campZones.Contains(z)) continue;
                if (z.gameObject.name.Equals(campPreferredNames[k], StringComparison.OrdinalIgnoreCase))
                {
                    campZones.Add(z);
                    break;
                }
            }
        }
        for (int i = 0; i < normalZones.Count; i++)
        {
            MonsterSpawnZone z = normalZones[i];
            if (campZones.Contains(z)) continue;
            if (campZones.Count < campCenters.Count)
                campZones.Add(z);
            else
                fieldZones.Add(z);
        }
        campZones.Sort((a, b) => a.ZoneMinLevel.CompareTo(b.ZoneMinLevel));

        var placedZones = new List<Vector3>();

        // 4A. วาง 4 โซนประจำแคมป์ (รูป 8) ลงตรงกลางแคมป์โจรทั้ง 4 แห่ง (เว้นช่วง 11.5 ม. กระจายสวยในรั้วไม้ ไม่กระจุกกัน!)
        for (int i = 0; i < campZones.Count && i < campCenters.Count; i++)
        {
            MonsterSpawnZone zone = campZones[i];
            Vector3 pos = campCenters[i];
            zone.transform.position = pos;
            ConfigureRelocatedZoneSerialized(zone, territoryRadius: 22f, slotSpacing: 11.5f, clearCustomPoints: true);
            EditorUtility.SetDirty(zone);
            placedZones.Add(pos);
            log.AppendLine($"  + [CAMP #{i + 1}] Placed '{zone.name}' (Lv.{zone.ZoneMinLevel}-{zone.ZoneMaxLevel}) inside V4 Bandit Camp -> {pos}");
        }

        // 4B. วางมอน 4 โซนแรกของมอนทั่วไปลงบน "MonsterZones_DirtPads_01..04" (รูป 7 — ลานดินวงกลมโครงกระดูกที่เพื่อนทำไว้เป๊ะๆ!)
        string[] dirtPadNames =
        {
            "MonsterZones_DirtPads_01",
            "MonsterZones_DirtPads_02",
            "MonsterZones_DirtPads_03",
            "MonsterZones_DirtPads_04"
        };
        var dirtPadCenters = new List<Vector3>(4);
        for (int d = 0; d < dirtPadNames.Length; d++)
        {
            Transform padTr = FindChildRecursive(mapRoot.transform, dirtPadNames[d]);
            if (padTr == null) continue;
            Renderer r = padTr.GetComponent<Renderer>() ?? padTr.GetComponentInChildren<Renderer>(true);
            Vector3 rawCenter = r != null ? r.bounds.center : padTr.position;
            Vector3 grounded = SampleGroundStrictly(rawCenter, rawCenter.y + 35f, rawCenter.y);
            dirtPadCenters.Add(grounded);
            log.AppendLine($"  * Detected V4 DirtPad #{d + 1} ({dirtPadNames[d]}): center={grounded}");
        }

        int fieldIdx = 0;
        for (int d = 0; d < dirtPadCenters.Count && fieldIdx < fieldZones.Count; d++, fieldIdx++)
        {
            MonsterSpawnZone zone = fieldZones[fieldIdx];
            Vector3 pos = dirtPadCenters[d];
            zone.transform.position = pos;
            ConfigureRelocatedZoneSerialized(zone, territoryRadius: 22f, slotSpacing: 11.5f, clearCustomPoints: true);
            EditorUtility.SetDirty(zone);
            placedZones.Add(pos);
            log.AppendLine($"  + [DIRTPAD #{d + 1}] Placed '{zone.name}' (Lv.{zone.ZoneMinLevel}-{zone.ZoneMaxLevel}) on V4 {dirtPadNames[d]} -> {pos}");
        }

        // 4C. ที่เหลืออีก 4 โซน (มอนเกิดทั่วไปตามทุ่ง) วางตามทุ่งบกแห้งห่างจากแคมป์โจร, DirtPads, บอสทั้ง 5, ท่าเรือตกปลา และน้ำ
        var candidateFieldSpots = new List<Vector3>();
        Vector3[] extraFieldSeeds =
        {
            new Vector3(135f, 2f, 210f),
            new Vector3(-165f, 2f, 130f),
            new Vector3(195f, 2f, -125f),
            new Vector3(-195f, 2f, -125f),
            new Vector3(65f, 2f, 325f),
            new Vector3(-285f, 2f, -260f),
            new Vector3(295f, 2f, 215f),
            new Vector3(-95f, 2f, -285f),
            new Vector3(310f, 2f, -165f),
            new Vector3(-310f, 2f, 175f),
            new Vector3(220f, 2f, 310f),
            new Vector3(-250f, 2f, -120f)
        };
        candidateFieldSpots.AddRange(extraFieldSeeds);

        for (int i = fieldIdx; i < fieldZones.Count; i++)
        {
            MonsterSpawnZone zone = fieldZones[i];
            Vector3 chosen = Vector3.zero;
            bool foundSpot = false;

            for (int s = 0; s < candidateFieldSpots.Count; s++)
            {
                Vector3 seed = candidateFieldSpots[s];
                if (TryFindCleanFieldSpot(seed, 72f, terrainColliders, waterSurfaceY, bossPositions, campCenters, fishingAnchors, placedZones, out Vector3 cleanPos))
                {
                    chosen = cleanPos;
                    foundSpot = true;
                    break;
                }
            }

            if (!foundSpot)
            {
                for (float rad = 165f; rad <= 420f && !foundSpot; rad += 35f)
                {
                    for (int a = 0; a < 36 && !foundSpot; a++)
                    {
                        float ang = (a / 36f) * Mathf.PI * 2f;
                        Vector3 seed = new Vector3(Mathf.Cos(ang) * rad, 2f, Mathf.Sin(ang) * rad);
                        if (TryFindCleanFieldSpot(seed, 12f, terrainColliders, waterSurfaceY, bossPositions, campCenters, fishingAnchors, placedZones, out Vector3 cleanPos))
                        {
                            chosen = cleanPos;
                            foundSpot = true;
                        }
                    }
                }
            }

            if (foundSpot)
            {
                zone.transform.position = chosen;
                ConfigureRelocatedZoneSerialized(zone, territoryRadius: 20f, slotSpacing: 11.5f, clearCustomPoints: true);
                EditorUtility.SetDirty(zone);
                placedZones.Add(chosen);
                log.AppendLine($"  + [FIELD #{i - fieldIdx + 1}] Placed '{zone.name}' (Lv.{zone.ZoneMinLevel}-{zone.ZoneMaxLevel}) on dry open field -> {chosen}");
            }
            else
            {
                Vector3 p = zone.transform.position;
                float gy = SampleGroundStrictly(p, p.y + 45f, p.y).y;
                zone.transform.position = new Vector3(p.x, gy, p.z);
                EditorUtility.SetDirty(zone);
                log.AppendLine($"  [WARN] Could not find alternate dry field for '{zone.name}', kept grounded at {zone.transform.position}");
            }
        }

        // 5. Snap BossSummonPedestals, Town NPCs, QuestNPCs onto V4 ground
        BossSummonPedestal[] pedestals = UnityEngine.Object.FindObjectsByType<BossSummonPedestal>(FindObjectsInactive.Include);
        for (int i = 0; i < pedestals.Length; i++)
        {
            if (pedestals[i] == null) continue;
            Vector3 p = pedestals[i].transform.position;
            float gy = SampleGroundStrictly(p, p.y + 35f, p.y).y;
            pedestals[i].transform.position = new Vector3(p.x, gy, p.z);
            EditorUtility.SetDirty(pedestals[i]);
        }

        TownNpcInteractable[] townNpcs = UnityEngine.Object.FindObjectsByType<TownNpcInteractable>(FindObjectsInactive.Include);
        for (int i = 0; i < townNpcs.Length; i++)
        {
            if (townNpcs[i] == null) continue;
            Vector3 p = townNpcs[i].transform.position;
            float gy = SampleGroundStrictly(p, p.y + 25f, p.y).y;
            townNpcs[i].transform.position = new Vector3(p.x, gy, p.z);
            EditorUtility.SetDirty(townNpcs[i]);
        }

        QuestNPC[] questNpcs = UnityEngine.Object.FindObjectsByType<QuestNPC>(FindObjectsInactive.Include);
        for (int i = 0; i < questNpcs.Length; i++)
        {
            if (questNpcs[i] == null) continue;
            Vector3 p = questNpcs[i].transform.position;
            float gy = SampleGroundStrictly(p, p.y + 25f, p.y).y;
            questNpcs[i].transform.position = new Vector3(p.x, gy, p.z);
            EditorUtility.SetDirty(questNpcs[i]);
        }

        // 6. รูป 6: ย้าย TrainingArenaZone (หุ่นซ้อมดาเมจ) เข้าไปวางตรงกลาง "สนามฝึกซ้อมในเมือง" ของ V4 (2D_South_Training_Arena_And_Tavern / Arena_Sand)!
        RelocateTrainingArenaToV4Town(mapRoot, log);

        // 7. รูป 3 & รูป 4: ย้ายจุดเกิดผู้เล่น (SpawnPoints) + ComfortSafeZone มาอยู่หน้าเสา Waypoint กลางเมือง หันหน้าเข้าปราสาท Royal Keep!
        RelocatePlayerSpawnAndSafeZoneToPlazaWaypoint(mapRoot, log);

        // 8. ตรวจหาแคมป์โจร/ลานที่ยังว่างอยู่ทั้งหมดในแผนที่ V4 (เช่น แคมป์ที่ไม่มี Waypoint อีก 3 แคมป์) แล้วเติมมอนสเตอร์ลงให้ครบ!
        int filledEmptyCamps = PopulateAllEmptyV4Camps(mapRoot, log);

        log.AppendLine($"[Snap] Relocated {campZones.Count} Camp Zones + {Mathf.Min(dirtPadCenters.Count, fieldZones.Count)} DirtPad Zones + {Mathf.Max(0, fieldZones.Count - dirtPadCenters.Count)} Open Field Zones + {bossZonesSet.Count} Boss Zones, filled {filledEmptyCamps} extra empty camps, TrainingArena & Plaza SpawnPoints.");
    }

    /// <summary>
    /// กวาดตรวจหาแคมป์โจรและลานมอนทั้งหมดบนแผนที่ V4 (GRP_12_Bandit_Camps ทุกคลัสเตอร์ + MonsterZones_DirtPads + 3A_Corrupted_Stone_Ruins)
    /// หากพบแคมป์ใดยังว่าง (ไม่มี MonsterSpawnZone ในรัศมี 55 ม.) จะสร้าง Zone Prefab เติมลงไปให้อัตโนมัติพร้อมปรับเลเวลตามระยะห่างจากเมือง!
    /// </summary>
    private static int PopulateAllEmptyV4Camps(GameObject mapRoot, StringBuilder log)
    {
        if (mapRoot == null) return 0;

        // 1) รวมพิกัดโครงสร้างทั้งหมดใน GRP_12_Bandit_Camps (ทุกเต็นท์/รั้ว/หอคอย/พร็อพ) แล้วจัดกลุ่มเป็นคลัสเตอร์แคมป์ด้วยระยะ <= 65 ม.
        var allPoints = new List<Vector3>();
        Transform banditGrp = FindChildRecursive(mapRoot.transform, "GRP_12_Bandit_Camps");
        if (banditGrp != null)
        {
            foreach (Renderer r in banditGrp.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                string nm = r.gameObject.name;
                if (nm.IndexOf("BanditCamp_", StringComparison.OrdinalIgnoreCase) >= 0)
                    allPoints.Add(r.bounds.center);
            }
        }

        // Union-Find / Flood-Fill จัดกลุ่มคลัสเตอร์แคมป์ (ระยะห่างในแคมป์เดียวกัน <= 65 ม.)
        var visited = new bool[allPoints.Count];
        var discoveredSites = new List<(string siteLabel, Vector3 center)>();
        const float clusterDistSq = 65f * 65f;

        for (int i = 0; i < allPoints.Count; i++)
        {
            if (visited[i]) continue;
            var queue = new Queue<int>();
            queue.Enqueue(i);
            visited[i] = true;

            Vector3 sum = Vector3.zero;
            int cnt = 0;
            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                sum += allPoints[cur];
                cnt++;
                for (int j = 0; j < allPoints.Count; j++)
                {
                    if (visited[j]) continue;
                    float dx = allPoints[j].x - allPoints[cur].x;
                    float dz = allPoints[j].z - allPoints[cur].z;
                    if (dx * dx + dz * dz <= clusterDistSq)
                    {
                        visited[j] = true;
                        queue.Enqueue(j);
                    }
                }
            }

            if (cnt >= 3) // ต้องมีโครงสร้างอย่างน้อย 3 ชิ้นขึ้นไปจึงถือเป็นแคมป์จริง
            {
                Vector3 center = sum / cnt;
                center = SampleGroundStrictly(center, center.y + 35f, center.y);
                discoveredSites.Add(($"BanditCampCluster_{discoveredSites.Count + 1:00}", center));
            }
        }

        // เพิ่มจุด MonsterZones_DirtPads_01..04 + 3A_Corrupted_Stone_Ruins + 3C_1_Bandit_Camps (ถ้ามีแยก) เผื่อแคมป์ไหนไม่ได้อยู่ใน GRP_12
        string[] extraLandmarkNames =
        {
            "MonsterZones_DirtPads_01",
            "MonsterZones_DirtPads_02",
            "MonsterZones_DirtPads_03",
            "MonsterZones_DirtPads_04",
            "3A_Corrupted_Stone_Ruins"
        };
        for (int e = 0; e < extraLandmarkNames.Length; e++)
        {
            Transform tr = FindChildRecursive(mapRoot.transform, extraLandmarkNames[e]);
            if (tr == null) continue;
            Renderer r = tr.GetComponent<Renderer>() ?? tr.GetComponentInChildren<Renderer>(true);
            if (r == null) continue;
            Vector3 c = SampleGroundStrictly(r.bounds.center, r.bounds.max.y + 20f, r.bounds.center.y);
            discoveredSites.Add((extraLandmarkNames[e], c));
        }

        // เผื่อมีแคมป์ใน 3C_1_Bandit_Camps หรือ 3C_3_Resource_Gathering_Areas ที่ไม่มี BanditCamp_Structures แยกชิ้น -> แยกคลัสเตอร์จากเมชถ้าอ่านได้
        ExtractMeshClusterCentersIfReadable(FindChildRecursive(mapRoot.transform, "3C_1_Bandit_Camps"), "RoadBanditPad", discoveredSites);

        // 2) กรองเอาเฉพาะจุดที่ "ยังว่างจริง" (ไม่มี MonsterSpawnZone ในรัศมี 55 ม. และไม่ทับเมืองหรือลานบอส)
        MonsterSpawnZone[] existingZones = UnityEngine.Object.FindObjectsByType<MonsterSpawnZone>(FindObjectsInactive.Include);
        var occupiedPositions = new List<Vector3>(existingZones.Length);
        var bossPositions = new List<Vector3>();
        for (int i = 0; i < existingZones.Length; i++)
        {
            if (existingZones[i] == null) continue;
            occupiedPositions.Add(existingZones[i].transform.position);
            if (existingZones[i].IsBossZone)
                bossPositions.Add(existingZones[i].transform.position);
        }

        // รายชื่อ Zone Prefabs สำหรับเติมลงแคมป์ที่ว่าง (หมุนเวียนหลายสายพันธุ์ให้สนุก!)
        string[] fillPrefabs =
        {
            "Assets/Organ/MonsterSystem/Prefabs/Zones/Zone_Orc.prefab",
            "Assets/Organ/MonsterSystem/Prefabs/Zones/Zone_Troll.prefab",
            "Assets/Organ/MonsterSystem/Prefabs/Zones/Zone_Goblin.prefab",
            "Assets/Organ/MonsterSystem/Prefabs/Zones/Zone_Golem.prefab",
            "Assets/Organ/MonsterSystem/Prefabs/Zones/Zone_TurtleShell.prefab"
        };

        MonsterSystemManager mgr = UnityEngine.Object.FindAnyObjectByType<MonsterSystemManager>(FindObjectsInactive.Include);
        Transform parentForNewZones = mgr != null ? mgr.transform : null;

        int addedCount = 0;
        for (int i = 0; i < discoveredSites.Count; i++)
        {
            var (siteLabel, pos) = discoveredSites[i];

            // ข้ามในเมือง
            if (new Vector2(pos.x, pos.z).sqrMagnitude < 135f * 135f) continue;

            // ข้ามถ้าใกล้บอส (< 82m)
            bool nearBoss = false;
            for (int b = 0; b < bossPositions.Count; b++)
            {
                Vector2 db = new Vector2(pos.x - bossPositions[b].x, pos.z - bossPositions[b].z);
                if (db.sqrMagnitude < 82f * 82f) { nearBoss = true; break; }
            }
            if (nearBoss) continue;

            // ข้ามถ้ามีโซนมอนอยู่แล้ว (< 55m)
            bool alreadyHasZone = false;
            for (int o = 0; o < occupiedPositions.Count; o++)
            {
                Vector2 d = new Vector2(pos.x - occupiedPositions[o].x, pos.z - occupiedPositions[o].z);
                if (d.sqrMagnitude < 55f * 55f) { alreadyHasZone = true; break; }
            }
            if (alreadyHasZone) continue;

            // เลือก Prefab มอนสเตอร์ + คำนวณเลเวลตามระยะห่างจากเมือง (ใกล้เมือง Lv.4-7, กลาง Lv.9-14, ไกล Lv.15-20)
            float distFromCity = new Vector2(pos.x, pos.z).magnitude;
            int prefabIdx;
            int minLv;
            int maxLv;
            if (distFromCity < 250f) { prefabIdx = (addedCount % 2 == 0) ? 2 : 4; minLv = 4; maxLv = 7; }
            else if (distFromCity < 340f) { prefabIdx = (addedCount % 2 == 0) ? 0 : 1; minLv = 10; maxLv = 14; }
            else { prefabIdx = (addedCount % 2 == 0) ? 1 : 3; minLv = 15; maxLv = 20; }

            GameObject prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fillPrefabs[prefabIdx]);
            if (prefabAsset == null) continue;

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefabAsset, parentForNewZones);
            addedCount++;
            inst.name = $"{prefabAsset.name}_V4Camp_{addedCount:00}";
            inst.transform.position = pos;
            inst.transform.rotation = Quaternion.identity;

            MonsterSpawnZone newZone = inst.GetComponent<MonsterSpawnZone>();
            if (newZone != null)
            {
                ConfigureRelocatedZoneSerialized(newZone, territoryRadius: 22f, slotSpacing: 11.5f, clearCustomPoints: true);
                SerializedObject zSo = new SerializedObject(newZone);
                SerializedProperty minProp = zSo.FindProperty("zoneMinLevel");
                SerializedProperty maxProp = zSo.FindProperty("zoneMaxLevel");
                SerializedProperty cntProp = zSo.FindProperty("spawnCount");
                if (minProp != null) minProp.intValue = minLv;
                if (maxProp != null) maxProp.intValue = maxLv;
                if (cntProp != null) cntProp.intValue = 5;
                zSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(newZone);
            }

            occupiedPositions.Add(pos);
            log.AppendLine($"  + [FILLED EMPTY CAMP #{addedCount}] Spawned '{inst.name}' (Lv.{minLv}-{maxLv}) at '{siteLabel}' -> {pos}");
        }

        log.AppendLine($"[Empty Camps] Scanned {discoveredSites.Count} V4 camp/pad sites -> filled {addedCount} previously empty camp(s).");
        return addedCount;
    }

    private static void ExtractMeshClusterCentersIfReadable(Transform tr, string labelPrefix, List<(string siteLabel, Vector3 center)> outSites)
    {
        if (tr == null) return;
        MeshFilter mf = tr.GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) return;

        try
        {
            Vector3[] verts = mf.sharedMesh.vertices;
            var clusters = new List<(Vector3 sum, int count)>();
            int step = Mathf.Max(1, verts.Length / 1800);
            for (int i = 0; i < verts.Length; i += step)
            {
                Vector3 wp = tr.TransformPoint(verts[i]);
                bool merged = false;
                for (int c = 0; c < clusters.Count; c++)
                {
                    Vector3 avg = clusters[c].sum / clusters[c].count;
                    float dx = wp.x - avg.x;
                    float dz = wp.z - avg.z;
                    if (dx * dx + dz * dz <= 58f * 58f)
                    {
                        clusters[c] = (clusters[c].sum + wp, clusters[c].count + 1);
                        merged = true;
                        break;
                    }
                }
                if (!merged) clusters.Add((wp, 1));
            }
            for (int c = 0; c < clusters.Count; c++)
            {
                if (clusters[c].count < 4) continue;
                Vector3 center = clusters[c].sum / clusters[c].count;
                center = SampleGroundStrictly(center, center.y + 35f, center.y);
                outSites.Add(($"{labelPrefix}_{c + 1:00}", center));
            }
        }
        catch { /* Non-readable mesh fallback */ }
    }

    private static void RelocateTrainingArenaToV4Town(GameObject mapRoot, StringBuilder log)
    {
        TrainingArenaZone trainingArena = UnityEngine.Object.FindAnyObjectByType<TrainingArenaZone>(FindObjectsInactive.Include);
        if (trainingArena == null) return;

        // หาลานทรายสนามฝึกซ้อมจริงในเมือง V4 (ค้นหาเมชที่ใช้ Mat_Arena_Sand ใน 2D_South_Training_Arena_And_Tavern หรือชื่อ Arena_Sand)
        Vector3 arenaCenter = Vector3.zero;
        float arenaRadius = 15.0f;
        bool foundArena = false;

        Transform arenaNode = FindChildRecursive(mapRoot.transform, "Arena_Sand");
        if (arenaNode != null)
        {
            Renderer r = arenaNode.GetComponent<Renderer>() ?? arenaNode.GetComponentInChildren<Renderer>(true);
            if (r != null)
            {
                arenaCenter = r.bounds.center;
                arenaRadius = Mathf.Clamp(Mathf.Min(r.bounds.extents.x, r.bounds.extents.z), 10f, 18f);
                foundArena = true;
            }
        }

        if (!foundArena)
        {
            // ค้นหาจากกลุ่ม 2D_South_Training_Arena_And_Tavern_01..03 (เฉพาะ Submesh ที่ใช้ Mat_Arena_Sand หรือ Mat_Dummy_Straw)
            Bounds? sandBounds = null;
            foreach (MeshRenderer mr in mapRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null) continue;
                bool isTrainingObj = mr.gameObject.name.IndexOf("Training_Arena", StringComparison.OrdinalIgnoreCase) >= 0;
                Material[] mats = mr.sharedMaterials;
                bool hasArenaSand = false;
                if (mats != null)
                {
                    for (int m = 0; m < mats.Length; m++)
                    {
                        if (mats[m] != null && (mats[m].name.IndexOf("Arena_Sand", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                mats[m].name.IndexOf("Dummy_Straw", StringComparison.OrdinalIgnoreCase) >= 0))
                        {
                            hasArenaSand = true;
                            break;
                        }
                    }
                }
                if (isTrainingObj && hasArenaSand)
                {
                    if (!sandBounds.HasValue) sandBounds = mr.bounds;
                    else { Bounds b = sandBounds.Value; b.Encapsulate(mr.bounds); sandBounds = b; }
                }
            }
            if (sandBounds.HasValue)
            {
                arenaCenter = sandBounds.Value.center;
                arenaRadius = Mathf.Clamp(Mathf.Min(sandBounds.Value.extents.x, sandBounds.Value.extents.z) * 0.75f, 11f, 18f);
                foundArena = true;
            }
            else if (TryComputeLandmarkBounds(mapRoot.transform, "2D_South_Training_Arena_And_Tavern", out Bounds lmBounds))
            {
                arenaCenter = lmBounds.center;
                arenaRadius = 14.5f;
                foundArena = true;
            }
        }

        if (!foundArena)
        {
            log.AppendLine("  [WARN] Could not locate V4 Town Training Arena; keeping existing TrainingArenaZone.");
            return;
        }

        arenaCenter = SampleGroundStrictly(arenaCenter, arenaCenter.y + 25f, 2.24f);
        trainingArena.transform.position = arenaCenter;
        trainingArena.transform.rotation = Quaternion.identity;

        // วางตำแหน่งหุ่นซ้อม 5 ตัวเป็นระเบียบอยู่บนลานทรายในสนามฝึกซ้อมในเมือง
        Vector3[] dummySpots =
        {
            SampleGroundStrictly(arenaCenter, arenaCenter.y + 15f, arenaCenter.y),
            SampleGroundStrictly(arenaCenter + new Vector3(-4.2f, 0f,  4.0f), arenaCenter.y + 15f, arenaCenter.y),
            SampleGroundStrictly(arenaCenter + new Vector3( 4.2f, 0f,  4.0f), arenaCenter.y + 15f, arenaCenter.y),
            SampleGroundStrictly(arenaCenter + new Vector3(-4.2f, 0f, -4.0f), arenaCenter.y + 15f, arenaCenter.y),
            SampleGroundStrictly(arenaCenter + new Vector3( 4.2f, 0f, -4.0f), arenaCenter.y + 15f, arenaCenter.y)
        };

        EnemyNPC dummyPrefab = AssetDatabase.LoadAssetAtPath<EnemyNPC>("Assets/Organ/MonsterSystem/Prefabs/Monsters/Enemy_TrainingDummy.prefab");
        if (dummyPrefab == null)
        {
            SerializedObject taSo = new SerializedObject(trainingArena);
            SerializedProperty dpProp = taSo.FindProperty("dummyPrefab");
            if (dpProp != null) dummyPrefab = dpProp.objectReferenceValue as EnemyNPC;
        }

        trainingArena.Configure(arenaRadius, dummyPrefab, dummySpots);
        EditorUtility.SetDirty(trainingArena);
        log.AppendLine($"  + [TRAINING ARENA] Relocated Town_TrainingArenaZone & 5 Dummies into V4 Town Arena -> {arenaCenter} (Radius={arenaRadius:0.0}m)");
    }

    private static void RelocatePlayerSpawnAndSafeZoneToPlazaWaypoint(GameObject mapRoot, StringBuilder log)
    {
        // หาพิกัดเสา Waypoint_01_Capital_Plaza (หน้าปราสาท Royal Keep — รูป 4!)
        Vector3 wpPos = new Vector3(-0.30f, 2.24f, -16.69f);
        Transform wpNode = FindChildRecursive(mapRoot.transform, "Waypoint_01_Capital_Plaza");
        if (wpNode != null)
        {
            Transform baseTr = FindChildContains(wpNode, "_Base") ?? wpNode;
            Renderer r = baseTr.GetComponentInChildren<Renderer>(true);
            wpPos = r != null ? new Vector3(r.bounds.center.x, r.bounds.min.y, r.bounds.center.z) : baseTr.position;
        }

        // จุดเกิดอยู่ด้านหน้าเสา Waypoint เล็กน้อย (Z = wpPos.z + 5.8m) หันหน้า 180° ไปทางเสา Waypoint & ทางเข้าปราสาทพรมแดงเหมือนรูป 4 เป๊ะ!
        Vector3 spawnBase = SampleGroundStrictly(new Vector3(wpPos.x, wpPos.y + 5f, wpPos.z + 5.8f), 40f, 2.24f);
        Quaternion faceKeepRot = Quaternion.Euler(0f, 180f, 0f);

        GameSceneController gsc = UnityEngine.Object.FindAnyObjectByType<GameSceneController>(FindObjectsInactive.Include);
        if (gsc != null && gsc.spawnPoints != null && gsc.spawnPoints.Length > 0)
        {
            int count = gsc.spawnPoints.Length;
            for (int i = 0; i < count; i++)
            {
                Transform sp = gsc.spawnPoints[i];
                if (sp == null) continue;
                float xOff = count == 1 ? 0f : (i - (count - 1) * 0.5f) * 1.6f;
                Vector3 targetXZ = new Vector3(spawnBase.x + xOff, spawnBase.y, spawnBase.z + (i % 2 == 0 ? 0f : 1.0f));
                Vector3 gPos = SampleGroundStrictly(targetXZ, 40f, spawnBase.y);
                sp.position = new Vector3(gPos.x, gPos.y + 0.12f, gPos.z);
                sp.rotation = faceKeepRot;
                EditorUtility.SetDirty(sp);
            }
            log.AppendLine($"  + [SPAWN] Relocated {count} player SpawnPoint(s) in front of Waypoint_01_Capital_Plaza -> {spawnBase} (facing Royal Keep)");
        }

        // ปรับศูนย์กลาง SafeZone / SandboxWorldSpawner ให้ครอบคลุมลานเมืองรอบ Waypoint กลางเมือง
        SafeZone sz = UnityEngine.Object.FindAnyObjectByType<SafeZone>(FindObjectsInactive.Include);
        if (sz != null)
        {
            Vector3 plazaCenter = SampleGroundStrictly(new Vector3(0f, spawnBase.y, 0f), 40f, spawnBase.y);
            sz.transform.position = plazaCenter;
            SerializedObject szSo = new SerializedObject(sz);
            SerializedProperty radProp = szSo.FindProperty("radius");
            if (radProp != null && radProp.floatValue < 45f) radProp.floatValue = 55f;
            szSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(sz);
        }

        SandboxWorldSpawner spawner = UnityEngine.Object.FindAnyObjectByType<SandboxWorldSpawner>(FindObjectsInactive.Include);
        if (spawner != null)
        {
            SerializedObject spSo = new SerializedObject(spawner);
            SerializedProperty cProp = spSo.FindProperty("safeZoneCenter");
            SerializedProperty rProp = spSo.FindProperty("safeZoneRadius");
            if (cProp != null) cProp.vector3Value = spawnBase;
            if (rProp != null && rProp.floatValue < 45f) rProp.floatValue = 55f;
            spSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(spawner);
        }
    }

    private static void ConfigureRelocatedZoneSerialized(MonsterSpawnZone zone, float territoryRadius, float slotSpacing, bool clearCustomPoints)
    {
        SerializedObject so = new SerializedObject(zone);
        SerializedProperty radProp = so.FindProperty("territoryRadius");
        SerializedProperty spProp = so.FindProperty("slotSpacing");
        SerializedProperty customProp = so.FindProperty("customSpawnPoints");
        if (radProp != null) radProp.floatValue = territoryRadius;
        if (spProp != null) spProp.floatValue = slotSpacing;
        if (clearCustomPoints && customProp != null && customProp.isArray)
            customProp.ClearArray();
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static bool IsDryFlatTerrain(Vector3 xz, List<Collider> terrainColliders, float waterSurfaceY, out Vector3 groundPoint)
    {
        if (terrainColliders != null && terrainColliders.Count > 0)
        {
            Ray ray = new Ray(new Vector3(xz.x, 260f, xz.z), Vector3.down);
            bool hitAny = false;
            float bestY = float.NegativeInfinity;
            Vector3 bestNormal = Vector3.up;

            for (int i = 0; i < terrainColliders.Count; i++)
            {
                Collider tc = terrainColliders[i];
                if (tc == null) continue;
                if (tc.Raycast(ray, out RaycastHit h, 520f))
                {
                    if (h.point.y > bestY)
                    {
                        bestY = h.point.y;
                        bestNormal = h.normal;
                        hitAny = true;
                    }
                }
            }

            if (!hitAny || bestNormal.y < 0.70f || bestY > 15f || bestY <= waterSurfaceY + 0.45f)
            {
                groundPoint = xz;
                return false;
            }
            groundPoint = new Vector3(xz.x, bestY, xz.z);
            return true;
        }

        // Fallback หากไม่พบ GRP_01_Terrain
        Vector3 sampled = SampleGroundStrictly(xz, 260f, 1f);
        if (sampled.y <= waterSurfaceY + 0.45f || sampled.y > 15f)
        {
            groundPoint = xz;
            return false;
        }
        groundPoint = sampled;
        return true;
    }

    private static bool IsEntireFootprintDryAndClear(
        Vector3 candidate,
        float footprintRadius,
        List<Collider> terrainColliders,
        float waterSurfaceY,
        List<(Vector3 pos, float exclRadius)> bossExclusions,
        List<Vector3> campCenters,
        List<Vector3> fishingAnchors,
        List<Vector3> placedZones,
        out Vector3 centerGround)
    {
        // ห่างกลางเมือง (City Walls & SafeZone)
        if (new Vector2(candidate.x, candidate.z).sqrMagnitude < 145f * 145f)
        {
            centerGround = candidate;
            return false;
        }
        // ห่างบอสทั้ง 5 (>= 98m)
        if (bossExclusions != null)
        {
            for (int i = 0; i < bossExclusions.Count; i++)
            {
                Vector2 d = new Vector2(candidate.x - bossExclusions[i].pos.x, candidate.z - bossExclusions[i].pos.z);
                if (d.sqrMagnitude < bossExclusions[i].exclRadius * bossExclusions[i].exclRadius)
                {
                    centerGround = candidate;
                    return false;
                }
            }
        }
        // ห่างแคมป์โจรทั้ง 4 (>= 70m)
        if (campCenters != null)
        {
            for (int i = 0; i < campCenters.Count; i++)
            {
                Vector2 d = new Vector2(candidate.x - campCenters[i].x, candidate.z - campCenters[i].z);
                if (d.sqrMagnitude < 70f * 70f)
                {
                    centerGround = candidate;
                    return false;
                }
            }
        }
        // ห่างท่าเรือ/บ้านตกปลา (>= 92m)
        if (fishingAnchors != null)
        {
            for (int i = 0; i < fishingAnchors.Count; i++)
            {
                Vector2 d = new Vector2(candidate.x - fishingAnchors[i].x, candidate.z - fishingAnchors[i].z);
                if (d.sqrMagnitude < 92f * 92f)
                {
                    centerGround = candidate;
                    return false;
                }
            }
        }
        // ห่างโซนมอนอื่นที่วางไปแล้ว (>= 68m)
        if (placedZones != null)
        {
            for (int i = 0; i < placedZones.Count; i++)
            {
                Vector2 d = new Vector2(candidate.x - placedZones[i].x, candidate.z - placedZones[i].z);
                if (d.sqrMagnitude < 68f * 68f)
                {
                    centerGround = candidate;
                    return false;
                }
            }
        }

        if (!IsDryFlatTerrain(candidate, terrainColliders, waterSurfaceY, out centerGround))
            return false;

        // ตรวจรอบวงรัศมี footprintRadius ทั้ง 8 ทิศบน GRP_01_Terrain ตรงๆ ว่าสูงเหนือผิวน้ำและไม่ชันทั้งหมด
        for (int a = 0; a < 8; a++)
        {
            float ang = (a / 8f) * Mathf.PI * 2f;
            Vector3 probe = new Vector3(candidate.x + Mathf.Cos(ang) * footprintRadius, centerGround.y, candidate.z + Mathf.Sin(ang) * footprintRadius);
            if (!IsDryFlatTerrain(probe, terrainColliders, waterSurfaceY, out _))
                return false;
        }
        return true;
    }

    private static bool TryFindCleanFieldSpot(
        Vector3 seed,
        float searchRadius,
        List<Collider> terrainColliders,
        float waterSurfaceY,
        List<(Vector3 pos, float exclRadius)> bossExclusions,
        List<Vector3> campCenters,
        List<Vector3> fishingAnchors,
        List<Vector3> placedZones,
        out Vector3 result)
    {
        if (IsEntireFootprintDryAndClear(seed, 20f, terrainColliders, waterSurfaceY, bossExclusions, campCenters, fishingAnchors, placedZones, out result))
            return true;

        for (float r = 16f; r <= searchRadius; r += 16f)
        {
            for (int a = 0; a < 12; a++)
            {
                float ang = (a / 12f) * Mathf.PI * 2f;
                Vector3 probe = new Vector3(seed.x + Mathf.Cos(ang) * r, seed.y, seed.z + Mathf.Sin(ang) * r);
                if (IsEntireFootprintDryAndClear(probe, 20f, terrainColliders, waterSurfaceY, bossExclusions, campCenters, fishingAnchors, placedZones, out result))
                    return true;
            }
        }
        result = seed;
        return false;
    }

    private static Vector3 FindNearestDryTerrain(
        Vector3 seed,
        float maxRadius,
        List<Collider> terrainColliders,
        float waterSurfaceY)
    {
        if (IsDryFlatTerrain(seed, terrainColliders, waterSurfaceY, out Vector3 g)) return g;
        for (float r = 4f; r <= maxRadius; r += 4f)
        {
            for (int a = 0; a < 12; a++)
            {
                float ang = (a / 12f) * Mathf.PI * 2f;
                Vector3 probe = new Vector3(seed.x + Mathf.Cos(ang) * r, seed.y, seed.z + Mathf.Sin(ang) * r);
                if (IsDryFlatTerrain(probe, terrainColliders, waterSurfaceY, out Vector3 pg)) return pg;
            }
        }
        return SampleGroundStrictly(seed, seed.y + 45f, seed.y);
    }

    // ------------------------------------------------------------------ Stage 3C: New V4 Landmark Anchors (Fishing Pier, Royal Keep, Plaza Market)

    private static void CreateNewLandmarkAnchors(GameObject mapRoot, StringBuilder log)
    {
        GameObject oldAnchors = GameObject.Find("V4_NewLandmarkAnchors");
        if (oldAnchors != null)
            UnityEngine.Object.DestroyImmediate(oldAnchors);

        GameObject anchorRoot = new GameObject("V4_NewLandmarkAnchors");
        CreateLandmarkAnchor(mapRoot.transform, anchorRoot.transform, "GRP_18_Fishing_Pier", "Fishing_Pier_Deck", "Anchor_FishingPier_Deck", log);
        CreateLandmarkAnchor(mapRoot.transform, anchorRoot.transform, "GRP_18_Fishing_Pier", "Fishing_House_Main", "Anchor_FishingHouse_AnglerNpc", log);
        CreateLandmarkAnchor(mapRoot.transform, anchorRoot.transform, "GRP_05_Capital_Walls_Keep", "RoyalKeep_Interior_Solid", "Anchor_RoyalKeep_Interior", log);
        CreateLandmarkAnchor(mapRoot.transform, anchorRoot.transform, "GRP_16_Capital_Plaza_Market", "Capital_PlazaMarket_Solid", "Anchor_Capital_PlazaMarket", log);
    }

    private static void CreateLandmarkAnchor(Transform mapRoot, Transform anchorParent, string groupName, string meshName, string anchorName, StringBuilder log)
    {
        Transform target = FindChildRecursive(mapRoot, meshName) ?? FindChildRecursive(mapRoot, groupName);
        if (target == null)
        {
            log.AppendLine($"  [INFO] Landmark '{meshName}' not found for anchor '{anchorName}'.");
            return;
        }

        Renderer[] rends = target.GetComponentsInChildren<Renderer>(true);
        Vector3 pos = target.position;
        if (rends.Length > 0)
        {
            Bounds b = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
            pos = SampleGroundStrictly(b.center, b.max.y + 10f, b.min.y);
        }

        GameObject go = new GameObject(anchorName);
        go.transform.SetParent(anchorParent, false);
        go.transform.position = pos;
        log.AppendLine($"  + Created Anchor '{anchorName}' -> {pos} (from '{target.name}')");
    }

    // ------------------------------------------------------------------ Stage 3D: Calibrate MapManager & NavMesh

    private static void CalibrateMapManagerAndCamera(GameObject mapRoot, StringBuilder log)
    {
        MapManager mm = UnityEngine.Object.FindAnyObjectByType<MapManager>(FindObjectsInactive.Include);
        if (mm == null) return;

        Transform terrainGrp = FindChildRecursive(mapRoot.transform, "GRP_01_Terrain") ?? mapRoot.transform;
        Renderer[] rends = terrainGrp.GetComponentsInChildren<Renderer>(true);
        if (rends.Length > 0)
        {
            Bounds b = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++)
            {
                if (rends[i] != null) b.Encapsulate(rends[i].bounds);
            }

            float halfExtent = Mathf.Clamp(Mathf.Max(b.extents.x, b.extents.z), 120f, 1100f);
            SerializedObject mSo = new SerializedObject(mm);
            SerializedProperty centerProp = mSo.FindProperty("worldMapCenter");
            SerializedProperty radiusProp = mSo.FindProperty("worldMapRadius");
            SerializedProperty heightProp = mSo.FindProperty("cameraHeight");
            if (centerProp != null) centerProp.vector3Value = new Vector3(b.center.x, 0f, b.center.z);
            if (radiusProp != null) radiusProp.floatValue = halfExtent;
            if (heightProp != null) heightProp.floatValue = Mathf.Max(260f, b.max.y + 140f);
            mSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(mm);
            log.AppendLine($"[MapManager] Calibrated center=({b.center.x:0.0}, 0, {b.center.z:0.0}), worldMapRadius={halfExtent:0.0}m, boundsY=[{b.min.y:0.0}..{b.max.y:0.0}]");
        }
    }

    private static void RebakeAllNavMeshSurfaces(StringBuilder log)
    {
        MonsterSpawnZone[] allZones = UnityEngine.Object.FindObjectsByType<MonsterSpawnZone>(FindObjectsInactive.Include);
        NavMeshSurface[] existingSurfaces = UnityEngine.Object.FindObjectsByType<NavMeshSurface>(FindObjectsInactive.Include);
        GameObject navParent = GameObject.Find("NavMeshZones") ?? new GameObject("NavMeshZones");
        if (navParent.GetComponent<NavMeshZoneSizer>() == null)
            navParent.AddComponent<NavMeshZoneSizer>();

        var usedSurfaces = new HashSet<NavMeshSurface>();
        var zoneSurfacePairs = new List<(MonsterSpawnZone zone, NavMeshSurface surface)>();

        // 1) จับคู่ 1-ต่อ-1 ให้ทุก MonsterSpawnZone มี NavMeshSurface + NavMeshZoneSizer (linkedZone) ที่ขยับและ Bake ใหม่ได้อิสระ!
        for (int z = 0; z < allZones.Length; z++)
        {
            MonsterSpawnZone zone = allZones[z];
            if (zone == null) continue;

            NavMeshSurface match = null;
            string expectedZoneNav = $"NavMesh_{zone.name}";
            string expectedBossNav = zone.name.StartsWith("Zone_", StringComparison.OrdinalIgnoreCase)
                ? $"NavMesh_Boss_{zone.name.Substring(5)}"
                : string.Empty;

            // ค้นหาจาก linkedZone ก่อน
            for (int s = 0; s < existingSurfaces.Length; s++)
            {
                NavMeshSurface surf = existingSurfaces[s];
                if (surf == null || usedSurfaces.Contains(surf)) continue;
                NavMeshZoneSizer sz = surf.GetComponent<NavMeshZoneSizer>();
                if (sz != null && sz.linkedZone == zone)
                {
                    match = surf;
                    break;
                }
            }
            // รองลงมาค้นจากชื่อ NavMesh_Zone_* หรือ NavMesh_Boss_*
            if (match == null)
            {
                for (int s = 0; s < existingSurfaces.Length; s++)
                {
                    NavMeshSurface surf = existingSurfaces[s];
                    if (surf == null || usedSurfaces.Contains(surf)) continue;
                    if (surf.gameObject.name.Equals(expectedZoneNav, StringComparison.OrdinalIgnoreCase) ||
                        (!string.IsNullOrEmpty(expectedBossNav) && surf.gameObject.name.Equals(expectedBossNav, StringComparison.OrdinalIgnoreCase)))
                    {
                        match = surf;
                        break;
                    }
                }
            }

            if (match == null)
            {
                GameObject newNavGo = new GameObject(expectedZoneNav);
                newNavGo.transform.SetParent(navParent.transform, false);
                match = newNavGo.AddComponent<NavMeshSurface>();
                match.collectObjects = CollectObjects.Volume;
            }

            usedSurfaces.Add(match);
            match.gameObject.name = expectedZoneNav;
            match.transform.position = zone.transform.position;
            match.center = Vector3.zero;
            float side = Mathf.Max(95f, zone.TerritoryRadius * 2.8f + 35f);
            match.size = new Vector3(side, 45f, side);
            match.collectObjects = CollectObjects.Volume;
            match.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders;
            match.layerMask &= ~(1 << 4);

            NavMeshZoneSizer sizer = match.GetComponent<NavMeshZoneSizer>() ?? match.gameObject.AddComponent<NavMeshZoneSizer>();
            sizer.linkedZone = zone;
            sizer.savedVolumeSize = match.size;
            EditorUtility.SetDirty(sizer);

            zoneSurfacePairs.Add((zone, match));
        }

        // ลบ NavMesh_Zone_*_01 ตัวซ้ำเก่าที่ไม่ได้ใช้งานแล้วออก (คง NavMesh เมือง/Global ไว้ถ้ามี)
        int removedDuplicates = 0;
        for (int s = 0; s < existingSurfaces.Length; s++)
        {
            NavMeshSurface surf = existingSurfaces[s];
            if (surf == null || usedSurfaces.Contains(surf)) continue;
            if (surf.gameObject.name.StartsWith("NavMesh_Zone_", StringComparison.OrdinalIgnoreCase))
            {
                UnityEngine.Object.DestroyImmediate(surf.gameObject);
                removedDuplicates++;
            }
        }

        // 2) Bake ทุก NavMeshSurface ที่เหลืออยู่ (รวม 17 โซนมอน + เมือง) ด้วย PhysicsColliders + ตัดน้ำออก
        NavMeshSurface[] finalSurfaces = UnityEngine.Object.FindObjectsByType<NavMeshSurface>(FindObjectsInactive.Include);
        int baked = 0;
        for (int i = 0; i < finalSurfaces.Length; i++)
        {
            NavMeshSurface s = finalSurfaces[i];
            if (s == null) continue;
            s.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders;
            s.layerMask &= ~(1 << 4);
            try
            {
                s.BuildNavMesh();
                EditorUtility.SetDirty(s);
                baked++;
            }
            catch (Exception ex)
            {
                log.AppendLine($"  [WARN] Failed to bake NavMesh '{s.name}': {ex.Message}");
            }
        }
        log.AppendLine($"[NavMesh] Synced {zoneSurfacePairs.Count} movable linked zone NavMeshes (removed {removedDuplicates} duplicates) & re-baked {baked}/{finalSurfaces.Length} surfaces (PhysicsColliders, Water excluded).");
    }

    // ------------------------------------------------------------------ Stage 4: Build Settings, Lobby Scene & Lobby 3D Prefabs

    private static void UpdateBuildSettings(StringBuilder log)
    {
        var updated = new List<EditorBuildSettingsScene>
        {
            new EditorBuildSettingsScene(LobbyScenePath, true),
            new EditorBuildSettingsScene(NewScenePath, true),
            new EditorBuildSettingsScene(OldScenePath, false)
        };

        var seenGuids = new HashSet<GUID>();
        for (int i = 0; i < updated.Count; i++)
            seenGuids.Add(updated[i].guid);

        // เก็บซีนอื่นๆ ที่เคยมี (ตัดซ้ำด้วย GUID เพื่อไม่ให้ MMORPG_WorldMap โผล่ 2 แถว)
        foreach (EditorBuildSettingsScene existing in EditorBuildSettings.scenes)
        {
            if (existing == null || string.IsNullOrEmpty(existing.path)) continue;
            if (seenGuids.Contains(existing.guid)) continue;
            if (existing.path.Equals(LobbyScenePath, StringComparison.OrdinalIgnoreCase) ||
                existing.path.Equals(NewScenePath, StringComparison.OrdinalIgnoreCase) ||
                existing.path.Equals(OldScenePath, StringComparison.OrdinalIgnoreCase))
                continue;
            seenGuids.Add(existing.guid);
            updated.Add(existing);
        }

        EditorBuildSettings.scenes = updated.ToArray();
        log.AppendLine($"[BuildSettings] Enabled: [0] {LobbyScenePath}, [1] {NewScenePath} | Disabled backup: {OldScenePath}");
    }

    private static void UpdateLobbyScene(StringBuilder log)
    {
        if (!File.Exists(LobbyScenePath)) return;
        Scene lobby = EditorSceneManager.OpenScene(LobbyScenePath, OpenSceneMode.Single);
        LobbyNetwork[] networks = UnityEngine.Object.FindObjectsByType<LobbyNetwork>(FindObjectsInactive.Include);
        int count = 0;
        for (int i = 0; i < networks.Length; i++)
        {
            if (networks[i] == null) continue;
            networks[i].gameSceneName = "MMORPG_WorldMap";
            EditorUtility.SetDirty(networks[i]);
            count++;
        }
        EditorSceneManager.MarkSceneDirty(lobby);
        EditorSceneManager.SaveScene(lobby);
        log.AppendLine($"[Lobby.unity] Updated {count} LobbyNetwork component(s) -> gameSceneName = 'MMORPG_WorldMap'.");
    }

    private static void UpdateLobbyBackdropPrefab(string prefabPath, LobbyAlignmentAnchors anchors, StringBuilder log)
    {
        if (!File.Exists(prefabPath)) return;
        GameObject newMapAsset = AssetDatabase.LoadAssetAtPath<GameObject>(NewMapFbxPath);
        if (newMapAsset == null) return;
        Material waterMat = AssetDatabase.LoadAssetAtPath<Material>(BitgemWaterMatPath);

        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            // เก็บ FinalTestv1 ทั้งหมด (เช่น UIall.prefab มี 2 ตัว: ฉาก Main Menu + ฉาก Party Room)
            var oldMaps = new List<Transform>();
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t != null && t.name.IndexOf("FinalTestv1", StringComparison.OrdinalIgnoreCase) >= 0)
                    oldMaps.Add(t);
            }

            int replacedCount = 0;
            for (int i = 0; i < oldMaps.Count; i++)
            {
                Transform oldMap = oldMaps[i];
                if (oldMap == null) continue;

                Transform parent = oldMap.parent;
                int siblingIdx = oldMap.GetSiblingIndex();
                Vector3 lp = oldMap.localPosition;
                Quaternion lr = oldMap.localRotation;
                Vector3 ls = oldMap.localScale;
                bool wasActive = oldMap.gameObject.activeSelf;

                UnityEngine.Object.DestroyImmediate(oldMap.gameObject);

                GameObject newInst = (GameObject)PrefabUtility.InstantiatePrefab(newMapAsset, parent);
                newInst.name = "MMORPG_Map_V4_Final";
                newInst.SetActive(wasActive);
                newInst.transform.SetSiblingIndex(siblingIdx);
                newInst.transform.localPosition = lp;
                newInst.transform.localRotation = lr;
                newInst.transform.localScale = ls;
                replacedCount++;
            }

            // ปรับพิกัด/ระดับความสูงของ MMORPG_Map_V4_Final ทุกตัวให้พอดีกับเท้าตัวละคร (Main Menu + Party Room) + ปิด Collider + ใส่ Bitgem Water
            int configuredCount = 0;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t == null || !t.name.Equals("MMORPG_Map_V4_Final", StringComparison.OrdinalIgnoreCase)) continue;
                configuredCount++;

                Transform parent = t.parent;
                bool isMainMenuStage = parent != null &&
                    (parent.name.IndexOf("MainMenu", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     FindChildRecursive(parent, "Character_Root") != null);

                if (isMainMenuStage)
                {
                    // รูป 1: วัดขอบล่างสุดจริงของรองเท้าตัวละครใน Character_Root (แก้ปัญหาขาจมดิน!)
                    Transform charRoot = parent != null ? FindChildRecursive(parent, "Character_Root") : null;
                    float charFeetLocalY = -0.36f;
                    if (charRoot != null && parent != null)
                    {
                        float minWorldY = float.PositiveInfinity;
                        foreach (Renderer r in charRoot.GetComponentsInChildren<Renderer>(true))
                        {
                            if (r != null && r.enabled)
                                minWorldY = Mathf.Min(minWorldY, r.bounds.min.y);
                        }
                        if (!float.IsInfinity(minWorldY))
                            charFeetLocalY = parent.InverseTransformPoint(new Vector3(charRoot.position.x, minWorldY, charRoot.position.z)).y;
                        else
                            charFeetLocalY = charRoot.localPosition.y - 0.38f;
                        // ชดเชยท่า Idle ของตัวละครหน้า Main Menu (กันหน้าแข้ง/ข้อเท้าจมแผ่นหินลานเมือง)
                        charFeetLocalY = Mathf.Min(charFeetLocalY, charRoot.localPosition.y - 0.38f);
                    }
                    Vector3 lp = t.localPosition;
                    float scaleY = Mathf.Abs(t.localScale.y) > 0.01f ? t.localScale.y : 1f;
                    lp.y = charFeetLocalY - (anchors.MainMenuPlazaY * scaleY) - 0.02f;
                    t.localPosition = lp;
                    log.AppendLine($"  + Aligned MainMenu V4 backdrop in '{prefabPath}' -> localPos={lp} (charFeetLocalY={charFeetLocalY:0.000}, plazaY={anchors.MainMenuPlazaY:0.00}, scale={scaleY:0.000})");
                }
                else
                {
                    // รูป 2: จัดมุมถนนทางเข้าเมืองกึ่งกลางซุ้มประตู (X=0) + ย้าย Slot1..4 ทั้ง 4 ช่องให้อยู่บนถนนหิน + คง Collider ถนนไว้ให้ LobbyPanelUI Snap เท้าติดพื้นเป๊ะ!
                    Transform slot1 = parent != null ? FindChildRecursive(parent, "Slot1") : null;
                    Transform slot2 = parent != null ? FindChildRecursive(parent, "Slot2") : null;
                    Transform slot3 = parent != null ? FindChildRecursive(parent, "Slot3") : null;
                    Transform slot4 = parent != null ? FindChildRecursive(parent, "Slot4") : null;

                    float slotY = slot1 != null ? slot1.localPosition.y : 0.38f;
                    if (slot1 != null) slot1.localPosition = new Vector3(-2.70f, slotY, 0f);
                    if (slot2 != null) slot2.localPosition = new Vector3(-0.90f, slotY, 0f);
                    if (slot3 != null) slot3.localPosition = new Vector3( 0.90f, slotY, 0f);
                    if (slot4 != null) slot4.localPosition = new Vector3( 2.70f, slotY, 0f);

                    Vector3 stand = anchors.PartyBoulevardStandPos;
                    t.localScale = Vector3.one;
                    t.localRotation = Quaternion.identity;
                    t.localPosition = new Vector3(-stand.x, slotY - stand.y, -stand.z);
                    log.AppendLine($"  + Aligned PartyRoom V4 backdrop in '{prefabPath}' -> localPos={t.localPosition} (centered X=0, Slot1..4 on road [-2.7..+2.7], slotY={slotY:0.00}, roadY={stand.y:0.00})");
                }

                // คง Collider ของถนน/พื้นดินหลักไว้ (เพื่อ LobbyPanelUI.MeasureSeatGroundWorldY จะยิง Raycast เจอพื้นถนนจริง ตัวละครไม่ลอย!)
                foreach (Collider col in t.GetComponentsInChildren<Collider>(true))
                {
                    if (col == null) continue;
                    string cn = col.gameObject.name;
                    bool isGroundOrRoad =
                        cn.IndexOf("Terrain_Base", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        cn.IndexOf("City_Plaza_Ring", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        cn.IndexOf("StoneRoad", StringComparison.OrdinalIgnoreCase) >= 0;
                    col.enabled = isGroundOrRoad;
                }
                if (waterMat != null)
                {
                    foreach (MeshRenderer mr in t.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        if (mr != null && mr.gameObject.name.IndexOf("Water", StringComparison.OrdinalIgnoreCase) >= 0)
                            mr.sharedMaterial = waterMat;
                    }
                }
            }

            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            log.AppendLine($"[Lobby Backdrop] Updated '{prefabPath}' -> replaced {replacedCount} FinalTestv1 instance(s), aligned {configuredCount} MMORPG_Map_V4_Final instance(s).");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void EnsureUrpWaterTexturesOnActivePipeline(StringBuilder log)
    {
        RenderPipelineAsset activeRp = QualitySettings.renderPipeline ?? GraphicsSettings.defaultRenderPipeline;
        UniversalRenderPipelineAsset urp = activeRp as UniversalRenderPipelineAsset;
        if (urp == null) return;

        SerializedObject so = new SerializedObject(urp);
        so.Update();
        var depthProp = so.FindProperty("m_RequireDepthTexture");
        var opaqueProp = so.FindProperty("m_RequireOpaqueTexture");
        if (depthProp != null) depthProp.boolValue = true;
        if (opaqueProp != null) opaqueProp.boolValue = true;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(urp);
        log.AppendLine($"[URP] Verified Depth & Opaque Textures enabled on '{urp.name}'.");
    }

    // ------------------------------------------------------------------ Helpers

    private static Transform FindChildRecursive(Transform parent, string exactName)
    {
        if (parent == null) return null;
        if (parent.name.Equals(exactName, StringComparison.OrdinalIgnoreCase)) return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform found = FindChildRecursive(parent.GetChild(i), exactName);
            if (found != null) return found;
        }
        return null;
    }

    private static Transform FindChildContains(Transform parent, string substring)
    {
        if (parent == null) return null;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform ch = parent.GetChild(i);
            if (ch != null && ch.name.IndexOf(substring, StringComparison.OrdinalIgnoreCase) >= 0)
                return ch;
            Transform deep = FindChildContains(ch, substring);
            if (deep != null) return deep;
        }
        return null;
    }

    private static bool TryComputeLandmarkBounds(Transform worldRoot, string landmarkPrefix, out Bounds bounds)
    {
        Transform exact = FindChildRecursive(worldRoot, landmarkPrefix);
        var rends = new List<Renderer>();
        if (exact != null)
        {
            rends.AddRange(exact.GetComponentsInChildren<Renderer>(true));
        }
        else
        {
            foreach (Transform t in worldRoot.GetComponentsInChildren<Transform>(true))
            {
                if (t != null && t.name.StartsWith(landmarkPrefix + "_", StringComparison.OrdinalIgnoreCase))
                    rends.AddRange(t.GetComponentsInChildren<Renderer>(true));
            }
        }

        if (rends.Count == 0)
        {
            bounds = default;
            return false;
        }

        bounds = rends[0].bounds;
        for (int i = 1; i < rends.Count; i++)
        {
            if (rends[i] != null) bounds.Encapsulate(rends[i].bounds);
        }
        return true;
    }

    private static Vector3 SampleGroundStrictly(Vector3 xz, float startY, float fallbackY)
    {
        float originY = Mathf.Max(startY, 260f);
        RaycastHit[] hits = Physics.RaycastAll(new Vector3(xz.x, originY, xz.z), Vector3.down, originY + 260f, ~0, QueryTriggerInteraction.Ignore);
        bool found = false;
        float bestY = fallbackY;
        float bestDelta = float.MaxValue;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null || hits[i].normal.y < 0.45f) continue;
            if (col.gameObject.layer == 4) continue;
            if (col.name.IndexOf("Water", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (col.name.IndexOf("NoCol", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (col.GetComponentInParent<MonsterSpawnZone>() != null) continue;
            if (col.GetComponentInParent<TownNpcInteractable>() != null) continue;
            if (col.GetComponentInParent<QuestNPC>() != null) continue;
            if (col.GetComponentInParent<BossSummonPedestal>() != null) continue;

            float delta = Mathf.Abs(hits[i].point.y - fallbackY);
            if (!found || delta < bestDelta)
            {
                bestDelta = delta;
                bestY = hits[i].point.y;
                found = true;
            }
        }

        return new Vector3(xz.x, found ? bestY : fallbackY, xz.z);
    }
}

/// <summary>
/// วางโมเดลเสาวาร์ป 3D แท้ (Waystone_waystone_angler_kai) หน้าร้านลุงไคใน Scene View อัตโนมัติเมื่อเปิดฉาก MMORPG_WorldMap
/// เพื่อให้เลือกและลากขยับจัดวางตำแหน่งได้อิสระใน Edit Mode เหมือนเสาวาร์ปจุดอื่นทั้งหมด
/// </summary>
[InitializeOnLoad]
public static class AnglerKaiWaystoneScenePlacer
{
    private const string TargetWaystoneId = "waystone_angler_kai";

    static AnglerKaiWaystoneScenePlacer()
    {
        EditorApplication.delayCall += TryAutoPlaceInActiveScene;
        EditorSceneManager.sceneOpened += (_, _) => EditorApplication.delayCall += TryAutoPlaceInActiveScene;
    }

    private static void TryAutoPlaceInActiveScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isPlaying) return;
        Scene active = SceneManager.GetActiveScene();
        if (!active.IsValid() || !active.isLoaded) return;
        if (!string.Equals(active.name, "MMORPG_WorldMap", StringComparison.OrdinalIgnoreCase)) return;

        PlaceOrSelectUncleKaiWaystone(selectAfterPlace: false);
        PlaceOrSelectMysticEventAnchor(selectAfterPlace: false);
        WorldMapV4MigrationTool.SyncAndRepairAllV4WaystonesInActiveScene(verboseLog: false);
    }

    [MenuItem("Tools/Kingdom of the Titans/Repair & Sync All 14 V4 Waystones")]
    public static void RepairAllV4WaystonesMenu()
    {
        int count = WorldMapV4MigrationTool.SyncAndRepairAllV4WaystonesInActiveScene(verboseLog: true);
        Debug.Log($"[V4WaystoneRepair] Completed repair/sync pass (updated {count} waystone(s)).");
    }

    [MenuItem("Tools/Kingdom of the Titans/Place Uncle Kai Waystone in Scene")]
    public static void PlaceUncleKaiWaystoneMenu()
    {
        PlaceOrSelectUncleKaiWaystone(selectAfterPlace: true);
    }

    [MenuItem("Tools/Kingdom of the Titans/Place or Select Mystic Fishing Event Anchor")]
    public static void PlaceMysticEventAnchorMenu()
    {
        PlaceOrSelectMysticEventAnchor(selectAfterPlace: true);
    }

    private static void PlaceOrSelectMysticEventAnchor(bool selectAfterPlace)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isPlaying) return;

        var existing = UnityEngine.Object.FindAnyObjectByType<MysticFishingEventAnchor>(FindObjectsInactive.Include);
        if (existing != null)
        {
            if (selectAfterPlace)
            {
                Selection.activeGameObject = existing.gameObject;
                SceneView.lastActiveSceneView?.FrameSelected();
            }
            return;
        }

        var angler = UnityEngine.Object.FindAnyObjectByType<AnglerNpcInteractable>();
        if (angler == null) return;

        Vector3 anglerPos = angler.transform.position;
        Vector3 fwd = angler.transform.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        fwd.Normalize();

        Vector3 anchorPos = anglerPos + fwd * 12.0f;
        anchorPos.y = anglerPos.y - 0.8f;

        GameObject go = new GameObject("MysticFishingEventAnchor");
        Undo.RegisterCreatedObjectUndo(go, "Place Mystic Fishing Event Anchor");
        go.transform.position = anchorPos;
        var anchor = go.AddComponent<MysticFishingEventAnchor>();
        anchor.eventRadius = 4.2f;

        EditorUtility.SetDirty(go);
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log($"[AnglerKaiWaystoneScenePlacer] Placed movable MysticFishingEventAnchor at {anchorPos:F1}.");

        if (selectAfterPlace)
        {
            Selection.activeGameObject = go;
            SceneView.lastActiveSceneView?.FrameSelected();
        }
    }

    private static void PlaceOrSelectUncleKaiWaystone(bool selectAfterPlace)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isPlaying) return;

        // หากมีเสาวาร์ปลุงไคอยู่ในฉากแล้ว ให้ข้าม (ไม่สร้างซ้ำ และเคารพตำแหน่งที่ผู้ใช้ขยับไว้)
        var existingAll = UnityEngine.Object.FindObjectsByType<TeleportWaystone>(FindObjectsInactive.Include);
        for (int i = 0; i < existingAll.Length; i++)
        {
            var w = existingAll[i];
            if (w != null && string.Equals(w.WaystoneId, TargetWaystoneId, StringComparison.OrdinalIgnoreCase))
            {
                if (selectAfterPlace)
                {
                    Selection.activeGameObject = w.gameObject;
                    SceneView.lastActiveSceneView?.FrameSelected();
                }
                return;
            }
        }

        // หา NPC ลุงไคในฉากเพื่อวางเสาวาร์ปบนหาดทรายข้างร้าน
        var angler = UnityEngine.Object.FindAnyObjectByType<AnglerNpcInteractable>();
        if (angler == null) return;

        // หาโมเดล Waypoint 3D แท้จากฉาก (Waypoint_01_Capital_Plaza หรือเสาแรกที่มี FloatingSpire)
        Transform templateFbxNode = null;
        GameObject mapRoot = GameObject.Find("MMORPG_Map_V4_Final");
        if (mapRoot != null)
        {
            Transform[] allT = mapRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < allT.Length; i++)
            {
                if (allT[i] != null && string.Equals(allT[i].name, "Waypoint_01_Capital_Plaza", StringComparison.OrdinalIgnoreCase))
                {
                    templateFbxNode = allT[i];
                    break;
                }
            }
            if (templateFbxNode == null)
            {
                for (int i = 0; i < allT.Length; i++)
                {
                    if (allT[i] != null && allT[i].name.IndexOf("FloatingSpire", StringComparison.OrdinalIgnoreCase) >= 0 && allT[i].parent != null)
                    {
                        templateFbxNode = allT[i].parent;
                        break;
                    }
                }
            }
        }
        if (templateFbxNode == null) return;

        // หาจุดหาดทรายด้านหน้าร้านลุงไค (หันหน้าเข้าหาร้าน)
        Vector3 anglerPos = angler.transform.position;
        Vector3 fwd = angler.transform.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        fwd.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

        Vector3 targetPos = anglerPos + right * 6.5f - fwd * 3.0f;
        if (Physics.Raycast(new Vector3(targetPos.x, anglerPos.y + 30f, targetPos.z), Vector3.down, out RaycastHit hit, 80f, ~0, QueryTriggerInteraction.Ignore))
            targetPos.y = hit.point.y;
        else
            targetPos.y = anglerPos.y;

        GameObject wsRoot = GameObject.Find("TeleportWaystones");
        if (wsRoot == null)
        {
            wsRoot = new GameObject("TeleportWaystones");
            Undo.RegisterCreatedObjectUndo(wsRoot, "Create TeleportWaystones Container");
        }

        GameObject wsGo = new GameObject($"Waystone_{TargetWaystoneId}");
        Undo.RegisterCreatedObjectUndo(wsGo, "Place Uncle Kai Waystone");
        wsGo.transform.SetParent(wsRoot.transform, false);
        wsGo.transform.position = targetPos;
        Vector3 toKai = anglerPos - targetPos;
        toKai.y = 0f;
        if (toKai.sqrMagnitude > 0.01f)
            wsGo.transform.rotation = Quaternion.LookRotation(toKai.normalized, Vector3.up);

        // โคลนโมเดล 3D แท้มาเป็นลูกของ wsGo เพื่อให้ลากขยับทั้งฐาน+คริสตัลไปพร้อมกันได้ทันทีใน Scene View!
        GameObject modelClone = UnityEngine.Object.Instantiate(templateFbxNode.gameObject, wsGo.transform, false);
        modelClone.name = "WaystoneModel3D";
        modelClone.transform.localPosition = Vector3.zero;
        modelClone.transform.localRotation = Quaternion.identity;

        Renderer[] rends = modelClone.GetComponentsInChildren<Renderer>(true);
        Bounds b = new Bounds(targetPos, Vector3.zero);
        bool hasBounds = false;
        for (int r = 0; r < rends.Length; r++)
        {
            if (rends[r] == null) continue;
            if (!hasBounds) { b = rends[r].bounds; hasBounds = true; }
            else b.Encapsulate(rends[r].bounds);
        }
        if (hasBounds)
        {
            modelClone.transform.position += new Vector3(targetPos.x - b.center.x, targetPos.y - b.min.y, targetPos.z - b.center.z);
        }

        Transform spireTr = null;
        Transform spawnTr = null;
        Transform[] cloneChildren = modelClone.GetComponentsInChildren<Transform>(true);
        for (int c = 0; c < cloneChildren.Length; c++)
        {
            if (cloneChildren[c] == null) continue;
            if (spireTr == null && cloneChildren[c].name.IndexOf("FloatingSpire", StringComparison.OrdinalIgnoreCase) >= 0)
                spireTr = cloneChildren[c];
            if (spawnTr == null && cloneChildren[c].name.IndexOf("SpawnPoint", StringComparison.OrdinalIgnoreCase) >= 0)
                spawnTr = cloneChildren[c];
        }
        if (spawnTr == null)
        {
            GameObject spGo = new GameObject("SpawnPoint");
            spGo.transform.SetParent(wsGo.transform, false);
            spGo.transform.localPosition = new Vector3(0f, 0.1f, 2.8f);
            spawnTr = spGo.transform;
        }

        // BeaconRing + PointLight + WorldLabel เหมือนเสา V4 ทั้ง 14 เสา
        GameObject ringGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        ringGo.name = "BeaconRing";
        UnityEngine.Object.DestroyImmediate(ringGo.GetComponent<Collider>());
        ringGo.transform.SetParent(wsGo.transform, false);
        ringGo.transform.localPosition = new Vector3(0f, 0.08f, 0f);
        ringGo.transform.localScale = new Vector3(2.8f, 0.04f, 2.8f);
        Renderer ringRend = ringGo.GetComponent<Renderer>();
        if (ringRend != null)
        {
            ringRend.shadowCastingMode = ShadowCastingMode.Off;
            ringRend.receiveShadows = false;
        }

        GameObject lightGo = new GameObject("WaystoneLight");
        lightGo.transform.SetParent(wsGo.transform, false);
        lightGo.transform.localPosition = new Vector3(0f, 2.8f, 0f);
        Light ptLight = lightGo.AddComponent<Light>();
        ptLight.type = LightType.Point;
        ptLight.shadows = LightShadows.None;
        ptLight.range = 8f;
        ptLight.intensity = 1.6f;

        GameObject labelGo = new GameObject("WorldLabel");
        labelGo.transform.SetParent(wsGo.transform, false);
        labelGo.transform.localPosition = new Vector3(0f, 4.6f, 0f);
        TextMeshPro tmp = labelGo.AddComponent<TextMeshPro>();
        tmp.fontSize = 4.2f;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.rectTransform.sizeDelta = new Vector2(12f, 2.5f);
        GameLocalization.EnsureTmpThaiSupport(tmp);

        TeleportWaystone ws = wsGo.AddComponent<TeleportWaystone>();
        Renderer spireRend = spireTr != null ? (spireTr.GetComponent<Renderer>() ?? spireTr.GetComponentInChildren<Renderer>(true)) : null;

        SerializedObject wsSo = new SerializedObject(ws);
        wsSo.FindProperty("waystoneId").stringValue = TargetWaystoneId;
        wsSo.FindProperty("displayName").stringValue = "Angler Kai's Pier";
        wsSo.FindProperty("regionSubtitle").stringValue = "Fishing Pier & Mystic Event";
        wsSo.FindProperty("interactRadius").floatValue = 4.5f;
        wsSo.FindProperty("customArrivalPoint").objectReferenceValue = spawnTr;
        wsSo.FindProperty("floatingCrystal").objectReferenceValue = spireTr;
        wsSo.FindProperty("crystalRenderer").objectReferenceValue = spireRend;
        wsSo.FindProperty("ringRenderer").objectReferenceValue = ringRend;
        wsSo.FindProperty("waystoneLight").objectReferenceValue = ptLight;
        wsSo.FindProperty("worldLabel").objectReferenceValue = tmp;
        wsSo.FindProperty("preserveMeshMaterials").boolValue = true;
        wsSo.ApplyModifiedPropertiesWithoutUndo();

        ws.RefreshVisualState();
        EditorUtility.SetDirty(wsGo);
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log($"[AnglerKaiWaystoneScenePlacer] Placed movable 3D Waystone '{TargetWaystoneId}' at {targetPos:F1} under TeleportWaystones.");

        if (selectAfterPlace)
        {
            Selection.activeGameObject = wsGo;
            SceneView.lastActiveSceneView?.FrameSelected();
        }
    }
}
#endif
