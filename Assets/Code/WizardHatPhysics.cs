using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ระบบฟิสิกส์แบบ Spring-Verlet สำหรับหมวกเอลฟ์พ่อมด
/// ค้นหากระดูก Hat_Tip* และ Hat_Brim_* ใต้ Hat_Root อัตโนมัติ และทำงานใน LateUpdate หลัง Animator
/// </summary>
public class WizardHatPhysics : MonoBehaviour
{
    [Header("Root Reference (เว้นว่างไว้ได้ ระบบจะหา Hat_Root ให้อัตโนมัติ)")]
    public Transform hatRoot;

    [Header("Hat Tip Settings (ปลายหมวก - พริ้ว/เด้ง)")]
    [Range(0.01f, 1f)] public float tipStiffness = 0.22f;
    [Range(0.01f, 1f)] public float tipDamping = 0.18f;
    [Range(0f, 60f)] public float tipMaxAngle = 35f;
    public float tipGravity = 0.4f;

    [Header("Hat Brim Settings (ปีกหมวก - แข็งกว่าเพื่อกันทะลุหน้า/แว่น)")]
    [Range(0.01f, 1f)] public float brimStiffness = 0.45f;
    [Range(0.01f, 1f)] public float brimDamping = 0.25f;
    [Range(0f, 35f)] public float brimMaxAngle = 14f;
    public float brimGravity = 0.15f;

    [Header("Wind & Safety")]
    public Vector3 windDirection = new Vector3(1f, 0f, 0.5f);
    public float windStrength = 0.05f;
    public float windFrequency = 2.0f;
    [Tooltip("ถ้าตัวละครวาร์ประยะเกินค่านี้ในเฟรมเดียว จะรีเซ็ตฟิสิกส์หมวกทันที")]
    public float teleportResetDistance = 1.5f;

    [Header("Debug")]
    public bool drawGizmos = true;

    private class SpringNode
    {
        public Transform bone;
        public Transform child;
        public Quaternion initLocalRot;
        public Vector3 localAimAxis;
        public float boneLength;
        public Vector3 currTipPos;
        public Vector3 prevTipPos;
        public bool isBrim;
    }

    private readonly List<SpringNode> _nodes = new List<SpringNode>();
    private Vector3 _lastRootPos;
    private bool _initialized;

    private static readonly string[][] ChainNames =
    {
        new[] { "Hat_Tip1", "Hat_Tip2", "Hat_Tip3", "Hat_Tip3_end" },
        new[] { "Hat_Brim_Front1", "Hat_Brim_Front2", "Hat_Brim_Front2_end" },
        new[] { "Hat_Brim_Back1",  "Hat_Brim_Back2",  "Hat_Brim_Back2_end" },
        new[] { "Hat_Brim_Left1",  "Hat_Brim_Left2",  "Hat_Brim_Left2_end" },
        new[] { "Hat_Brim_Right1", "Hat_Brim_Right2", "Hat_Brim_Right2_end" },
    };

    private void Start()
    {
        InitializeNodes();
    }

    private void OnEnable()
    {
        if (_initialized)
        {
            ResetSimulation();
        }
    }

    public void InitializeNodes()
    {
        _nodes.Clear();

        if (hatRoot == null)
        {
            hatRoot = FindChildRecursive(transform, "Hat_Root");
        }

        if (hatRoot == null)
        {
            Debug.LogWarning($"[WizardHatPhysics] ไม่พบกระดูก 'Hat_Root' ใต้ {name}", this);
            return;
        }

        foreach (string[] chain in ChainNames)
        {
            bool isBrim = chain[0].StartsWith("Hat_Brim_");

            for (int i = 0; i < chain.Length - 1; i++)
            {
                Transform bone = FindChildRecursive(hatRoot, chain[i]);
                Transform child = FindChildRecursive(hatRoot, chain[i + 1]);

                if (bone == null || child == null) continue;

                float len = Vector3.Distance(bone.position, child.position);
                if (len < 0.0001f) continue;

                Vector3 worldDir = (child.position - bone.position).normalized;
                Vector3 localAxis = bone.InverseTransformDirection(worldDir).normalized;

                _nodes.Add(new SpringNode
                {
                    bone = bone,
                    child = child,
                    initLocalRot = bone.localRotation,
                    localAimAxis = localAxis,
                    boneLength = len,
                    currTipPos = child.position,
                    prevTipPos = child.position,
                    isBrim = isBrim
                });
            }
        }

        _lastRootPos = hatRoot.position;
        _initialized = _nodes.Count > 0;
    }

    public void ResetSimulation()
    {
        if (hatRoot == null) return;

        foreach (SpringNode node in _nodes)
        {
            node.bone.localRotation = node.initLocalRot;
            Vector3 tip = node.bone.position + node.bone.TransformDirection(node.localAimAxis) * node.boneLength;
            node.currTipPos = tip;
            node.prevTipPos = tip;
        }

        _lastRootPos = hatRoot.position;
    }

    private void LateUpdate()
    {
        if (!_initialized || hatRoot == null) return;

        float dt = Time.deltaTime;
        if (dt <= 0.00001f) return;

        // ป้องกันหมวกดีดแรงตอนวาร์ป/Respawn
        if (Vector3.Distance(hatRoot.position, _lastRootPos) > teleportResetDistance)
        {
            ResetSimulation();
            return;
        }
        _lastRootPos = hatRoot.position;

        // คงค่า Time step ให้เสถียรแม้ FPS แกว่ง
        float dtScale = Mathf.Clamp(dt * 60f, 0.2f, 2.0f);
        float time = Time.time;

        // 1. คืนค่า Rest Pose ก่อนคำนวณจาก Parent ลง Child
        for (int i = 0; i < _nodes.Count; i++)
        {
            _nodes[i].bone.localRotation = _nodes[i].initLocalRot;
        }

        // 2. อัปเดตฟิสิกส์ทีละข้อต่อ (Parent ถูกหมุนก่อน Child เสมอตามลำดับ ChainNames)
        for (int i = 0; i < _nodes.Count; i++)
        {
            SpringNode node = _nodes[i];
            float stiffness = node.isBrim ? brimStiffness : tipStiffness;
            float damping = node.isBrim ? brimDamping : tipDamping;
            float maxAngle = node.isBrim ? brimMaxAngle : tipMaxAngle;
            float gravity = node.isBrim ? brimGravity : tipGravity;

            Vector3 bonePos = node.bone.position;
            Vector3 restDir = node.bone.TransformDirection(node.localAimAxis).normalized;
            Vector3 restTipPos = bonePos + restDir * node.boneLength;

            // แรงเฉื่อย (Verlet)
            Vector3 velocity = (node.currTipPos - node.prevTipPos) * (1f - damping);
            node.prevTipPos = node.currTipPos;

            // แรงดึงกลับ (Spring) + แรงโน้มถ่วง + ลมเบาๆ
            Vector3 force = (restTipPos - node.currTipPos) * stiffness;
            force += Vector3.down * (gravity * 0.01f * dtScale);

            if (windStrength > 0f && windDirection.sqrMagnitude > 0.0001f)
            {
                float wave = Mathf.Sin(time * windFrequency + i * 0.7f) * 0.5f + 0.5f;
                force += windDirection.normalized * (windStrength * 0.01f * wave * dtScale);
            }

            Vector3 nextTip = node.currTipPos + velocity + force * dtScale;

            // บังคับความยาวกระดูกและจำกัดมุมไม่ให้พับเกิน maxAngle
            Vector3 simDir = (nextTip - bonePos).normalized;
            if (simDir.sqrMagnitude < 0.0001f) simDir = restDir;

            float angle = Vector3.Angle(restDir, simDir);
            if (angle > maxAngle && angle > 0.001f)
            {
                simDir = Vector3.Slerp(restDir, simDir, maxAngle / angle);
            }

            node.currTipPos = bonePos + simDir * node.boneLength;

            // หมุนกระดูกไปตามทิศทางใหม่
            Quaternion deltaRot = Quaternion.FromToRotation(restDir, simDir);
            node.bone.rotation = deltaRot * node.bone.rotation;
        }
    }

    private static Transform FindChildRecursive(Transform parent, string targetName)
    {
        if (parent.name == targetName) return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform found = FindChildRecursive(parent.GetChild(i), targetName);
            if (found != null) return found;
        }
        return null;
    }

    private void OnDrawGizmosSelected()
    {
        if (!drawGizmos || !_initialized) return;
        foreach (SpringNode node in _nodes)
        {
            Gizmos.color = node.isBrim ? Color.cyan : Color.yellow;
            Gizmos.DrawLine(node.bone.position, node.currTipPos);
            Gizmos.DrawSphere(node.currTipPos, 0.008f);
        }
    }
}