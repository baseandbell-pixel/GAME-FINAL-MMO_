using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
#endif

[ExecuteAlways]
public class GrassGPUInstancer : MonoBehaviour
{
    [Header("1. ลากกลุ่มหญ้ามาใส่ตรงนี้ (เช่น UNS_Grass_group, Grass1_group)")]
    public List<GameObject> sourceGroups = new List<GameObject>();

    [Header("2. ตั้งค่าการเรนเดอร์และระยะมองเห็น")]
    [Min(10f)] public float chunkSize = 35f;
    [Min(10f)] public float maxDrawDistance = 120f;
    public bool castShadows = false;
    public bool receiveShadows = true;

    [Header("สถานะข้อมูลที่ Bake แล้ว")]
    [SerializeField] private int totalInstances;
    [SerializeField] private int totalChunks;

    [SerializeField, HideInInspector]
    private List<BakedBatch> batches = new List<BakedBatch>();

    private readonly Plane[] frustumPlanesA = new Plane[6];
    private readonly Plane[] frustumPlanesB = new Plane[6];
    private bool isUnpacked;

    [Serializable]
    private class BakedBatch
    {
        public Mesh mesh;
        public Material material;
        public int subMeshIndex;
        public List<BakedChunk> chunks = new List<BakedChunk>();
    }

    [Serializable]
    private class BakedChunk
    {
        public Bounds bounds;
        public int instanceCount;
        [HideInInspector] public byte[] packedMatrices;
        [NonSerialized] public Matrix4x4[] runtimeMatrices;
    }

    public static readonly List<GrassGPUInstancer> All = new List<GrassGPUInstancer>();

    private void OnEnable()
    {
        if (!All.Contains(this)) All.Add(this);
        UnpackAll();
    }

    private void OnDisable()
    {
        All.Remove(this);
    }

    /// <summary>
    /// ตรวจอย่างรวดเร็วแบบ Zero-GC ว่าจุดพิกัดโลกนี้อยู่บน/ชิดกอหญ้าที่ Bake ไว้ใน GrassGPUInstancer หรือไม่
    /// ใช้ร่วมกับ PlayerAudioHooks เพื่อเล่นเสียงเหยียบหญ้าอย่างแม่นยำบนแผนที่ V4
    /// </summary>
    public static bool IsNearAnyGrass(Vector3 worldPos, float radius = 1.85f)
    {
        float rSq = radius * radius;
        for (int g = 0; g < All.Count; g++)
        {
            GrassGPUInstancer inst = All[g];
            if (inst == null || !inst.isActiveAndEnabled || inst.batches == null) continue;
            if (!inst.isUnpacked) inst.UnpackAll();

            for (int b = 0; b < inst.batches.Count; b++)
            {
                BakedBatch batch = inst.batches[b];
                if (batch == null || batch.chunks == null) continue;

                for (int c = 0; c < batch.chunks.Count; c++)
                {
                    BakedChunk chunk = batch.chunks[c];
                    if (chunk == null || chunk.runtimeMatrices == null || chunk.runtimeMatrices.Length == 0) continue;

                    Bounds bnd = chunk.bounds;
                    if (worldPos.x < bnd.min.x - radius || worldPos.x > bnd.max.x + radius ||
                        worldPos.z < bnd.min.z - radius || worldPos.z > bnd.max.z + radius ||
                        worldPos.y < bnd.min.y - 3.0f || worldPos.y > bnd.max.y + 3.0f)
                        continue;

                    Matrix4x4[] mats = chunk.runtimeMatrices;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        float dx = mats[i].m03 - worldPos.x;
                        float dz = mats[i].m23 - worldPos.z;
                        if (dx * dx + dz * dz <= rSq && Mathf.Abs(mats[i].m13 - worldPos.y) <= 2.5f)
                            return true;
                    }
                }
            }
        }
        return false;
    }

    private void UnpackAll()
    {
        if (batches == null) return;

        for (int b = 0; b < batches.Count; b++)
        {
            var batch = batches[b];
            if (batch == null || batch.chunks == null) continue;

            for (int c = 0; c < batch.chunks.Count; c++)
            {
                var chunk = batch.chunks[c];
                if (chunk == null || chunk.packedMatrices == null || chunk.instanceCount <= 0) continue;

                int floatCount = chunk.instanceCount * 16;
                if (chunk.packedMatrices.Length != floatCount * 4) continue;

                float[] floats = new float[floatCount];
                Buffer.BlockCopy(chunk.packedMatrices, 0, floats, 0, chunk.packedMatrices.Length);

                var mats = new Matrix4x4[chunk.instanceCount];
                for (int i = 0; i < chunk.instanceCount; i++)
                {
                    int o = i * 16;
                    Matrix4x4 m = new Matrix4x4
                    {
                        m00 = floats[o + 0],
                        m10 = floats[o + 1],
                        m20 = floats[o + 2],
                        m30 = floats[o + 3],
                        m01 = floats[o + 4],
                        m11 = floats[o + 5],
                        m21 = floats[o + 6],
                        m31 = floats[o + 7],
                        m02 = floats[o + 8],
                        m12 = floats[o + 9],
                        m22 = floats[o + 10],
                        m32 = floats[o + 11],
                        m03 = floats[o + 12],
                        m13 = floats[o + 13],
                        m23 = floats[o + 14],
                        m33 = floats[o + 15]
                    };
                    mats[i] = m;
                }
                chunk.runtimeMatrices = mats;
            }
        }
        isUnpacked = true;
    }

    private void Update()
    {
        if (batches == null || batches.Count == 0) return;
        if (!isUnpacked) UnpackAll();

        Camera primaryCam = null;
        Camera secondaryCam = null;

        if (Application.isPlaying)
        {
            primaryCam = MultiplayerPerformanceManager.CachedMainCamera ?? Camera.main;
            if (primaryCam == null && Camera.allCamerasCount > 0)
                primaryCam = Camera.allCameras[0];
        }
        else
        {
#if UNITY_EDITOR
            if (SceneView.lastActiveSceneView != null)
                primaryCam = SceneView.lastActiveSceneView.camera;
#endif
            secondaryCam = Camera.main;
        }

        bool hasPrimary = primaryCam != null;
        bool hasSecondary = secondaryCam != null && secondaryCam != primaryCam;

        Vector3 camPosA = hasPrimary ? primaryCam.transform.position : Vector3.zero;
        Vector3 camPosB = hasSecondary ? secondaryCam.transform.position : Vector3.zero;

        Plane[] primaryPlanes = null;
        if (hasPrimary)
        {
            primaryPlanes = Application.isPlaying ? MultiplayerPerformanceManager.CachedMainCameraFrustumPlanes : null;
            if (primaryPlanes == null)
            {
                GeometryUtility.CalculateFrustumPlanes(primaryCam, frustumPlanesA);
                primaryPlanes = frustumPlanesA;
            }
        }
        if (hasSecondary) GeometryUtility.CalculateFrustumPlanes(secondaryCam, frustumPlanesB);

        float effectiveDrawDist = maxDrawDistance;
        bool effectiveReceiveShadows = receiveShadows;
        if (Application.isPlaying)
        {
            if (MultiplayerPerformanceManager.CurrentPreset == PerformanceQualityPreset.Low)
            {
                effectiveDrawDist = Mathf.Min(maxDrawDistance, 45f);
                effectiveReceiveShadows = false;
            }
            else if (MultiplayerPerformanceManager.CurrentPreset == PerformanceQualityPreset.Medium)
            {
                effectiveDrawDist = Mathf.Min(maxDrawDistance, 75f);
                effectiveReceiveShadows = false;
            }
            else
            {
                effectiveDrawDist = Mathf.Min(maxDrawDistance, 90f);
            }
        }
        float maxDistSqr = effectiveDrawDist * effectiveDrawDist;
        float shadowReceiveDistSqr = 52f * 52f;
        ShadowCastingMode shadowMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        int targetLayer = gameObject.layer;

        for (int b = 0; b < batches.Count; b++)
        {
            var batch = batches[b];
            if (batch == null || batch.mesh == null || batch.material == null) continue;
            if (!batch.material.enableInstancing) batch.material.enableInstancing = true;

            RenderParams rpNear = new RenderParams(batch.material)
            {
                layer = targetLayer,
                shadowCastingMode = shadowMode,
                receiveShadows = effectiveReceiveShadows,
                camera = Application.isPlaying ? primaryCam : null
            };
            RenderParams rpFar = new RenderParams(batch.material)
            {
                layer = targetLayer,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                camera = Application.isPlaying ? primaryCam : null
            };

            var chunks = batch.chunks;
            for (int c = 0; c < chunks.Count; c++)
            {
                var chunk = chunks[c];
                if (chunk.runtimeMatrices == null || chunk.instanceCount == 0) continue;

                bool visible = false;
                float distSqrA = 0f;
                if (!hasPrimary && !hasSecondary)
                {
                    visible = true;
                }
                else
                {
                    if (hasPrimary)
                    {
                        distSqrA = chunk.bounds.SqrDistance(camPosA);
                        if (distSqrA <= maxDistSqr && GeometryUtility.TestPlanesAABB(primaryPlanes, chunk.bounds))
                            visible = true;
                    }
                    if (!visible && hasSecondary &&
                        chunk.bounds.SqrDistance(camPosB) <= maxDistSqr &&
                        GeometryUtility.TestPlanesAABB(frustumPlanesB, chunk.bounds))
                    {
                        visible = true;
                    }
                }

                if (!visible) continue;

                RenderParams rp = (effectiveReceiveShadows && distSqrA <= shadowReceiveDistSqr) ? rpNear : rpFar;
                rp.worldBounds = chunk.bounds;
                int total = chunk.instanceCount;
                for (int start = 0; start < total; start += 1023)
                {
                    int count = Mathf.Min(1023, total - start);
                    Graphics.RenderMeshInstanced(rp, batch.mesh, batch.subMeshIndex, chunk.runtimeMatrices, count, start);
                }
            }
        }
    }

#if UNITY_EDITOR
    private struct BatchKey : IEquatable<BatchKey>
    {
        public Mesh mesh;
        public Material material;
        public int subMeshIndex;

        public bool Equals(BatchKey other) =>
            mesh == other.mesh && material == other.material && subMeshIndex == other.subMeshIndex;

        public override int GetHashCode() => HashCode.Combine(mesh, material, subMeshIndex);
    }

    public void BakeFromSourceGroups()
    {
        if (sourceGroups == null || sourceGroups.Count == 0)
        {
            Debug.LogWarning("[GrassGPUInstancer] กรุณาลากกลุ่มหญ้าใส่ในช่อง Source Groups ก่อนครับ");
            return;
        }

        var grouped = new Dictionary<BatchKey, Dictionary<Vector2Int, List<Matrix4x4>>>();
        var meshRadiusCache = new Dictionary<Mesh, float>();
        int instanceCounter = 0;

        foreach (var group in sourceGroups)
        {
            if (group == null) continue;

            // กันปัญหา LOD ซ้อนกัน: เก็บเฉพาะ LOD0 หากมี LODGroup
            var excludedRenderers = new HashSet<Renderer>();
            var lodGroups = group.GetComponentsInChildren<LODGroup>(true);
            foreach (var lg in lodGroups)
            {
                var lods = lg.GetLODs();
                if (lods.Length <= 1) continue;
                var lod0Set = new HashSet<Renderer>(lods[0].renderers);
                for (int i = 1; i < lods.Length; i++)
                {
                    foreach (var r in lods[i].renderers)
                        if (r != null && !lod0Set.Contains(r))
                            excludedRenderers.Add(r);
                }
            }

            var renderers = group.GetComponentsInChildren<MeshRenderer>(true);
            foreach (var mr in renderers)
            {
                if (mr == null || !mr.enabled || !mr.gameObject.activeSelf) continue;
                if (excludedRenderers.Contains(mr)) continue;

                var mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;

                Mesh mesh = mf.sharedMesh;
                Material[] mats = mr.sharedMaterials;
                if (mats == null || mats.Length == 0) continue;

                Matrix4x4 worldMatrix = mr.transform.localToWorldMatrix;
                Vector3 pos = worldMatrix.GetColumn(3);
                Vector2Int cell = new Vector2Int(
                    Mathf.FloorToInt(pos.x / chunkSize),
                    Mathf.FloorToInt(pos.z / chunkSize)
                );

                if (!meshRadiusCache.ContainsKey(mesh))
                    meshRadiusCache[mesh] = mesh.bounds.extents.magnitude;

                int subCount = Mathf.Min(mesh.subMeshCount, mats.Length);
                for (int s = 0; s < subCount; s++)
                {
                    Material mat = mats[s];
                    if (mat == null) continue;

                    if (!mat.enableInstancing)
                    {
                        mat.enableInstancing = true;
                        EditorUtility.SetDirty(mat);
                    }

                    var key = new BatchKey { mesh = mesh, material = mat, subMeshIndex = s };
                    if (!grouped.TryGetValue(key, out var cellDict))
                    {
                        cellDict = new Dictionary<Vector2Int, List<Matrix4x4>>();
                        grouped[key] = cellDict;
                    }

                    if (!cellDict.TryGetValue(cell, out var matList))
                    {
                        matList = new List<Matrix4x4>(64);
                        cellDict[cell] = matList;
                    }

                    matList.Add(worldMatrix);
                }
                instanceCounter++;
            }
        }

        batches.Clear();
        int chunkCounter = 0;

        foreach (var kvp in grouped)
        {
            var batch = new BakedBatch
            {
                mesh = kvp.Key.mesh,
                material = kvp.Key.material,
                subMeshIndex = kvp.Key.subMeshIndex
            };

            float baseRadius = meshRadiusCache[kvp.Key.mesh];

            foreach (var cellKvp in kvp.Value)
            {
                var list = cellKvp.Value;
                if (list.Count == 0) continue;

                Bounds chunkBounds = new Bounds(list[0].GetColumn(3), Vector3.zero);
                float maxScale = 1f;

                float[] floats = new float[list.Count * 16];
                for (int i = 0; i < list.Count; i++)
                {
                    Matrix4x4 m = list[i];
                    chunkBounds.Encapsulate(m.GetColumn(3));

                    float sx = m.GetColumn(0).magnitude;
                    float sy = m.GetColumn(1).magnitude;
                    float sz = m.GetColumn(2).magnitude;
                    float ms = Mathf.Max(sx, Mathf.Max(sy, sz));
                    if (ms > maxScale) maxScale = ms;

                    int o = i * 16;
                    floats[o + 0] = m.m00; floats[o + 1] = m.m10; floats[o + 2] = m.m20; floats[o + 3] = m.m30;
                    floats[o + 4] = m.m01; floats[o + 5] = m.m11; floats[o + 6] = m.m21; floats[o + 7] = m.m31;
                    floats[o + 8] = m.m02; floats[o + 9] = m.m12; floats[o + 10] = m.m22; floats[o + 11] = m.m32;
                    floats[o + 12] = m.m03; floats[o + 13] = m.m13; floats[o + 14] = m.m23; floats[o + 15] = m.m33;
                }

                chunkBounds.Expand(baseRadius * maxScale * 2.5f);

                byte[] bytes = new byte[floats.Length * 4];
                Buffer.BlockCopy(floats, 0, bytes, 0, bytes.Length);

                batch.chunks.Add(new BakedChunk
                {
                    bounds = chunkBounds,
                    instanceCount = list.Count,
                    packedMatrices = bytes
                });
                chunkCounter++;
            }

            batches.Add(batch);
        }

        totalInstances = instanceCounter;
        totalChunks = chunkCounter;

        // ซ่อนกลุ่มหญ้าเดิมอัตโนมัติ ไม่ให้วาดซ้ำ 2 รอบ
        foreach (var group in sourceGroups)
        {
            if (group != null)
            {
                Undo.RecordObject(group, "Disable Source Grass Group");
                group.SetActive(false);
            }
        }

        isUnpacked = false;
        UnpackAll();
        EditorUtility.SetDirty(this);
        SceneView.RepaintAll();

        Debug.Log($"[GrassGPUInstancer] Bake สำเร็จ! รวม {totalInstances:N0} กอหญ้า -> {totalChunks} Chunks ({batches.Count} Material Batches)");
    }

    public void DeleteSourceGroupsPermanently()
    {
        if (totalInstances == 0)
        {
            EditorUtility.DisplayDialog("ยังไม่ได้ Bake", "กรุณากด Bake หญ้าให้เรียบร้อยก่อนลบของเดิมครับ", "ตกลง");
            return;
        }

        bool confirm = EditorUtility.DisplayDialog(
            "ยืนยันการลบกลุ่มหญ้าเดิมออกจากฉาก",
            $"ระบบจะลบ GameObject ใน Source Groups ทั้งหมด (เก็บไว้เฉพาะข้อมูล GPU Instancing {totalInstances:N0} กอ)\n\nแนะนำให้ก๊อปปี้ไฟล์ Scene สำรองไว้ก่อน 1 ชุด เผื่ออยากกลับมาแก้หญ้าทีหลัง\n\nต้องการลบเลยหรือไม่?",
            "ลบเลย (ให้ฉากเบาและเข้า Play ไว)",
            "ยกเลิก"
        );

        if (!confirm) return;

        for (int i = 0; i < sourceGroups.Count; i++)
        {
            if (sourceGroups[i] != null)
                DestroyImmediate(sourceGroups[i]);
        }

        sourceGroups.Clear();
        EditorUtility.SetDirty(this);
        Debug.Log("[GrassGPUInstancer] ลบกลุ่มหญ้าเดิมเรียบร้อย! กด Ctrl+S เซฟฉากได้เลยครับ");
    }

    public void ClearBakedData()
    {
        batches.Clear();
        totalInstances = 0;
        totalChunks = 0;
        isUnpacked = false;
        EditorUtility.SetDirty(this);
        SceneView.RepaintAll();
    }
#endif
}

#if UNITY_EDITOR
[CustomEditor(typeof(GrassGPUInstancer))]
public class GrassGPUInstancerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        var instancer = (GrassGPUInstancer)target;
        EditorGUILayout.Space(12);

        GUI.backgroundColor = new Color(0.35f, 0.85f, 0.45f);
        if (GUILayout.Button("1. Bake หญ้าเป็น GPU Instancing (ซ่อนของเดิมอัตโนมัติ)", GUILayout.Height(36)))
        {
            instancer.BakeFromSourceGroups();
        }

        EditorGUILayout.Space(6);
        GUI.backgroundColor = new Color(1f, 0.55f, 0.45f);
        if (GUILayout.Button("2. ลบกลุ่มหญ้าเดิมออกจากฉาก (ทำหลังเช็กว่าหญ้าขึ้นครบแล้ว)", GUILayout.Height(30)))
        {
            instancer.DeleteSourceGroupsPermanently();
        }

        EditorGUILayout.Space(4);
        GUI.backgroundColor = Color.white;
        if (GUILayout.Button("ล้างข้อมูลที่ Bake ไว้ (Clear)", GUILayout.Height(24)))
        {
            instancer.ClearBakedData();
        }
    }
}
#endif