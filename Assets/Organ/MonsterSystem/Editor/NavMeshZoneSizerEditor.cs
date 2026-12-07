#if UNITY_EDITOR
using System;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Custom Inspector &amp; Interactive Scene-View Box Handle Editor for <see cref="NavMeshZoneSizer"/>:
///   - Select ANY NavMesh_Zone_* or NavMesh_Boss_* -> drag cyan box handles in Scene View OR use Thai sliders/buttons (+10m/+20m/+50m) + 1-click Bake!
///   - Select the parent 'NavMeshZones' -> bulk-expand ALL zones at once or Bake ALL NavMesh surfaces in 1 click!
/// </summary>
[CustomEditor(typeof(NavMeshZoneSizer))]
[CanEditMultipleObjects]
public class NavMeshZoneSizerEditor : Editor
{
    private readonly BoxBoundsHandle _boundsHandle = new BoxBoundsHandle();

    private void OnEnable()
    {
        _boundsHandle.handleColor = new Color(0.18f, 0.92f, 1.0f, 1f);
        _boundsHandle.wireframeColor = new Color(0.18f, 0.92f, 1.0f, 0.85f);
    }

    public override void OnInspectorGUI()
    {
        NavMeshZoneSizer sizer = (NavMeshZoneSizer)target;
        NavMeshSurface singleSurface = sizer.GetComponent<NavMeshSurface>();

        if (singleSurface != null)
        {
            DrawSingleZoneInspector(sizer, singleSurface);
        }
        else
        {
            DrawGroupParentInspector(sizer);
        }
    }

    private void DrawSingleZoneInspector(NavMeshZoneSizer sizer, NavMeshSurface surface)
    {
        if (surface.collectObjects != CollectObjects.Volume)
        {
            EditorGUILayout.HelpBox("โซนนี้ยังไม่ได้ตั้ง Collect Objects = Volume (กดปุ่มด้านล่างเพื่อเปิดโหมดปรับความกว้างได้ทันที)", MessageType.Warning);
            if (GUILayout.Button("เปลี่ยนเป็น Volume Mode เพื่อปรับความกว้าง", GUILayout.Height(28)))
            {
                Undo.RecordObject(surface, "Switch NavMeshSurface to Volume");
                surface.collectObjects = CollectObjects.Volume;
                if (surface.size.x < 10f) surface.size = sizer.savedVolumeSize;
                EditorUtility.SetDirty(surface);
            }
            return;
        }

        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField($"ปรับความกว้าง NavMesh: {sizer.gameObject.name}", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("ลากขอบกล่องสีฟ้าในหน้าต่าง Scene View เพื่อขยาย/หดได้ทันที!", EditorStyles.miniLabel);
        EditorGUILayout.EndVertical();

        EditorGUILayout.Space(4);

        EditorGUI.BeginChangeCheck();
        bool linkXZ = EditorGUILayout.Toggle("ลิงก์ กว้าง (X) = ยาว (Z)", sizer.linkWidthAndDepth);
        bool lockSize = EditorGUILayout.Toggle("ล็อกขนาดนี้ไว้ (กัน Builder ทับ)", sizer.lockCustomSize);
        bool autoBake = EditorGUILayout.Toggle("Bake อัตโนมัติเมื่อปล่อยเมาส์", sizer.autoBakeOnHandleRelease);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(sizer, "Toggle NavMeshZoneSizer Options");
            sizer.linkWidthAndDepth = linkXZ;
            sizer.lockCustomSize = lockSize;
            sizer.autoBakeOnHandleRelease = autoBake;
            EditorUtility.SetDirty(sizer);
        }

        EditorGUILayout.Space(6);

        Vector3 curSize = surface.size;
        EditorGUI.BeginChangeCheck();
        float newX = EditorGUILayout.Slider("ความกว้าง (Width X เมตร)", curSize.x, 12f, 400f);
        float newZ = sizer.linkWidthAndDepth
            ? newX
            : EditorGUILayout.Slider("ความยาว (Depth Z เมตร)", curSize.z, 12f, 400f);
        float newY = EditorGUILayout.Slider("ความสูง (Height Y เมตร)", curSize.y, 6f, 120f);
        Vector3 newCenter = EditorGUILayout.Vector3Field("จุดศูนย์กลาง (Center Offset)", surface.center);

        if (EditorGUI.EndChangeCheck())
        {
            ApplySizeToSurface(sizer, surface, new Vector3(newX, newY, newZ), newCenter);
        }

        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("ปุ่มขยายความกว้างด่วน (Quick Expand):", EditorStyles.boldLabel);
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("-10m")) ApplySizeToSurface(sizer, surface, new Vector3(Mathf.Max(12f, curSize.x - 10f), curSize.y, Mathf.Max(12f, curSize.z - 10f)), surface.center);
        if (GUILayout.Button("+10m")) ApplySizeToSurface(sizer, surface, new Vector3(curSize.x + 10f, curSize.y, curSize.z + 10f), surface.center);
        if (GUILayout.Button("+20m")) ApplySizeToSurface(sizer, surface, new Vector3(curSize.x + 20f, curSize.y, curSize.z + 20f), surface.center);
        if (GUILayout.Button("+50m")) ApplySizeToSurface(sizer, surface, new Vector3(curSize.x + 50f, curSize.y, curSize.z + 50f), surface.center);
        if (GUILayout.Button("×1.5")) ApplySizeToSurface(sizer, surface, new Vector3(curSize.x * 1.5f, curSize.y, curSize.z * 1.5f), surface.center);
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space(4);
        EditorGUI.BeginChangeCheck();
        MonsterSpawnZone newLinked = (MonsterSpawnZone)EditorGUILayout.ObjectField(
            new GUIContent("โซนมอนสเตอร์ที่ผูกอยู่ (Linked Zone)", "เชื่อมกับ MonsterSpawnZone เพื่อให้ซิงก์ตำแหน่งและ Bake ใหม่ได้ในปุ่มเดียว"),
            sizer.linkedZone, typeof(MonsterSpawnZone), allowSceneObjects: true);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(sizer, "Assign Linked MonsterSpawnZone");
            sizer.linkedZone = newLinked;
            EditorUtility.SetDirty(sizer);
        }

        if (sizer.linkedZone != null)
        {
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("ดึง NavMesh ตามโซนมอน", GUILayout.Height(24)))
            {
                Undo.RecordObject(surface.transform, "Snap NavMesh to Linked Zone");
                surface.transform.position = sizer.linkedZone.transform.position;
                surface.center = Vector3.zero;
                BakeSafe(surface);
            }
            if (GUILayout.Button("ย้ายโซนมอนมาตรง NavMesh", GUILayout.Height(24)))
            {
                Undo.RecordObject(sizer.linkedZone.transform, "Move Zone to NavMesh");
                sizer.linkedZone.transform.position = surface.transform.position + surface.center;
                EditorUtility.SetDirty(sizer.linkedZone);
                BakeSafe(surface);
            }
            EditorGUILayout.EndHorizontal();
        }

        EditorGUILayout.Space(8);
        GUI.backgroundColor = new Color(0.28f, 0.85f, 0.55f);
        if (GUILayout.Button("Bake NavMesh โซนนี้ทันที (Rebake Now)", GUILayout.Height(34)))
        {
            BakeSafe(surface);
            Debug.Log($"[NavMeshZoneSizer] Rebaked '{sizer.gameObject.name}' (Size={surface.size}).");
        }
        GUI.backgroundColor = Color.white;
    }

    public static void BakeSafe(NavMeshSurface surface)
    {
        if (surface == null) return;
        surface.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders;
        surface.layerMask &= ~(1 << 4); // ห้าม Bake บน Layer น้ำ
        surface.BuildNavMesh();
        EditorUtility.SetDirty(surface);
        SceneView.RepaintAll();
    }

    private void DrawGroupParentInspector(NavMeshZoneSizer parentSizer)
    {
        NavMeshSurface[] childSurfaces = parentSizer.GetComponentsInChildren<NavMeshSurface>(includeInactive: true);

        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField($"ศูนย์ควบคุมขนาด NavMeshZones ({childSurfaces.Length} โซน)", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("ขยายความกว้างทุกโซนพร้อมกัน หรือคลิกที่แต่ละโซนด้านล่างเพื่อลากปรับแยกใน Scene View", EditorStyles.miniLabel);
        EditorGUILayout.EndVertical();

        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("ขยาย/หด ความกว้าง (X & Z) ทุกโซนพร้อมกัน:", EditorStyles.boldLabel);
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("-10m ทุกโซน", GUILayout.Height(26))) AdjustAllChildSurfaces(childSurfaces, deltaXZ: -10f, multXZ: 1f);
        if (GUILayout.Button("+10m ทุกโซน", GUILayout.Height(26))) AdjustAllChildSurfaces(childSurfaces, deltaXZ: 10f, multXZ: 1f);
        if (GUILayout.Button("+25m ทุกโซน", GUILayout.Height(26))) AdjustAllChildSurfaces(childSurfaces, deltaXZ: 25f, multXZ: 1f);
        if (GUILayout.Button("×1.25 ทุกโซน", GUILayout.Height(26))) AdjustAllChildSurfaces(childSurfaces, deltaXZ: 0f, multXZ: 1.25f);
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space(6);
        GUI.backgroundColor = new Color(0.32f, 0.72f, 1.0f);
        if (GUILayout.Button("ดึง NavMesh ทุกโซนตามตำแหน่งมอน + Bake ใหม่ทั้งหมด", GUILayout.Height(32)))
        {
            int synced = 0;
            for (int i = 0; i < childSurfaces.Length; i++)
            {
                NavMeshSurface s = childSurfaces[i];
                if (s == null) continue;
                NavMeshZoneSizer cs = s.GetComponent<NavMeshZoneSizer>();
                if (cs != null && cs.linkedZone != null)
                {
                    Undo.RecordObject(s.transform, "Sync NavMesh to Linked Zone");
                    s.transform.position = cs.linkedZone.transform.position;
                    s.center = Vector3.zero;
                    synced++;
                }
                BakeSafe(s);
            }
            Debug.Log($"[NavMeshZoneSizer] Synced {synced} linked zones & rebaked all {childSurfaces.Length} NavMeshSurface zones.");
        }

        EditorGUILayout.Space(4);
        GUI.backgroundColor = new Color(0.28f, 0.85f, 0.55f);
        if (GUILayout.Button($"Bake NavMesh ใหม่ทั้งหมด ({childSurfaces.Length} โซน)", GUILayout.Height(34)))
        {
            int baked = 0;
            for (int i = 0; i < childSurfaces.Length; i++)
            {
                if (childSurfaces[i] == null) continue;
                BakeSafe(childSurfaces[i]);
                baked++;
            }
            Debug.Log($"[NavMeshZoneSizer] Rebaked all {baked} NavMeshSurface zones under '{parentSizer.name}'.");
        }
        GUI.backgroundColor = Color.white;

        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("รายการแต่ละโซน (ปรับขนาดตรงนี้ได้ทันที):", EditorStyles.boldLabel);
        for (int i = 0; i < childSurfaces.Length; i++)
        {
            NavMeshSurface s = childSurfaces[i];
            if (s == null) continue;
            NavMeshZoneSizer cs = s.GetComponent<NavMeshZoneSizer>();
            if (cs == null) cs = Undo.AddComponent<NavMeshZoneSizer>(s.gameObject);

            EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
            if (GUILayout.Button(s.gameObject.name, EditorStyles.label, GUILayout.Width(175)))
            {
                Selection.activeGameObject = s.gameObject;
                SceneView.FrameLastActiveSceneView();
            }

            EditorGUI.BeginChangeCheck();
            float w = EditorGUILayout.FloatField(s.size.x, GUILayout.Width(54));
            GUILayout.Label("×", GUILayout.Width(12));
            float d = EditorGUILayout.FloatField(s.size.z, GUILayout.Width(54));
            if (EditorGUI.EndChangeCheck())
            {
                ApplySizeToSurface(cs, s, new Vector3(Mathf.Clamp(w, 12f, 400f), s.size.y, Mathf.Clamp(d, 12f, 400f)), s.center);
            }

            if (GUILayout.Button("+20", GUILayout.Width(38)))
                ApplySizeToSurface(cs, s, new Vector3(s.size.x + 20f, s.size.y, s.size.z + 20f), s.center);
            if (GUILayout.Button("Bake", GUILayout.Width(46)))
            {
                BakeSafe(s);
            }
            EditorGUILayout.EndHorizontal();
        }
    }

    private void OnSceneGUI()
    {
        NavMeshZoneSizer sizer = (NavMeshZoneSizer)target;
        NavMeshSurface surface = sizer.GetComponent<NavMeshSurface>();
        if (surface == null || surface.collectObjects != CollectObjects.Volume) return;

        using (new Handles.DrawingScope(surface.transform.localToWorldMatrix))
        {
            _boundsHandle.center = surface.center;
            _boundsHandle.size = surface.size;

            EditorGUI.BeginChangeCheck();
            _boundsHandle.DrawHandle();
            if (EditorGUI.EndChangeCheck())
            {
                Vector3 nextSize = new Vector3(
                    Mathf.Clamp(_boundsHandle.size.x, 12f, 400f),
                    Mathf.Clamp(_boundsHandle.size.y, 6f, 120f),
                    Mathf.Clamp(_boundsHandle.size.z, 12f, 400f));
                ApplySizeToSurface(sizer, surface, nextSize, _boundsHandle.center);
            }
        }

        if (sizer.autoBakeOnHandleRelease && Event.current.type == EventType.MouseUp && Event.current.button == 0)
        {
            surface.BuildNavMesh();
            EditorUtility.SetDirty(surface);
        }
    }

    private static void ApplySizeToSurface(NavMeshZoneSizer sizer, NavMeshSurface surface, Vector3 newSize, Vector3 newCenter)
    {
        Undo.RecordObject(surface, "Resize NavMeshSurface Volume");
        Undo.RecordObject(sizer, "Save NavMeshZoneSizer Size");
        surface.collectObjects = CollectObjects.Volume;
        surface.size = newSize;
        surface.center = newCenter;
        sizer.savedVolumeSize = newSize;
        sizer.lockCustomSize = true;
        EditorUtility.SetDirty(surface);
        EditorUtility.SetDirty(sizer);
        SceneView.RepaintAll();
    }

    private static void AdjustAllChildSurfaces(NavMeshSurface[] surfaces, float deltaXZ, float multXZ)
    {
        for (int i = 0; i < surfaces.Length; i++)
        {
            NavMeshSurface s = surfaces[i];
            if (s == null) continue;
            NavMeshZoneSizer cs = s.GetComponent<NavMeshZoneSizer>();
            if (cs == null) cs = Undo.AddComponent<NavMeshZoneSizer>(s.gameObject);
            Vector3 sz = s.size;
            float nx = Mathf.Clamp((sz.x + deltaXZ) * multXZ, 12f, 400f);
            float nz = Mathf.Clamp((sz.z + deltaXZ) * multXZ, 12f, 400f);
            ApplySizeToSurface(cs, s, new Vector3(nx, sz.y, nz), s.center);
        }
    }

    // ---- Auto-Attach to NavMeshZones & all NavMesh_* children cleanly ----

    [InitializeOnLoadMethod]
    private static void AutoAttachSizersOnce()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            AttachSizersInActiveScene(saveScene: false);
        };
    }

    [MenuItem("Tools/ระบบมอนสเตอร์ (Monster System)/8. เปิดเครื่องมือขยายความกว้าง NavMeshZones (Attach Sizers)")]
    public static void AttachSizersMenu()
    {
        int added = AttachSizersInActiveScene(saveScene: true);
        Debug.Log($"[NavMeshZoneSizer] Attached/verified width resizers on NavMeshZones & children (added {added}).");
    }

    private static int AttachSizersInActiveScene(bool saveScene)
    {
        int added = 0;
        GameObject group = GameObject.Find("NavMeshZones") ?? GameObject.Find("NavMesh_Zones");
        if (group != null && group.GetComponent<NavMeshZoneSizer>() == null)
        {
            group.AddComponent<NavMeshZoneSizer>();
            EditorUtility.SetDirty(group);
            added++;
        }

        NavMeshSurface[] surfaces = UnityEngine.Object.FindObjectsByType<NavMeshSurface>(FindObjectsInactive.Include);
        for (int i = 0; i < surfaces.Length; i++)
        {
            NavMeshSurface s = surfaces[i];
            if (s == null) continue;
            string n = s.gameObject.name;
            if (!n.StartsWith("NavMesh_Zone_", StringComparison.OrdinalIgnoreCase) &&
                !n.StartsWith("NavMesh_Boss_", StringComparison.OrdinalIgnoreCase))
                continue;

            NavMeshZoneSizer sz = s.GetComponent<NavMeshZoneSizer>();
            if (sz == null)
            {
                sz = s.gameObject.AddComponent<NavMeshZoneSizer>();
                sz.savedVolumeSize = s.size;
                sz.lockCustomSize = false; // only locks once user explicitly resizes!
                EditorUtility.SetDirty(s.gameObject);
                added++;
            }
        }

        if (added > 0 && saveScene)
        {
            Scene active = SceneManager.GetActiveScene();
            if (active.IsValid())
            {
                EditorSceneManager.MarkSceneDirty(active);
                EditorSceneManager.SaveScene(active);
            }
        }
        return added;
    }
}
#endif
