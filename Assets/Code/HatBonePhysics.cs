using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ฟิสิกส์หมวกสำหรับ Elf6.fbx (Hat_Root / Hat_Tip1-3 / Hat_Brim_*)
///
/// วิธีใช้
///  1) ลากสคริปต์นี้ใส่ตัวละคร (GameObject ที่มี Animator) แล้วระบบจะหากระดูกหมวกให้เอง
///     (หรือคลิกขวาที่หัวข้อคอมโพเนนต์ > "Auto Find Hat Bones")
///  2) เลือก Preset (Stiff / Normal / Floppy) ผ่านเมนู 3 อันล่างสุดใน ContextMenu
///  3) ปรับค่าแต่ละโซ่ (Tip = ปลายหมวก, Brim = ปีกหมวก 4 ทิศ) ใน Inspector
///     เลือกตัวละครค้างไว้ในหน้า Scene เพื่อดู Gizmo (วงกลมฟ้า = หัว, เส้นเหลือง = กระดูกหมวก)
///
/// หมายเหตุ
///  - Hat_Root ไม่ถูกจำลองฟิสิกส์ มันติดไปกับกระดูก Head เสมอ หมวกจึงไม่หลุดจากหัว
///  - ใน Import Settings > Rig ห้ามติ๊ก Optimize Game Objects (หรือเพิ่ม Hat_* ใน Extra Transforms to Expose)
///  - Humanoid Animator ไม่แตะกระดูก Hat_* สคริปต์จึงรีเซ็ตท่าเริ่มต้นของมันเองทุกเฟรมก่อนจำลอง
///  - ค่าแรงทั้งหมดอิงตาม "ขนาดหัว" (ระยะ Head -> Head_end) จึงใช้ได้ไม่ว่าจะตั้ง Scale Factor เท่าไหร่
/// </summary>
[DefaultExecutionOrder(1000)]
[DisallowMultipleComponent]
public class HatBonePhysics : MonoBehaviour
{
    public enum Preset { Stiff, Normal, Floppy }

    [System.Serializable]
    public class Chain
    {
        [Tooltip("ชื่อโซ่ (ขึ้นต้นด้วย Tip = ปลายหมวก, อย่างอื่น = ปีกหมวก)")]
        public string label = "Chain";
        public bool enabled = true;
        [Tooltip("กระดูกแรกของโซ่ (เช่น Hat_Tip1, Hat_Brim_Front1) ระบบจะไล่ลูกตัวแรกลงไปเรื่อย ๆ")]
        public Transform root;

        [Tooltip("แรงหน่วง: ยิ่งมากยิ่งหยุดแกว่งเร็ว")]
        [Range(0f, 1f)] public float damping = 0.15f;
        [Tooltip("แรงดีดกลับสู่ท่าเดิม: ยิ่งมากยิ่งกลับท่าเร็ว/แข็ง")]
        [Range(0f, 1f)] public float elasticity = 0.06f;
        [Tooltip("ความแข็ง: จำกัดระยะที่กระดูกเบี่ยงจากท่าเดิม (1 = แข็งเป็นหินไม่ขยับ)")]
        [Range(0f, 1f)] public float stiffness = 0.2f;
        [Tooltip("ตามการเคลื่อนที่ของหัว: 1 = ตามทันที (ไม่เหวี่ยง), 0 = ล้าหลังมากสุด (เหวี่ยงเยอะ)")]
        [Range(0f, 1f)] public float headFollow = 0.3f;
        [Tooltip("มุมสูงสุดที่แต่ละข้อต่อบิดจากท่าเดิม (องศา) กันหมวกพับผิดธรรมชาติ")]
        [Range(0f, 90f)] public float bendLimit = 40f;
        [Tooltip("ตัวคูณแรงโน้มถ่วงของโซ่นี้ (0 = ไม่ตก)")]
        [Range(0f, 3f)] public float gravityScale = 1f;
    }

    [Header("Chains")]
    public List<Chain> chains = new List<Chain>();

    [Header("Global forces (หน่วย = ขนาดหัวต่อวินาที²)")]
    [Tooltip("ความแรงแรงโน้มถ่วง")]
    public float gravity = 6f;
    public Vector3 gravityDirection = Vector3.down;
    [Tooltip("แรงลม/แรงภายนอก (ทิศทางโลก)")]
    public Vector3 externalForce = Vector3.zero;

    [Header("Head collider (กันกระดูกหมวกจมเข้าหัว)")]
    public bool useHeadCollider = true;
    [Tooltip("กระดูก Head (ว่างไว้ = ใช้พ่อของ Hat_Root)")]
    public Transform headBone;
    [Tooltip("กระดูก Head_end (ปลายหัว)")]
    public Transform headTop;
    [Tooltip("ตำแหน่งจุดศูนย์กลางทรงกลมระหว่าง Head -> Head_end (0 ถึง 1)")]
    [Range(0f, 1f)] public float headCenterAlong = 0.5f;
    [Tooltip("รัศมีทรงกลมเทียบกับความสูงหัว ต้องเล็กพอที่ตอนอยู่นิ่งไม่ดันกระดูกหมวก")]
    [Range(0.1f, 0.8f)] public float headRadiusRatio = 0.35f;

    [Header("Stability")]
    public float maxDeltaTime = 1f / 30f;
    [Tooltip("ถ้าหัวเคลื่อนไกลกว่านี้ในเฟรมเดียว (เท่าของขนาดหัว) ถือว่าวาร์ป แล้วรีเซ็ตฟิสิกส์")]
    public float teleportDistance = 5f;
    public bool drawGizmos = true;

    // ------------------------------------------------------------------ runtime data
    class Particle
    {
        public Transform t;
        public int parent;
        public Vector3 initLocalPos;
        public Quaternion initLocalRot;
        public Vector3 pos, prevPos, anim;
        public float restLen, cumLen;
    }

    class Runtime
    {
        public Chain chain;
        public List<Particle> p = new List<Particle>();
        public Vector3 prevRootAnim;
        public bool hasPrev;
    }

    readonly List<Runtime> _rt = new List<Runtime>();
    bool _ready;
    float _ref = 0.2f;   // ขนาดอ้างอิง = ความสูงหัว

    // ------------------------------------------------------------------ setup
    void Reset()
    {
        AutoSetup();
        ApplyPreset(Preset.Normal);
    }

    void OnEnable() { _ready = false; }

    void OnDisable()
    {
        // คืนท่าเริ่มต้นของกระดูกหมวก
        foreach (var r in _rt)
            foreach (var p in r.p)
                if (p.t != null) { p.t.localPosition = p.initLocalPos; p.t.localRotation = p.initLocalRot; }
        _ready = false;
    }

    [ContextMenu("Auto Find Hat Bones")]
    public void AutoSetup()
    {
        Transform root = FindDeep(transform, "Hat_Root");
        if (root == null)
        {
            Debug.LogWarning("HatBonePhysics: ไม่พบกระดูก Hat_Root ใต้ " + name);
            return;
        }
        if (headBone == null) headBone = root.parent;
        if (headTop == null && headBone != null) headTop = FindDeep(headBone, "Head_end");

        chains = new List<Chain>();
        AddChain("Tip", FindDeep(root, "Hat_Tip1"));
        AddChain("Brim Front", FindDeep(root, "Hat_Brim_Front1"));
        AddChain("Brim Back", FindDeep(root, "Hat_Brim_Back1"));
        AddChain("Brim Left", FindDeep(root, "Hat_Brim_Left1"));
        AddChain("Brim Right", FindDeep(root, "Hat_Brim_Right1"));
        _ready = false;
    }

    void AddChain(string label, Transform root)
    {
        if (root == null) return;
        chains.Add(new Chain { label = label, root = root });
    }

    static Transform FindDeep(Transform parent, string childName)
    {
        if (parent.name == childName) return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform f = FindDeep(parent.GetChild(i), childName);
            if (f != null) return f;
        }
        return null;
    }

    [ContextMenu("Preset: Stiff (แข็ง)")]
    void PresetStiff() { ApplyPreset(Preset.Stiff); }
    [ContextMenu("Preset: Normal (ปกติ)")]
    void PresetNormal() { ApplyPreset(Preset.Normal); }
    [ContextMenu("Preset: Floppy (นิ่ม/พลิ้ว)")]
    void PresetFloppy() { ApplyPreset(Preset.Floppy); }

    public void ApplyPreset(Preset preset)
    {
        foreach (var c in chains)
        {
            bool tip = c.label.StartsWith("Tip");
            switch (preset)
            {
                case Preset.Stiff:
                    c.damping = 0.30f; c.elasticity = 0.15f; c.stiffness = 0.60f; c.headFollow = 0.6f;
                    c.bendLimit = tip ? 25f : 15f; c.gravityScale = 0.5f; break;
                case Preset.Floppy:
                    c.damping = 0.08f; c.elasticity = 0.025f; c.stiffness = 0.0f; c.headFollow = 0.1f;
                    c.bendLimit = tip ? 70f : 50f; c.gravityScale = 1.5f; break;
                default:
                    c.damping = 0.15f; c.elasticity = 0.06f; c.stiffness = 0.2f; c.headFollow = 0.3f;
                    c.bendLimit = tip ? 45f : 30f; c.gravityScale = 1f; break;
            }
        }
    }

    [ContextMenu("Rebuild / Reset Simulation")]
    public void ResetSimulation() { _ready = false; }

    void Setup()
    {
        _rt.Clear();
        foreach (var c in chains)
        {
            if (c == null || c.root == null) continue;
            var r = new Runtime { chain = c };
            Transform t = c.root;
            int parent = -1;
            while (t != null)
            {
                var p = new Particle
                {
                    t = t,
                    parent = parent,
                    initLocalPos = t.localPosition,
                    initLocalRot = t.localRotation
                };
                p.pos = p.prevPos = p.anim = t.position;
                r.p.Add(p);
                parent = r.p.Count - 1;
                t = t.childCount > 0 ? t.GetChild(0) : null;
            }
            if (r.p.Count >= 2) _rt.Add(r);
        }

        if (headBone == null && chains.Count > 0 && chains[0].root != null)
        {
            Transform hr = chains[0].root.parent;
            if (hr != null) headBone = hr.parent;
        }
        if (headBone != null && headTop != null)
            _ref = Mathf.Max(1e-5f, Vector3.Distance(headBone.position, headTop.position));
        else if (_rt.Count > 0)
            _ref = Mathf.Max(1e-5f, Vector3.Distance(_rt[0].p[0].t.position, _rt[0].p[_rt[0].p.Count - 1].t.position) * 2f);

        _ready = true;
    }

    // ------------------------------------------------------------------ update
    void LateUpdate()
    {
        float dt = Mathf.Min(Time.deltaTime, maxDeltaTime);
        if (dt <= 0f) return;
        if (!_ready) Setup();

        float dtScale = dt * 60f;
        Vector3 acc = (gravityDirection.normalized * gravity * _ref + externalForce * _ref);

        bool useCol = useHeadCollider && headBone != null && headTop != null;
        Vector3 headC = Vector3.zero;
        float headR = 0f;
        if (useCol)
        {
            headC = Vector3.Lerp(headBone.position, headTop.position, headCenterAlong);
            headR = Vector3.Distance(headBone.position, headTop.position) * headRadiusRatio;
        }

        for (int i = 0; i < _rt.Count; i++)
            Simulate(_rt[i], dt, dtScale, acc, useCol, headC, headR);
    }

    void Simulate(Runtime r, float dt, float dtScale, Vector3 acc, bool useCol, Vector3 headC, float headR)
    {
        Chain c = r.chain;
        List<Particle> P = r.p;
        int n = P.Count;

        // 1) กลับสู่ท่าที่ตั้งไว้ใน FBX (Animator ไม่แตะกระดูก Hat_* ใน Humanoid)
        for (int i = 0; i < n; i++)
        {
            P[i].t.localPosition = P[i].initLocalPos;
            P[i].t.localRotation = P[i].initLocalRot;
        }
        if (!c.enabled) { r.hasPrev = false; return; }

        // 2) ตำแหน่งตามแอนิเมชัน (ท่าเป้าหมาย)
        for (int i = 0; i < n; i++) P[i].anim = P[i].t.position;
        P[0].cumLen = 0f;
        for (int i = 1; i < n; i++)
        {
            P[i].restLen = Vector3.Distance(P[i].anim, P[P[i].parent].anim);
            P[i].cumLen = P[P[i].parent].cumLen + P[i].restLen;
        }

        // 3) การเคลื่อนที่ของรากโซ่ + ตรวจวาร์ป
        Vector3 rootMove = r.hasPrev ? P[0].anim - r.prevRootAnim : Vector3.zero;
        if (!r.hasPrev || rootMove.magnitude > teleportDistance * _ref)
        {
            for (int i = 0; i < n; i++) { P[i].pos = P[i].prevPos = P[i].anim; }
            rootMove = Vector3.zero;
            r.hasPrev = true;
        }
        r.prevRootAnim = P[0].anim;

        // 4) Verlet
        P[0].pos = P[0].prevPos = P[0].anim;
        float damp = Mathf.Pow(1f - c.damping, dtScale);
        float elastic = 1f - Mathf.Pow(1f - c.elasticity, dtScale);
        Vector3 a = acc * c.gravityScale * dt * dt;

        for (int i = 1; i < n; i++)
        {
            Particle p = P[i];
            Vector3 v = p.pos - p.prevPos;
            Vector3 follow = rootMove * c.headFollow;
            p.prevPos = p.pos + follow;
            p.pos = p.pos + v * damp + a + follow;

            // ดีดกลับสู่ท่าเดิม
            p.pos += (p.anim - p.pos) * elastic;

            // ความแข็ง: เบี่ยงจากท่าเดิมได้ไม่เกิน (1 - stiffness) * ระยะจากราก
            float allowed = (1f - c.stiffness) * p.cumLen;
            Vector3 d = p.anim - p.pos;
            float m = d.magnitude;
            if (m > allowed && m > 1e-9f) p.pos += d * ((m - allowed) / m);
        }

        // 5) ข้อจำกัด: ชนหัว, มุมบิด, ความยาวกระดูก (ไล่จากโคนไปปลาย)
        for (int i = 1; i < n; i++)
        {
            Particle p = P[i];
            Particle par = P[p.parent];

            if (useCol && Vector3.Distance(p.anim, headC) >= headR)
            {
                Vector3 dc = p.pos - headC;
                float dist = dc.magnitude;
                if (dist < headR && dist > 1e-6f) p.pos = headC + dc * (headR / dist);
            }

            Vector3 animDir = (p.anim - par.anim).normalized;
            Vector3 dir = p.pos - par.pos;
            if (dir.sqrMagnitude < 1e-12f) dir = animDir;
            dir.Normalize();
            if (c.bendLimit < 89.9f && Vector3.Angle(animDir, dir) > c.bendLimit)
                dir = Vector3.RotateTowards(animDir, dir, c.bendLimit * Mathf.Deg2Rad, 0f);
            p.pos = par.pos + dir * p.restLen;
        }

        // 6) เขียนกลับเป็นการหมุนของกระดูก (โคน -> ปลาย)
        for (int i = 0; i < n - 1; i++)
        {
            Particle pa = P[i];
            Particle pb = P[i + 1];
            Vector3 toChild = pb.pos - pa.t.position;
            Vector3 from = pa.t.TransformDirection(pb.initLocalPos);
            if (toChild.sqrMagnitude > 1e-12f && from.sqrMagnitude > 1e-12f)
                pa.t.rotation = Quaternion.FromToRotation(from, toChild) * pa.t.rotation;
        }
    }

    // ------------------------------------------------------------------ gizmos
    void OnDrawGizmosSelected()
    {
        if (!drawGizmos) return;

        if (useHeadCollider && headBone != null && headTop != null)
        {
            Gizmos.color = new Color(0f, 1f, 1f, 0.7f);
            Vector3 c = Vector3.Lerp(headBone.position, headTop.position, headCenterAlong);
            Gizmos.DrawWireSphere(c, Vector3.Distance(headBone.position, headTop.position) * headRadiusRatio);
        }

        Gizmos.color = Color.yellow;
        foreach (var ch in chains)
        {
            if (ch == null || ch.root == null) continue;
            Transform t = ch.root;
            while (t != null && t.childCount > 0)
            {
                Transform child = t.GetChild(0);
                float len = Vector3.Distance(t.position, child.position);
                Gizmos.DrawLine(t.position, child.position);
                Gizmos.DrawWireSphere(child.position, len * 0.08f);
                t = child;
            }
        }
    }
}