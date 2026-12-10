using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public enum MysticVisualTheme
{
    None = 0,
    Light = 1,
    Dark = 2
}

/// <summary>
/// ระบบแสดงผลอุปกรณ์สวมใส่จริงบนตัวละคร 3D แบบ Modular (Quaternius Humanoid + DoubleL Sword &amp; Shield):
///   - เปลี่ยนโมเดลดาบ (มือขวา Sword_Hand + สะพายหลัง Sword_Back) และโล่ (มือซ้าย Shield_Hand) ตามไอเทมจริงที่ดรอปและสวมใส่
///   - สลับชิ้นส่วนชุดเกราะ/กางเกงแบบ Modular SkinnedMesh (Rebind กระดูกตรงกับโครงสร้าง Quaternius 100%) ครบทุกระดับตั้งแต่ Normal -&gt; Mystic (แสงส้ม / มืดดำ)
///   - รองรับทั้งในฉากเกมจริง (ซิงก์ Co-op 8 คนผ่าน PlayerCombat) และหน้า Lobby 3D Preview
/// </summary>
[DisallowMultipleComponent]
public sealed class PlayerEquipmentVisuals : MonoBehaviour
{
    [Header("Hero Visual Rig")]
    [Tooltip("รากของโมเดลตัวละคร Quaternius ที่มี Animator (Humanoid)")]
    [SerializeField] private Animator targetAnimator;
    [SerializeField] private Animator femaleRigAnimator;
    [SerializeField] private Animator maleRigAnimator;
    [Tooltip("เปิดใช้โหมดตัวละครหญิง (Superhero_Female) หรือชาย (Superhero_Male)")]
    [SerializeField] private bool isFemale = true;
    [Tooltip("ซ่อนเมชตัวเปล่าบางส่วนไม่ได้จำเป็นเพราะชุด Quaternius สวมทับพอดี แต่เก็บ reference ไว้เพื่อปรับในอนาคต")]
    [SerializeField] private Transform modularGearRoot;

    [Header("Equipment Sockets (Auto-Bound on Humanoid Bones)")]
    [SerializeField] private Transform swordHandSocket;
    [SerializeField] private Transform swordBackSocket;
    [SerializeField] private Transform shieldHandSocket;
    [SerializeField] private Transform backFashionSocket;

    [Header("Socket Fine-Tuning (DoubleL OneHand_Up Exact Alignment)")]
    [SerializeField] private Vector3 swordHandLocalPos = new Vector3(0.0307f, -0.0955f, -0.0655f);
    [SerializeField] private Vector3 swordHandLocalEuler = new Vector3(-90f, -13.7f, 4.15f);
    [SerializeField] private Vector3 swordBackLocalPos = new Vector3(0.10f, 0.14f, -0.18f);
    [SerializeField] private Vector3 swordBackLocalEuler = new Vector3(0f, 0f, -35f);
    [SerializeField] private Vector3 shieldHandLocalPos = new Vector3(0.013f, -0.05f, -0.0462f);
    [SerializeField] private Vector3 shieldHandLocalEuler = new Vector3(0f, 90f, 90f);
    [SerializeField] private Vector3 backFashionLocalPos = new Vector3(0f, 0.14f, -0.145f);
    [SerializeField] private Vector3 backFashionLocalEuler = Vector3.zero;

    [Header("Default Preview Loadout (used before network sync / Lobby fallback)")]
    [SerializeField] private string defaultWeaponId = "iron_sword";
    [SerializeField] private string defaultShieldId = "wooden_buckler";
    [SerializeField] private string defaultArmorId = "hunter_vest";
    [SerializeField] private string defaultPantsId = "leather_greaves";

    public Transform SwordHandSocket => swordHandSocket;
    public Transform SwordBackSocket => swordBackSocket;
    public Transform ShieldHandSocket => shieldHandSocket;
    public Animator ActiveAnimator => targetAnimator;
    public Transform ActiveHeadBone => targetAnimator != null && targetAnimator.isHuman ? targetAnimator.GetBoneTransform(HumanBodyBones.Head) : null;
    public bool HasEquippedWeapon => !string.IsNullOrEmpty(_appliedWeaponId) && _appliedWeaponId != "__unset__";
    public MysticVisualTheme ActiveMysticTheme { get; private set; } = MysticVisualTheme.None;
    public CharacterAppearanceConfig CurrentAppearance => _currentAppearance;

    private readonly Dictionary<string, Transform> _boneMap = new Dictionary<string, Transform>(64, StringComparer.OrdinalIgnoreCase);
    private readonly List<GameObject> _hairObjects = new List<GameObject>(4);
    private readonly List<GameObject> _armorObjects = new List<GameObject>(8);
    private readonly List<GameObject> _pantsObjects = new List<GameObject>(4);
    private readonly List<GameObject> _fashionObjects = new List<GameObject>(12);
    private readonly List<Material> _runtimeVfxMaterials = new List<Material>(24);
    private SkinnedMeshRenderer _baseBodyRenderer;
    private SkinnedMeshRenderer _eyeRenderer;
    private Material _runtimeSkinMat;
    private Material _runtimeHairMat;
    private Material _runtimeEyeMat;
    private int _appliedAppearanceCode = int.MinValue;
    private CharacterAppearanceConfig _currentAppearance = CharacterAppearanceConfig.DefaultFemale;
    private GameObject _handWeaponVisual;
    private GameObject _backWeaponVisual;
    private GameObject _shieldVisual;
    private GameObject _weaponAuraRoot;
    private GameObject _backWeaponAuraRoot;
    private Transform _haloTransform;
    private Transform _haloOuterTransform;
    private Transform _wingsTransform;
    private Transform _leftUpperArmBone;
    private Transform _leftLowerArmBone;
    private Transform _leftHandBone;
    private float _shieldlessRelaxWeight;
    private Vector3 _lastWorldPos;
    private bool _hasLastWorldPos;

    private bool _rigInitialized;
    private bool _combatStanceArmed;
    private bool _hasEquippedArmor;
    private bool _hasEquippedPants;
    private bool _managedExternally;
    private float _nextTitleSyncTime;
    private string _appliedWeaponId = "__unset__";
    private string _appliedShieldId = "__unset__";
    private string _appliedArmorId = "__unset__";
    private string _appliedPantsId = "__unset__";
    private int _appliedWeaponEnh = -1;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    public void SetManagedExternally(bool managed)
    {
        _managedExternally = managed;
    }

    private void Awake()
    {
        EnsureRigAndSockets();
    }

    private void OnEnable()
    {
        CharacterProfileManager.ActiveProfileVisualsChanged += OnActiveProfileVisualsChanged;
    }

    private void OnDisable()
    {
        CharacterProfileManager.ActiveProfileVisualsChanged -= OnActiveProfileVisualsChanged;
    }

    private void OnDestroy()
    {
        ClearRuntimeVfxMaterials();
        if (_runtimeSkinMat != null) { SafeDestroy(_runtimeSkinMat); _runtimeSkinMat = null; }
        if (_runtimeHairMat != null) { SafeDestroy(_runtimeHairMat); _runtimeHairMat = null; }
        if (_runtimeEyeMat != null) { SafeDestroy(_runtimeEyeMat); _runtimeEyeMat = null; }
    }

    private void ClearRuntimeVfxMaterials()
    {
        for (int i = 0; i < _runtimeVfxMaterials.Count; i++)
        {
            if (_runtimeVfxMaterials[i] != null)
                SafeDestroy(_runtimeVfxMaterials[i]);
        }
        _runtimeVfxMaterials.Clear();
    }

    private void Start()
    {
        if (IsStandaloneTitleHero())
        {
            SyncTitleScreenFromActiveProfile(force: true);
            return;
        }

        // หากยังไม่มีระบบ Network/Lobby มาสั่ง ApplyLoadout ให้แสดงชุดเริ่มต้นเพื่อไม่ให้ตัวละครว่างเปล่า
        if (!_managedExternally && _appliedWeaponId == "__unset__")
        {
            ApplyLoadout(defaultWeaponId, defaultShieldId, defaultArmorId, defaultPantsId, 0, force: true);
        }
    }

    private void Update()
    {
        // สำหรับตัวละครหน้าแรก (Title Screen): ตรวจซิงก์เมื่อผู้เล่นเพิ่งล็อกอินหรือเปลี่ยนโปรไฟล์ให้ชุดตรงกับในเกมเสมอ
        if (!Application.isPlaying || !IsStandaloneTitleHero()) return;
        if (Time.unscaledTime >= _nextTitleSyncTime)
        {
            _nextTitleSyncTime = Time.unscaledTime + 1.0f;
            SyncTitleScreenFromActiveProfile(force: false);
        }
    }

    private void LateUpdate()
    {
        if (!Application.isPlaying) return;

        // 1. ผ่อนแขนซ้ายลงเป็นธรรมชาติเมื่อถือดาบมือเดียวแบบไม่ได้สวมโล่ (แก้ท่ากำมือถือโล่ลมกลางอากาศ!)
        UpdateShieldlessLeftArmRelax();

        // 2. ขยับผ้าคลุม / หมุนวงแหวน Mystic / หายใจปีกพลังงานเบาๆ ให้แฟชั่นระดับสูงดูมีชีวิตชีวา
        UpdateFashionAccessoryMotion();
    }

    private void UpdateShieldlessLeftArmRelax()
    {
        if (targetAnimator == null || _leftUpperArmBone == null || _leftLowerArmBone == null) return;

        bool wantRelax = _combatStanceArmed && _shieldVisual == null;
        if (wantRelax && targetAnimator.isActiveAndEnabled && targetAnimator.runtimeAnimatorController != null)
        {
            var st = targetAnimator.GetCurrentAnimatorStateInfo(0);
            bool inAction = st.IsTag("Attack") || st.IsTag("Roll") || st.IsTag("Block")
                         || st.IsName("Slash 1") || st.IsName("Slash 2") || st.IsName("Slash 3")
                         || st.IsName("Heavy Attack") || st.IsName("Heavy Slash 1") || st.IsName("Heavy Slash 2") || st.IsName("Heavy Slash 3")
                         || st.IsName("Run Attack") || st.IsName("Block") || st.IsName("Roll") || st.IsName("Great Sword Roll") || st.IsName("Death");
            if (inAction) wantRelax = false;
        }

        float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
        _shieldlessRelaxWeight = Mathf.MoveTowards(_shieldlessRelaxWeight, wantRelax ? 1f : 0f, dt * 6f);
        if (_shieldlessRelaxWeight <= 0.001f) return;

        // ผ่อนแขนซ้ายลงข้างลำตัวด้วยทิศทาง World-Space จริง (ไม่เดาแกน Euler ของกระดูก Blender -> แขนจะไม่กางออกข้างผิดรูปเด็ดขาด!)
        Transform charRoot = transform;
        Vector3 up = charRoot.up;
        Vector3 right = charRoot.right;
        Vector3 fwd = charRoot.forward;

        // 1. ท่อนบน (ไหล่ซ้าย -> ข้อศอกซ้าย): ชี้ลงล่างข้างสะโพกซ้ายอย่างเป็นธรรมชาติ
        Vector3 curUpperDir = _leftLowerArmBone.position - _leftUpperArmBone.position;
        if (curUpperDir.sqrMagnitude > 1e-6f)
        {
            curUpperDir.Normalize();
            Vector3 targetUpperDir = (-up * 0.94f - right * 0.22f + fwd * 0.06f).normalized;
            Quaternion deltaUpper = Quaternion.FromToRotation(curUpperDir, targetUpperDir);
            Quaternion targetWorldUpper = deltaUpper * _leftUpperArmBone.rotation;
            _leftUpperArmBone.rotation = Quaternion.Slerp(_leftUpperArmBone.rotation, targetWorldUpper, _shieldlessRelaxWeight * 0.85f);
        }

        // 2. ท่อนล่าง (ข้อศอกซ้าย -> ข้อมือซ้าย): ผ่อนตรงลงข้างต้นขา เฉียงมาข้างหน้าเล็กน้อยอย่างผ่อนคลาย
        if (_leftHandBone != null)
        {
            Vector3 curLowerDir = _leftHandBone.position - _leftLowerArmBone.position;
            if (curLowerDir.sqrMagnitude > 1e-6f)
            {
                curLowerDir.Normalize();
                Vector3 targetLowerDir = (-up * 0.95f - right * 0.08f + fwd * 0.22f).normalized;
                Quaternion deltaLower = Quaternion.FromToRotation(curLowerDir, targetLowerDir);
                Quaternion targetWorldLower = deltaLower * _leftLowerArmBone.rotation;
                _leftLowerArmBone.rotation = Quaternion.Slerp(_leftLowerArmBone.rotation, targetWorldLower, _shieldlessRelaxWeight * 0.85f);
            }
        }
    }

    private void UpdateFashionAccessoryMotion()
    {
        float t = Time.unscaledTime;
        if (_haloTransform != null)
        {
            _haloTransform.localRotation = Quaternion.Euler(0f, 0f, t * 42f);
        }
        if (_haloOuterTransform != null)
        {
            _haloOuterTransform.localRotation = Quaternion.Euler(0f, 0f, -t * 26f);
        }
        if (_wingsTransform != null)
        {
            float breathX = 1.38f + Mathf.Sin(t * 2.4f) * 0.065f;
            float breathY = 1.38f + Mathf.Cos(t * 2.4f) * 0.045f;
            _wingsTransform.localScale = new Vector3(breathX, breathY, 1.38f);
        }
    }

    private void OnActiveProfileVisualsChanged()
    {
        if (!Application.isPlaying || !IsStandaloneTitleHero()) return;
        SyncTitleScreenFromActiveProfile(force: false);
    }

    private bool IsStandaloneTitleHero()
    {
        if (_managedExternally) return false;
        if (name.StartsWith("LobbyHeroVisual_", StringComparison.Ordinal) || name.StartsWith("PreviewModel_", StringComparison.Ordinal))
            return false;
        var combat = GetComponent<PlayerCombat>();
        if (combat != null && combat.IsSpawned) return false;
        return true;
    }

    public void SyncTitleScreenFromActiveProfile(bool force)
    {
        EnsureRigAndSockets();
        if (!_rigInitialized) return;

        int appearanceCode = CharacterProfileManager.GetActiveHeroAppearanceCode(CharacterIdentityId.Aurelia);
        ApplyAppearance(appearanceCode, force: force);

        if (CharacterProfileManager.TryGetActiveHeroEquippedLoadout(
                CharacterIdentityId.Aurelia,
                out string w, out string s, out string a, out string p, out int enh))
        {
            // ลิงก์ชุด/อาวุธ/โล่ตรงตามที่ผู้เล่นสวมอยู่จริงในเกม 100%
            ApplyLoadout(w, s, a, p, enh, force: force);
        }
        else
        {
            // หากยังไม่มีโปรไฟล์ Aurelia เลย ให้แสดงตัวเปล่ามือเปล่า (ตรงกับหน้าเลือกตัวละครและ Lobby 100%)
            ApplyLoadout(string.Empty, string.Empty, string.Empty, string.Empty, 0, force: force);
        }

        SetCombatStance(HasEquippedWeapon);
    }

    public void ConfigureDualRigs(Animator femaleAnim, Animator maleAnim)
    {
        femaleRigAnimator = femaleAnim;
        maleRigAnimator = maleAnim;
        if (femaleRigAnimator != null) femaleRigAnimator.gameObject.SetActive(true);
        if (maleRigAnimator != null) maleRigAnimator.gameObject.SetActive(false);
        ConfigureReferences(femaleAnim, null, null, null, null, female: true);
    }

    public void ConfigureReferences(Animator anim, Transform gearRoot, Transform handSock, Transform backSock, Transform shieldSock, bool female = true)
    {
        targetAnimator = anim;
        modularGearRoot = gearRoot;
        swordHandSocket = handSock;
        swordBackSocket = backSock;
        shieldHandSocket = shieldSock;
        backFashionSocket = null;
        isFemale = female;
        _rigInitialized = false;
        EnsureRigAndSockets();
    }

    private void DiscoverDualRigAnimators()
    {
        if (femaleRigAnimator == null)
        {
            Transform fTr = transform.Find("QuaterniusHeroVisual");
            if (fTr != null) femaleRigAnimator = fTr.GetComponent<Animator>();
        }
        if (maleRigAnimator == null)
        {
            Transform mTr = transform.Find("QuaterniusHeroVisual_Male");
            if (mTr != null) maleRigAnimator = mTr.GetComponent<Animator>();
        }
    }

    public void EnsureRigAndSockets()
    {
        if (_rigInitialized && targetAnimator != null && _boneMap.Count > 0)
            return;

        DiscoverDualRigAnimators();

        if (targetAnimator == null)
        {
            if (isFemale && femaleRigAnimator != null) targetAnimator = femaleRigAnimator;
            else if (!isFemale && maleRigAnimator != null) targetAnimator = maleRigAnimator;
            else
            {
                var capsule = GetComponent<PlayerCapsule>();
                if (capsule != null && capsule.CharacterVisual != null)
                    targetAnimator = capsule.CharacterVisual.GetComponentInChildren<Animator>(true);
                if (targetAnimator == null)
                    targetAnimator = GetComponentInChildren<Animator>(true);
            }
        }

        if (targetAnimator == null) return;

        // แคชตารางกระดูกทั้งหมดตามชื่อเพื่อใช้ Rebind SkinnedMeshRenderer ของชุด Quaternius แบบเป๊ะ 100%
        _boneMap.Clear();
        Transform[] allTransforms = targetAnimator.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < allTransforms.Length; i++)
        {
            Transform t = allTransforms[i];
            if (t != null && !_boneMap.ContainsKey(t.name))
                _boneMap[t.name] = t;
        }

        if (modularGearRoot == null || !modularGearRoot.IsChildOf(targetAnimator.transform))
        {
            Transform existingRoot = targetAnimator.transform.Find("ModularGearRoot");
            if (existingRoot == null)
            {
                var go = new GameObject("ModularGearRoot");
                go.transform.SetParent(targetAnimator.transform, false);
                existingRoot = go.transform;
            }
            modularGearRoot = existingRoot;
        }

        var cat = EquipmentVisualCatalog.Instance;
        if (cat != null)
        {
            if (!isFemale && cat.maleHasCalibratedSockets)
            {
                swordHandLocalPos = cat.maleSwordHandLocalPos;
                swordHandLocalEuler = cat.maleSwordHandLocalEuler;
                shieldHandLocalPos = cat.maleShieldHandLocalPos;
                shieldHandLocalEuler = cat.maleShieldHandLocalEuler;
            }
            else if (cat.hasCalibratedSockets)
            {
                swordHandLocalPos = cat.swordHandLocalPos;
                swordHandLocalEuler = cat.swordHandLocalEuler;
                shieldHandLocalPos = cat.shieldHandLocalPos;
                shieldHandLocalEuler = cat.shieldHandLocalEuler;
            }

            if (!isFemale && cat.maleHasCalibratedBackSockets)
            {
                swordBackLocalPos = cat.maleSwordBackLocalPos;
                swordBackLocalEuler = cat.maleSwordBackLocalEuler;
                backFashionLocalPos = cat.maleBackFashionLocalPos;
                backFashionLocalEuler = cat.maleBackFashionLocalEuler;
            }
            else if (cat.hasCalibratedBackSockets)
            {
                swordBackLocalPos = cat.swordBackLocalPos;
                swordBackLocalEuler = cat.swordBackLocalEuler;
                backFashionLocalPos = cat.backFashionLocalPos;
                backFashionLocalEuler = cat.backFashionLocalEuler;
            }
        }

        if (targetAnimator.isHuman)
        {
            _leftUpperArmBone = targetAnimator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            _leftLowerArmBone = targetAnimator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            _leftHandBone = targetAnimator.GetBoneTransform(HumanBodyBones.LeftHand);
        }

        // ค้นหา SkinnedMeshRenderer ของตัวเปล่า (Superhero_Female/Male) และดวงตา เพื่อสลับเพศ/สีผิว/สีตา และโหมดไร้ผ้าทะลุ
        _baseBodyRenderer = null;
        _eyeRenderer = null;
        foreach (var smr in targetAnimator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (smr == null) continue;
            if (modularGearRoot != null && smr.transform.IsChildOf(modularGearRoot)) continue;
            if (smr.name.IndexOf("Eye", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (_eyeRenderer == null) _eyeRenderer = smr;
                continue;
            }
            if (_baseBodyRenderer == null)
                _baseBodyRenderer = smr;
        }

        // ค้นหาหรือสร้าง Socket อาวุธและโล่บนกระดูก Humanoid จริง และอัปเดตองศาให้ตรงกับ DoubleL OneHand_Up เสมอ
        if (swordHandSocket == null || !swordHandSocket.IsChildOf(targetAnimator.transform))
            swordHandSocket = FindExistingSocket("Sword_Hand") ?? CreateSocketOnBone(HumanBodyBones.RightHand, "Sword_Hand", swordHandLocalPos, swordHandLocalEuler);
        if (swordHandSocket != null)
        {
            swordHandSocket.localPosition = swordHandLocalPos;
            swordHandSocket.localRotation = Quaternion.Euler(swordHandLocalEuler);
        }
        if (swordBackSocket == null || !swordBackSocket.IsChildOf(targetAnimator.transform))
            swordBackSocket = FindExistingSocket("Sword_Back") ?? CreateSocketOnBone(HumanBodyBones.UpperChest, "Sword_Back", swordBackLocalPos, swordBackLocalEuler, HumanBodyBones.Chest);
        if (swordBackSocket != null)
        {
            swordBackSocket.localPosition = swordBackLocalPos;
            swordBackSocket.localRotation = Quaternion.Euler(swordBackLocalEuler);
        }
        if (backFashionSocket == null || !backFashionSocket.IsChildOf(targetAnimator.transform))
            backFashionSocket = FindExistingSocket("BackFashion_Socket") ?? CreateSocketOnBone(HumanBodyBones.UpperChest, "BackFashion_Socket", backFashionLocalPos, backFashionLocalEuler, HumanBodyBones.Chest);
        if (backFashionSocket != null)
        {
            backFashionSocket.localPosition = backFashionLocalPos;
            backFashionSocket.localRotation = Quaternion.Euler(backFashionLocalEuler);
        }

        bool useLeftHandShield = cat != null && (!isFemale && cat.maleHasCalibratedSockets ? cat.maleShieldAttachToLeftHand : (cat.hasCalibratedSockets && cat.shieldAttachToLeftHand));
        HumanBodyBones shieldPrimaryBone = useLeftHandShield ? HumanBodyBones.LeftHand : HumanBodyBones.LeftLowerArm;
        HumanBodyBones shieldFallbackBone = shieldPrimaryBone == HumanBodyBones.LeftHand ? HumanBodyBones.LeftLowerArm : HumanBodyBones.LeftHand;

        if (shieldHandSocket == null || !shieldHandSocket.IsChildOf(targetAnimator.transform))
            shieldHandSocket = FindExistingSocket("Shield_Hand") ?? CreateSocketOnBone(shieldPrimaryBone, "Shield_Hand", shieldHandLocalPos, shieldHandLocalEuler, shieldFallbackBone);
        if (shieldHandSocket != null)
        {
            Transform desiredShieldParent = targetAnimator.isHuman
                ? (targetAnimator.GetBoneTransform(shieldPrimaryBone) ?? targetAnimator.GetBoneTransform(shieldFallbackBone))
                : null;
            if (desiredShieldParent != null && shieldHandSocket.parent != desiredShieldParent)
                shieldHandSocket.SetParent(desiredShieldParent, false);
            shieldHandSocket.localPosition = shieldHandLocalPos;
            shieldHandSocket.localRotation = Quaternion.Euler(shieldHandLocalEuler);
        }

        // จับชิ้นส่วนที่ Bake ไว้ใน Prefab มาเก็บในรายการ เพื่อให้ ApplyLoadout สลับชุดได้สะอาดไม่ซ้อนกัน
        AdoptPrebakedVisualChildren();

        // เติมทรงผม + คิ้วให้ตัวละครเปล่า Quaternius หากยังไม่มี
        EnsureBaseHairAttached();

        _rigInitialized = true;
    }

    private void AdoptPrebakedVisualChildren()
    {
        if (modularGearRoot != null)
        {
            for (int i = 0; i < modularGearRoot.childCount; i++)
            {
                Transform ch = modularGearRoot.GetChild(i);
                if (ch == null) continue;
                string n = ch.name;
                if (n.StartsWith("Armor_", StringComparison.OrdinalIgnoreCase) && !_armorObjects.Contains(ch.gameObject))
                    _armorObjects.Add(ch.gameObject);
                else if (n.StartsWith("Pants_", StringComparison.OrdinalIgnoreCase) && !_pantsObjects.Contains(ch.gameObject))
                    _pantsObjects.Add(ch.gameObject);
            }
        }
        if (swordHandSocket != null && _handWeaponVisual == null)
        {
            Transform w = swordHandSocket.Find("EquippedWeapon_Hand");
            if (w != null) _handWeaponVisual = w.gameObject;
        }
        if (swordBackSocket != null && _backWeaponVisual == null)
        {
            Transform w = swordBackSocket.Find("EquippedWeapon_Back");
            if (w != null) _backWeaponVisual = w.gameObject;
        }
        if (shieldHandSocket != null && _shieldVisual == null)
        {
            Transform s = shieldHandSocket.Find("EquippedShield_Visual");
            if (s != null) _shieldVisual = s.gameObject;
        }
        if (backFashionSocket != null)
        {
            for (int i = 0; i < backFashionSocket.childCount; i++)
            {
                Transform ch = backFashionSocket.GetChild(i);
                if (ch != null && ch.name.StartsWith("Fashion_", StringComparison.OrdinalIgnoreCase) && !_fashionObjects.Contains(ch.gameObject))
                    _fashionObjects.Add(ch.gameObject);
            }
        }
    }

    private Transform FindExistingSocket(string socketName)
    {
        if (targetAnimator == null) return null;
        return _boneMap.TryGetValue(socketName, out Transform found) ? found : null;
    }

    private Transform CreateSocketOnBone(HumanBodyBones primaryBone, string socketName, Vector3 localPos, Vector3 localEuler, HumanBodyBones fallbackBone = HumanBodyBones.Spine)
    {
        Transform bone = null;
        if (targetAnimator != null && targetAnimator.isHuman)
        {
            bone = targetAnimator.GetBoneTransform(primaryBone) ?? targetAnimator.GetBoneTransform(fallbackBone);
        }
        if (bone == null) bone = targetAnimator != null ? targetAnimator.transform : transform;

        Transform existing = bone.Find(socketName);
        if (existing != null) return existing;

        var sock = new GameObject(socketName).transform;
        sock.SetParent(bone, false);
        sock.localPosition = localPos;
        sock.localRotation = Quaternion.Euler(localEuler);
        sock.localScale = Vector3.one;
        _boneMap[socketName] = sock;
        return sock;
    }

    /// <summary>
    /// สลับสถานะชักอาวุธ/เก็บอาวุธ (เรียกจาก PlayerAnimationDriver.UpdateSwordVisuals หรือ Lobby Preview)
    /// </summary>
    public void SetCombatStance(bool armed)
    {
        _combatStanceArmed = armed;
        RefreshWeaponAndShieldActiveState();
    }

    private void RefreshWeaponAndShieldActiveState()
    {
        var combat = GetComponent<PlayerCombat>();
        bool effectiveArmed = _combatStanceArmed && !FishingController.IsActiveForCombat(combat);

        if (swordHandSocket != null && swordHandSocket.gameObject.activeSelf != effectiveArmed)
            swordHandSocket.gameObject.SetActive(effectiveArmed);
        if (swordBackSocket != null && swordBackSocket.gameObject.activeSelf == effectiveArmed)
            swordBackSocket.gameObject.SetActive(!effectiveArmed);
        if (shieldHandSocket != null)
        {
            bool showShield = effectiveArmed && _shieldVisual != null;
            if (shieldHandSocket.gameObject.activeSelf != showShield)
                shieldHandSocket.gameObject.SetActive(showShield);
        }
    }

    /// <summary>
    /// อัปเดตรูปลักษณ์อุปกรณ์ทั้งหมดบนตัวละคร (ดาบ, โล่, เกราะ+เกราะไหล่/ฮู้ด, กางเกง+รองเท้า และออร่าตีบวก)
    /// </summary>
    public void ApplyLoadout(string weaponId, string shieldId, string armorId, string pantsId, int weaponEnhancement = 0, bool force = false)
    {
        EnsureRigAndSockets();
        if (!_rigInitialized) return;

        weaponId = weaponId ?? string.Empty;
        shieldId = shieldId ?? string.Empty;
        armorId = armorId ?? string.Empty;
        pantsId = pantsId ?? string.Empty;
        weaponEnhancement = Mathf.Clamp(weaponEnhancement, 0, EnhancementSystem.MaxEnhancementLevel);

        bool weaponChanged = force || !string.Equals(_appliedWeaponId, weaponId, StringComparison.OrdinalIgnoreCase) || _appliedWeaponEnh != weaponEnhancement;
        bool shieldChanged = force || !string.Equals(_appliedShieldId, shieldId, StringComparison.OrdinalIgnoreCase);
        bool armorChanged = force || !string.Equals(_appliedArmorId, armorId, StringComparison.OrdinalIgnoreCase);
        bool pantsChanged = force || !string.Equals(_appliedPantsId, pantsId, StringComparison.OrdinalIgnoreCase);

        if (weaponChanged)
        {
            _appliedWeaponId = weaponId;
            _appliedWeaponEnh = weaponEnhancement;
            RebuildWeaponVisuals(weaponId, weaponEnhancement);
        }

        if (shieldChanged)
        {
            _appliedShieldId = shieldId;
            RebuildShieldVisual(shieldId);
        }

        if (armorChanged)
        {
            _appliedArmorId = armorId;
            RebuildArmorVisuals(armorId);
        }

        if (pantsChanged)
        {
            _appliedPantsId = pantsId;
            RebuildPantsVisuals(pantsId);
        }

        if (armorChanged || pantsChanged)
            UpdateBaseBodyMeshForEquippedSlots();

        UpdateActiveMysticTheme();
        RefreshWeaponAndShieldActiveState();
    }

    private void UpdateActiveMysticTheme()
    {
        ItemData armor = !string.IsNullOrEmpty(_appliedArmorId) && _appliedArmorId != "__unset__" ? ItemRegistry.Get(_appliedArmorId) : null;
        if (armor != null && armor.tier == ItemTier.Mystic)
        {
            ActiveMysticTheme = ItemData.IsMysticLightItem(armor) ? MysticVisualTheme.Light : MysticVisualTheme.Dark;
            return;
        }
        ItemData weapon = !string.IsNullOrEmpty(_appliedWeaponId) && _appliedWeaponId != "__unset__" ? ItemRegistry.Get(_appliedWeaponId) : null;
        if (weapon != null && weapon.tier == ItemTier.Mystic)
        {
            ActiveMysticTheme = ItemData.IsMysticLightItem(weapon) ? MysticVisualTheme.Light : MysticVisualTheme.Dark;
            return;
        }
        ActiveMysticTheme = MysticVisualTheme.None;
    }

    /// <summary>
    /// ปรับแต่งรูปลักษณ์ตัวละครแบบเรียลไทม์ (เพศ ชาย/หญิง, ทรงผม 6 แบบ, หนวดเครา, สีผม, สีผิว, สีตา)
    /// ซิงก์ตรงกันทั้งหน้าแรก, หน้าเลือก/แต่งตัวละคร, หน้า Lobby 8 คน และฉาก Co-op จริง
    /// </summary>
    public void ApplyAppearance(int appearanceCode, bool force = false)
    {
        EnsureRigAndSockets();
        if (!_rigInitialized) return;
        if (!force && _appliedAppearanceCode == appearanceCode) return;

        var cfg = CharacterAppearanceConfig.UnpackFromInt(appearanceCode);
        bool genderChanged = force || _appliedAppearanceCode == int.MinValue || isFemale != cfg.IsFemale;
        bool hairChanged = force || _appliedAppearanceCode == int.MinValue
            || _currentAppearance.hairStyle != cfg.hairStyle
            || _currentAppearance.beardStyle != cfg.beardStyle
            || genderChanged;

        _appliedAppearanceCode = appearanceCode;
        _currentAppearance = cfg;

        // 0. หากเปลี่ยนเพศ ให้สลับไปใช้โมเดล + โครงกระดูก + Avatar + ดวงตา + ชุดเกราะแท้ของเพศนั้น 100%!
        if (genderChanged)
        {
            SwitchActiveGenderRig(cfg.IsFemale);
        }

        // 1. อัปเดตสีผิว, สีผม, สีตา (สีตาใช้ Texture ม่านตา 7 สี คงตาขาวบริสุทธิ์!)
        ApplyAppearanceMaterials();

        // 2. อัปเดตเมชตัวเปล่าของเพศที่ใช้งานอยู่จริง (ไร้ผ้าทะลุ ไร้ Error)
        UpdateBaseBodyMeshForEquippedSlots();

        // 3. สลับทรงผม/คิ้ว/หนวดเครา (ไม่โดน PreserveSkin เขียนทับคิ้วชาย!)
        if (hairChanged)
        {
            RebuildHairVisuals();
        }
        else
        {
            Material hairMat = GetCurrentHairMaterial();
            if (hairMat != null)
            {
                for (int i = 0; i < _hairObjects.Count; i++)
                {
                    if (_hairObjects[i] == null) continue;
                    foreach (var r in _hairObjects[i].GetComponentsInChildren<Renderer>(true))
                        ApplySingleMaterial(r, hairMat);
                }
            }
        }

        // 4. หากเปลี่ยนเพศให้สร้างอุปกรณ์ทั้งหมดบนโครงกระดูกเพศใหม่, หากเปลี่ยนแค่สีผิวให้รีเฟรชช่วงผิวบนชุดเกราะ
        if (genderChanged)
        {
            string w = _appliedWeaponId == "__unset__" ? string.Empty : _appliedWeaponId;
            string s = _appliedShieldId == "__unset__" ? string.Empty : _appliedShieldId;
            string a = _appliedArmorId == "__unset__" ? string.Empty : _appliedArmorId;
            string p = _appliedPantsId == "__unset__" ? string.Empty : _appliedPantsId;
            int enh = Mathf.Max(0, _appliedWeaponEnh);
            if (_appliedWeaponId != "__unset__")
            {
                ApplyLoadout(w, s, a, p, enh, force: true);
            }
            else
            {
                UpdateBaseBodyMeshForEquippedSlots();
            }
        }
        else
        {
            if (_appliedArmorId != "__unset__" && !string.IsNullOrEmpty(_appliedArmorId))
                RefreshSkinSlotsOnModularBucket(_armorObjects);
            if (_appliedPantsId != "__unset__" && !string.IsNullOrEmpty(_appliedPantsId))
                RefreshSkinSlotsOnModularBucket(_pantsObjects);
        }
    }

    private void SwitchActiveGenderRig(bool targetFemale)
    {
        DiscoverDualRigAnimators();
        Animator desiredAnim = targetFemale ? femaleRigAnimator : maleRigAnimator;
        if (desiredAnim == null)
        {
            isFemale = targetFemale;
            return;
        }

        if (targetAnimator == desiredAnim && desiredAnim.gameObject.activeSelf && isFemale == targetFemale)
            return;

        // เก็บ Hitbox / BladeBase / BladeTip ไว้ที่ Root ชั่วคราวก่อนสลับโครงกระดูก
        Transform hitbox = FindNamedChildOnRig(swordHandSocket, "WeaponHitbox");
        Transform bladeBase = FindNamedChildOnRig(swordHandSocket, "BladeBase");
        Transform bladeTip = FindNamedChildOnRig(swordHandSocket, "BladeTip");
        if (hitbox != null) hitbox.SetParent(transform, false);
        if (bladeBase != null) bladeBase.SetParent(transform, false);
        if (bladeTip != null) bladeTip.SetParent(transform, false);

        // เคลียร์ชิ้นส่วน Modular บนโครงกระดูกเก่าให้สะอาดก่อนซ่อน
        ClearObject(ref _weaponAuraRoot);
        ClearObject(ref _backWeaponAuraRoot);
        ClearObject(ref _handWeaponVisual);
        ClearObject(ref _backWeaponVisual);
        ClearObject(ref _shieldVisual);
        ClearObjectList(_hairObjects);
        ClearObjectList(_armorObjects);
        ClearObjectList(_pantsObjects);
        ClearObjectList(_fashionObjects);
        _haloTransform = null;
        _haloOuterTransform = null;
        _wingsTransform = null;

        int activeLayer = targetAnimator != null ? targetAnimator.gameObject.layer : gameObject.layer;

        if (femaleRigAnimator != null) femaleRigAnimator.gameObject.SetActive(targetFemale);
        if (maleRigAnimator != null) maleRigAnimator.gameObject.SetActive(!targetFemale);

        isFemale = targetFemale;
        targetAnimator = desiredAnim;
        modularGearRoot = null;
        swordHandSocket = null;
        swordBackSocket = null;
        shieldHandSocket = null;
        backFashionSocket = null;
        _rigInitialized = false;

        SetLayerRecursively(desiredAnim.gameObject, activeLayer);
        EnsureRigAndSockets();

        // ย้าย Hitbox / BladeBase / BladeTip เข้า Socket มือขวาของเพศใหม่
        if (swordHandSocket != null)
        {
            if (hitbox != null) { hitbox.SetParent(swordHandSocket, false); hitbox.localPosition = new Vector3(0f, 0.55f, 0f); hitbox.localRotation = Quaternion.identity; hitbox.localScale = Vector3.one; }
            if (bladeBase != null) { bladeBase.SetParent(swordHandSocket, false); bladeBase.localPosition = new Vector3(0f, 0.12f, 0f); bladeBase.localRotation = Quaternion.identity; bladeBase.localScale = Vector3.one; }
            if (bladeTip != null) { bladeTip.SetParent(swordHandSocket, false); bladeTip.localPosition = new Vector3(0f, 1.15f, 0f); bladeTip.localRotation = Quaternion.identity; bladeTip.localScale = Vector3.one; }
        }

        // แจ้งคอมโพเนนต์ขับเคลื่อนอนิเมชัน/การต่อสู้/ฟันดาบให้สลับไปขับ Animator ของเพศใหม่ทันที!
        if (Application.isPlaying)
        {
            var capsule = GetComponent<PlayerCapsule>();
            capsule?.RebindVisualRig(desiredAnim.transform, desiredAnim);

            var animDriver = GetComponent<PlayerAnimationDriver>();
            animDriver?.RebindVisualRig(desiredAnim, swordHandSocket != null ? swordHandSocket.gameObject : null, swordBackSocket != null ? swordBackSocket.gameObject : null);

            var combat = GetComponent<PlayerCombat>();
            combat?.RebindVisualRig(desiredAnim);

            var slashVfx = GetComponent<SwordWindSlashVFX>();
            slashVfx?.RebindVisualRig(desiredAnim, swordHandSocket);
        }
    }

    private static Transform FindNamedChildOnRig(Transform parent, string childName)
    {
        return parent != null ? parent.Find(childName) : null;
    }

    private void ApplyAppearanceMaterials()
    {
        var cat = EquipmentVisualCatalog.Instance;
        if (cat == null) return;

        Material skinMat = GetCurrentSkinMaterial();
        Material eyeMat = GetCurrentEyeMaterial();

        if (_baseBodyRenderer != null && skinMat != null)
        {
            // รักษาช่อง Eye submesh (ถ้ามีอยู่ในเมชเดียวกัน) ไม่ให้โดนสีผิวเขียนทับตาขาว!
            Material[] orig = _baseBodyRenderer.sharedMaterials;
            int count = Mathf.Max(1, orig != null ? orig.Length : 1);
            var arr = new Material[count];
            for (int i = 0; i < count; i++)
            {
                string mn = (orig != null && i < orig.Length && orig[i] != null) ? orig[i].name : string.Empty;
                bool isEyeSlot = mn.IndexOf("Eye", StringComparison.OrdinalIgnoreCase) >= 0;
                arr[i] = (isEyeSlot && eyeMat != null) ? eyeMat : skinMat;
            }
            _baseBodyRenderer.sharedMaterials = arr;
        }

        if (_eyeRenderer != null && eyeMat != null)
            ApplySingleMaterial(_eyeRenderer, eyeMat);
    }

    private Material GetCurrentSkinMaterial()
    {
        var cat = EquipmentVisualCatalog.Instance;
        if (cat == null) return null;

        bool dark = _currentAppearance.UsesDarkSkinBase;
        Material baseAsset = isFemale
            ? (dark && cat.femaleSkinDarkMaterial != null ? cat.femaleSkinDarkMaterial : cat.femaleSkinMaterial)
            : (dark && cat.maleSkinDarkMaterial != null ? cat.maleSkinDarkMaterial : cat.maleSkinMaterial);
        if (baseAsset == null) return null;
        if (!Application.isPlaying) return baseAsset;

        if (_runtimeSkinMat == null)
            _runtimeSkinMat = new Material(baseAsset);
        else
            _runtimeSkinMat.CopyPropertiesFromMaterial(baseAsset);

        Color tint = _currentAppearance.GetSkinTint();
        if (_runtimeSkinMat.HasProperty(BaseColorId)) _runtimeSkinMat.SetColor(BaseColorId, tint);
        if (_runtimeSkinMat.HasProperty("_Color")) _runtimeSkinMat.SetColor("_Color", tint);
        return _runtimeSkinMat;
    }

    private Material GetCurrentHairMaterial()
    {
        var cat = EquipmentVisualCatalog.Instance;
        if (cat == null || cat.hairMaterial == null) return null;
        if (!Application.isPlaying) return cat.hairMaterial;

        if (_runtimeHairMat == null)
            _runtimeHairMat = new Material(cat.hairMaterial);

        Color hc = _currentAppearance.GetHairColor();
        if (_runtimeHairMat.HasProperty(BaseColorId)) _runtimeHairMat.SetColor(BaseColorId, hc);
        if (_runtimeHairMat.HasProperty("_Color")) _runtimeHairMat.SetColor("_Color", hc);
        return _runtimeHairMat;
    }

    private Material GetCurrentEyeMaterial()
    {
        var cat = EquipmentVisualCatalog.Instance;
        if (cat == null) return null;

        int idx = Mathf.Clamp(_currentAppearance.eyeColorIndex, 0, CharacterAppearanceConfig.EyeColorCount - 1);
        if (cat.eyeColorMaterials != null && idx < cat.eyeColorMaterials.Length && cat.eyeColorMaterials[idx] != null)
            return cat.eyeColorMaterials[idx];

        if (cat.eyeMaterial == null) return null;
        if (!Application.isPlaying) return cat.eyeMaterial;

        if (_runtimeEyeMat == null)
            _runtimeEyeMat = new Material(cat.eyeMaterial);

        Color ec = _currentAppearance.GetEyeColor();
        if (_runtimeEyeMat.HasProperty(BaseColorId)) _runtimeEyeMat.SetColor(BaseColorId, ec);
        if (_runtimeEyeMat.HasProperty("_Color")) _runtimeEyeMat.SetColor("_Color", ec);
        return _runtimeEyeMat;
    }

    private void RefreshSkinSlotsOnModularBucket(List<GameObject> bucket)
    {
        Material skinMat = GetCurrentSkinMaterial();
        if (skinMat == null || bucket == null) return;
        for (int i = 0; i < bucket.Count; i++)
        {
            var go = bucket[i];
            if (go == null) continue;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                Material[] mats = r.sharedMaterials;
                bool changed = false;
                for (int m = 0; m < mats.Length; m++)
                {
                    if (mats[m] == null) continue;
                    string mn = mats[m].name;
                    if (mn.IndexOf("Skin", StringComparison.OrdinalIgnoreCase) >= 0 || mats[m] == _runtimeSkinMat)
                    {
                        mats[m] = skinMat;
                        changed = true;
                    }
                }
                if (changed) r.sharedMaterials = mats;
            }
        }
    }

    private void RebuildHairVisuals()
    {
        ClearObjectList(_hairObjects);
        if (modularGearRoot == null) return;
        var cat = EquipmentVisualCatalog.Instance;
        if (cat == null) return;

        Material hairMat = GetCurrentHairMaterial() ?? cat.hairMaterial;

        // 1. ทรงผมหลัก (0..4 มีโมเดล, 5 = โล้น)
        GameObject hairPrefab = null;
        int idx = Mathf.Clamp(_currentAppearance.hairStyle, 0, CharacterAppearanceConfig.HairStyleCount - 1);
        if (cat.hairStylePrefabs != null && idx < cat.hairStylePrefabs.Length)
            hairPrefab = cat.hairStylePrefabs[idx];
        else if (idx == 0)
            hairPrefab = cat.femaleDefaultHairPrefab;
        else if (idx == 1)
            hairPrefab = cat.femaleBunsHairPrefab;
        else if (idx == 2)
            hairPrefab = cat.maleDefaultHairPrefab;

        if (hairPrefab != null)
            AttachModularSkinnedPart(hairPrefab, "Hair_Primary", hairMat, _hairObjects, preserveSkinSlots: false);

        // 2. คิ้วตามเพศ (preserveSkinSlots: false เพื่อป้องกัน Eyebrows_Regular ของผู้ชายโดนสีผิวเขียนทับ!)
        GameObject browPrefab = isFemale ? cat.femaleEyebrowsPrefab : cat.maleEyebrowsPrefab;
        if (browPrefab != null)
            AttachModularSkinnedPart(browPrefab, "Hair_Eyebrows", hairMat, _hairObjects, preserveSkinSlots: false);

        // 3. หนวดเครา (เลือกเปิด/ปิดได้อิสระ)
        if (_currentAppearance.beardStyle > 0 && cat.hairBeardPrefab != null)
            AttachModularSkinnedPart(cat.hairBeardPrefab, "Hair_Beard", hairMat, _hairObjects, preserveSkinSlots: false);

        // แสดงทรงผมหลักเสมอแม้สวมฮู้ด/ชุดคลุมหัว (ตามคำขอผู้เล่น: ไม่ซ่อนผมให้ดูหัวโล้นใต้ฮู้ด)
        SetHairVisible(true);
    }

    private void UpdateBaseBodyMeshForEquippedSlots(bool forceRebind = false)
    {
        if (_baseBodyRenderer == null) return;
        var cat = EquipmentVisualCatalog.Instance;
        if (cat == null) return;

        Mesh full = isFemale ? cat.femaleFullBodyMesh : (cat.maleFullBodyMesh != null ? cat.maleFullBodyMesh : cat.femaleFullBodyMesh);
        Mesh headOnly = isFemale ? cat.femaleHeadOnlyMesh : (cat.maleHeadOnlyMesh != null ? cat.maleHeadOnlyMesh : cat.femaleHeadOnlyMesh);
        Mesh headAndLegs = isFemale ? cat.femaleHeadAndLegsMesh : (cat.maleHeadAndLegsMesh != null ? cat.maleHeadAndLegsMesh : cat.femaleHeadAndLegsMesh);
        Mesh headAndTorso = isFemale ? cat.femaleHeadAndTorsoMesh : (cat.maleHeadAndTorsoMesh != null ? cat.maleHeadAndTorsoMesh : cat.femaleHeadAndTorsoMesh);

        Mesh targetMesh;
        if (_hasEquippedArmor && _hasEquippedPants)
            targetMesh = headOnly != null ? headOnly : full;
        else if (_hasEquippedArmor)
            targetMesh = headAndLegs != null ? headAndLegs : full;
        else if (_hasEquippedPants)
            targetMesh = headAndTorso != null ? headAndTorso : full;
        else
            targetMesh = full != null ? full : _baseBodyRenderer.sharedMesh;

        if (targetMesh != null && _baseBodyRenderer.sharedMesh != targetMesh)
        {
            _baseBodyRenderer.sharedMesh = targetMesh;
        }
    }

    private void EnsureBaseHairAttached()
    {
        if (_hairObjects.Count > 0 || modularGearRoot == null) return;

        // หาก Prefab ประกอบผมไว้แล้วตอนสร้าง (Editor Builder) ให้จับมาเก็บในรายการแทนการสร้างซ้ำ
        for (int i = 0; i < modularGearRoot.childCount; i++)
        {
            Transform ch = modularGearRoot.GetChild(i);
            if (ch != null && ch.name.StartsWith("Hair_", StringComparison.OrdinalIgnoreCase))
                _hairObjects.Add(ch.gameObject);
        }
        if (_hairObjects.Count > 0) return;

        var cat = EquipmentVisualCatalog.Instance;
        if (cat == null) return;

        GameObject hairPrefab = isFemale ? cat.femaleDefaultHairPrefab : cat.maleDefaultHairPrefab;
        GameObject browPrefab = isFemale ? cat.femaleEyebrowsPrefab : cat.maleEyebrowsPrefab;
        if (hairPrefab != null)
            AttachModularSkinnedPart(hairPrefab, "Hair_Primary", cat.hairMaterial, _hairObjects, preserveSkinSlots: false);
        if (browPrefab != null)
            AttachModularSkinnedPart(browPrefab, "Hair_Eyebrows", cat.hairMaterial, _hairObjects, preserveSkinSlots: false);
    }

    private void RebuildWeaponVisuals(string weaponId, int weaponEnhancement)
    {
        ClearObject(ref _weaponAuraRoot);
        ClearObject(ref _backWeaponAuraRoot);
        ClearObject(ref _handWeaponVisual);
        ClearObject(ref _backWeaponVisual);
        ClearRuntimeVfxMaterials();

        var cat = EquipmentVisualCatalog.Instance;
        if (cat == null) return;

        // หากผู้เล่นยังไม่ได้สวมอาวุธ (ว่างเปล่า) -> มือเปล่าตามของที่สวมจริง
        if (string.IsNullOrEmpty(weaponId)) return;

        ItemData item = ItemRegistry.Get(weaponId);
        GameObject prefab = cat.ResolveWeaponPrefab(item);
        if (prefab == null) return;

        bool isBronzeQuaternius = prefab == cat.swordBronzePrefab || prefab == cat.axeBronzePrefab;
        float tierScale = ComputeWeaponScale(item);

        if (swordHandSocket != null)
        {
            _handWeaponVisual = SpawnWeaponMeshInstance(prefab, swordHandSocket, "EquippedWeapon_Hand", item, isBronzeQuaternius, tierScale);
            if (Application.isPlaying && _handWeaponVisual != null)
                _weaponAuraRoot = AttachTierWeaponAura(_handWeaponVisual.transform, item, weaponEnhancement, isBackSheathed: false);
        }

        if (swordBackSocket != null)
        {
            _backWeaponVisual = SpawnWeaponMeshInstance(prefab, swordBackSocket, "EquippedWeapon_Back", item, isBronzeQuaternius, tierScale * 0.84f);
            if (Application.isPlaying && _backWeaponVisual != null)
                _backWeaponAuraRoot = AttachTierWeaponAura(_backWeaponVisual.transform, item, weaponEnhancement, isBackSheathed: true);
        }
    }

    private void RebuildShieldVisual(string shieldId)
    {
        ClearObject(ref _shieldVisual);
        if (string.IsNullOrEmpty(shieldId) || shieldHandSocket == null) return;

        var cat = EquipmentVisualCatalog.Instance;
        if (cat == null) return;

        ItemData item = ItemRegistry.Get(shieldId);
        GameObject prefab = cat.ResolveShieldPrefab(item);
        if (prefab == null) return;

        bool isWoodenQuaternius = prefab == cat.shieldWoodenPrefab;
        float tierScale = item != null ? item.tier switch
        {
            ItemTier.Normal => 0.85f,
            ItemTier.Rare => 0.80f,
            ItemTier.Epic => 0.84f,
            ItemTier.Legendary => 0.88f,
            ItemTier.Mythic => 0.92f,
            ItemTier.Mystic => 0.96f,
            _ => 0.80f
        } : 0.80f;

        GameObject go = Instantiate(prefab, shieldHandSocket);
        go.name = "EquippedShield_Visual";
        if (isWoodenQuaternius)
        {
            go.transform.localPosition = cat.woodenShieldOffsetPos;
            go.transform.localRotation = Quaternion.Euler(cat.woodenShieldOffsetEuler);
            go.transform.localScale = Vector3.one * (cat.woodenShieldNormScale * tierScale);
        }
        else
        {
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * tierScale;
        }
        StripPhysicsFromVisual(go);
        SetLayerRecursively(go, shieldHandSocket.gameObject.layer);
        Material shieldMat = isWoodenQuaternius && cat.weaponTrimPropsMaterial != null
            ? cat.weaponTrimPropsMaterial
            : cat.ResolveWeaponMaterial(item);
        ApplyEquipmentMaterialAndTierTint(go, item, shieldMat, cat.weaponTrimMetalMaterial, isQuaterniusMesh: isWoodenQuaternius);
        _shieldVisual = go;
    }

    private void RebuildArmorVisuals(string armorId)
    {
        ClearObjectList(_armorObjects);
        ClearObjectList(_fashionObjects);
        _haloTransform = null;
        _haloOuterTransform = null;
        _wingsTransform = null;
        _hasEquippedArmor = false;
        var cat = EquipmentVisualCatalog.Instance;
        if (cat == null) return;

        ItemData item = !string.IsNullOrEmpty(armorId) ? ItemRegistry.Get(armorId) : null;
        if (item == null)
        {
            // ไม่ได้สวมเกราะ -> แสดงลำตัวเปล่า (ตัวละครเริ่มต้นรอฟาร์มของมาสวม!) + แสดงผมปกติ
            SetHairVisible(true);
            return;
        }

        _hasEquippedArmor = true;
        Material mat = cat.ResolveOutfitMaterial(item);
        bool useRangerSet = item.tier >= ItemTier.Epic;
        bool addPauldrons = item.tier >= ItemTier.Rare;
        bool addHood = item.tier >= ItemTier.Mythic;

        GameObject bodyPrefab = isFemale
            ? (useRangerSet ? cat.femaleRangerBody : cat.femalePeasantBody)
            : (useRangerSet ? cat.maleRangerBody : cat.malePeasantBody);
        GameObject armsPrefab = isFemale
            ? (useRangerSet ? cat.femaleRangerArms : cat.femalePeasantArms)
            : (useRangerSet ? cat.maleRangerArms : cat.malePeasantArms);
        GameObject pauldronPrefab = isFemale ? cat.femaleRangerPauldrons : cat.maleRangerPauldrons;
        GameObject hoodPrefab = isFemale ? cat.femaleRangerHood : cat.maleRangerHood;

        // สำหรับชุดเกราะระดับสูง (Epic -> Mystic: Ranger Set) ย้อมสีชุดเกราะทั้งชิ้นไม่เปิดช่องผิวหนัง (แก้บั๊กผู้ชายเสื้อขาดกลางหลัง + เสื้อ/แขนสีเดียวกันเป๊ะ 100%!)
        bool keepSkin = !useRangerSet;
        if (bodyPrefab != null)
            AttachModularSkinnedPart(bodyPrefab, "Armor_Body", mat, _armorObjects, preserveSkinSlots: keepSkin);
        if (armsPrefab != null)
            AttachModularSkinnedPart(armsPrefab, "Armor_Arms", mat, _armorObjects, preserveSkinSlots: keepSkin);
        if (addPauldrons && pauldronPrefab != null)
            AttachModularSkinnedPart(pauldronPrefab, "Armor_Pauldrons", mat, _armorObjects, preserveSkinSlots: false);
        if (addHood && hoodPrefab != null)
            AttachModularSkinnedPart(hoodPrefab, "Armor_Hood", mat, _armorObjects, preserveSkinSlots: false);

        // เติมแฟชั่นเฉพาะระดับสูงให้มองปุ๊บรู้ระดับปั๊บ (Legendary+ ผ้าคลุม 3D / Mythic ละอองไฟ / Mystic วงแหวน+ปีกพลังงาน!)
        RebuildTierFashionAccessories(item, cat);

        // แสดงทรงผมหลักเสมอแม้สวมฮู้ด/ชุดคลุมหัว (ไม่ซ่อนผมจนหัวโล้นใต้ฮู้ด!)
        SetHairVisible(true);
    }

    private void RebuildTierFashionAccessories(ItemData armorItem, EquipmentVisualCatalog cat)
    {
        if (armorItem == null || cat == null || backFashionSocket == null) return;
        if (armorItem.tier < ItemTier.Mythic) return;

        int layer = backFashionSocket.gameObject.layer;

        // ไม่มีผ้าคลุม ไม่มีปีกแข็ง และไม่ครอบเชลล์ทับเสื้อด้านบนอย่างเดียว (เพื่อให้สีเสื้อและกางเกงเซตดำ/แสงส้มเหมือนกัน 100%!)
        // ใช้เอฟเฟกต์ระดับ AAA จาก Magic Effects FREE (Hovl Studio) ผสานกับวงแหวนเรืองแสงสมส่วน!
        if (armorItem.tier == ItemTier.Mystic)
        {
            bool isLight = ItemData.IsMysticLightItem(armorItem);
            Material energyMat = isLight ? cat.mysticEnergyLightMat : cat.mysticEnergyDarkMat;
            if (energyMat != null && cat.mysticHaloMesh != null)
            {
                // วงแหวนศักดิ์สิทธิ์/สุริยุปราคาชั้นเดียวสมส่วนหมุนนุ่มนวลหลังศีรษะ (ไม่เทอะทะและไม่ทับดาบ)
                var haloInner = CreateStaticFashionPart("Fashion_MysticHalo_Inner", cat.mysticHaloMesh, energyMat, backFashionSocket,
                    new Vector3(0f, 0.24f, -0.15f), Quaternion.identity, Vector3.one * 0.72f, layer);
                _haloTransform = haloInner.transform;
                _fashionObjects.Add(haloInner);
            }

            if (Application.isPlaying)
            {
                AttachMysticGodTierAura(isLight, cat, layer);
            }
        }
        else if (armorItem.tier == ItemTier.Mythic)
        {
            if (Application.isPlaying && cat.hovlPlexusAuraPrefab != null && targetAnimator != null)
            {
                SpawnHovlAuraPrefab(cat.hovlPlexusAuraPrefab, "Fashion_MythicHovlPlexus", targetAnimator.transform,
                    new Vector3(0f, 0.85f, 0f), 0.48f, new Color(1.0f, 0.22f, 0.16f, 1f), alphaScale: 0.42f, emissionScale: 0.45f, layer: layer, isPreviewLayer: layer == 31);
            }
        }
    }

    private void SpawnHovlAuraPrefab(GameObject prefab, string objName, Transform parent, Vector3 localPos, float scale, Color tintRgb, float alphaScale, float emissionScale, int layer, bool isPreviewLayer)
    {
        if (prefab == null || parent == null) return;
        GameObject inst = Instantiate(prefab, parent);
        inst.name = objName;
        inst.transform.localPosition = localPos;
        inst.transform.localRotation = Quaternion.identity;
        inst.transform.localScale = Vector3.one * scale;
        StripPhysicsFromVisual(inst);
        foreach (var aud in inst.GetComponentsInChildren<AudioSource>(true)) SafeDestroy(aud);
        // ปิด PointLight ทั้งหมดทันทีก่อนใช้งาน (ห้าม Destroy ทันทีเฟรมเดียวกับ Instantiate/Camera.Render เพื่อกัน URP 6 RenderGraph ForwardLights NRE!)
        foreach (var l in inst.GetComponentsInChildren<Light>(true))
        {
            if (l == null) continue;
            l.enabled = false;
            l.intensity = 0f;
            l.range = 0f;
            l.cullingMask = 0;
        }

        // เปลี่ยนเฉพาะโทนสี RGB โดยรักษาความโปร่งใส (Alpha) เดิมของ Hovl Studio ไว้และคุม Emission ให้เบา FPS ลื่นไม่บังตัว!
        var systems = inst.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            var ps = systems[i];
            if (ps == null) continue;
            var psLights = ps.lights;
            if (psLights.enabled) psLights.enabled = false;
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.maxParticles = Mathf.Clamp(Mathf.RoundToInt(main.maxParticles * emissionScale), 4, 24);
            if (isPreviewLayer)
                main.simulationSpace = ParticleSystemSimulationSpace.Local;

            Color origCol = main.startColor.color;
            float preservedA = Mathf.Clamp01((origCol.a > 0.01f ? origCol.a : 0.75f) * alphaScale);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(tintRgb.r, tintRgb.g, tintRgb.b, preservedA));

            var em = ps.emission;
            if (em.enabled && em.rateOverTimeMultiplier > 0.01f)
                em.rateOverTimeMultiplier = Mathf.Clamp(em.rateOverTimeMultiplier * emissionScale, 0.5f, 14f);

            var colLife = ps.colorOverLifetime;
            if (colLife.enabled && colLife.color.mode == ParticleSystemGradientMode.Gradient && colLife.color.gradient != null)
            {
                var origGrad = colLife.color.gradient;
                var newGrad = new Gradient();
                var origAlphaKeys = origGrad.alphaKeys;
                var scaledAlpha = new GradientAlphaKey[origAlphaKeys.Length];
                for (int k = 0; k < origAlphaKeys.Length; k++)
                    scaledAlpha[k] = new GradientAlphaKey(Mathf.Clamp01(origAlphaKeys[k].alpha * alphaScale), origAlphaKeys[k].time);
                newGrad.SetKeys(
                    new[] { new GradientColorKey(Color.Lerp(tintRgb, Color.white, 0.22f), 0f), new GradientColorKey(tintRgb, 1f) },
                    scaledAlpha);
                colLife.color = new ParticleSystem.MinMaxGradient(newGrad);
            }
            ps.Play(true);
        }

        SetLayerRecursively(inst, layer);
        _fashionObjects.Add(inst);
    }

    private void AttachMysticArmorEnergyShells(bool isLight, EquipmentVisualCatalog cat, int layer)
    {
        if (modularGearRoot == null) return;
        Shader auraShader = (cat != null && cat.weaponBladeAuraShader != null)
            ? cat.weaponBladeAuraShader
            : Shader.Find("KingdomOfTheTitans/URP/WeaponBladeAura");
        if (auraShader == null) return;

        var shellMat = new Material(auraShader);
        _runtimeVfxMaterials.Add(shellMat);

        Texture2D flowTex = cat != null ? (cat.vfxSlipstreamTex != null ? cat.vfxSlipstreamTex : cat.vfxMistTex) : null;
        if (flowTex != null && shellMat.HasProperty("_MainTex")) shellMat.SetTexture("_MainTex", flowTex);
        if (shellMat.HasProperty("_CoreColor"))
            shellMat.SetColor("_CoreColor", isLight ? new Color(1.00f, 0.86f, 0.42f, 1f) : new Color(0.56f, 0.14f, 0.98f, 1f));
        if (shellMat.HasProperty("_EdgeColor"))
            shellMat.SetColor("_EdgeColor", isLight ? ItemData.MysticLightOrange : new Color(0.28f, 0.04f, 0.72f, 1f));
        if (shellMat.HasProperty("_ShellExpand")) shellMat.SetFloat("_ShellExpand", 0.0035f);
        if (shellMat.HasProperty("_FresnelPower")) shellMat.SetFloat("_FresnelPower", 3.8f);
        if (shellMat.HasProperty("_NoiseTiling")) shellMat.SetVector("_NoiseTiling", new Vector4(0.04f, 0.06f, 0f, 0f));
        if (shellMat.HasProperty("_Intensity")) shellMat.SetFloat("_Intensity", isLight ? 0.82f : 0.78f);
        if (shellMat.HasProperty("_ScrollSpeed")) shellMat.SetVector("_ScrollSpeed", new Vector4(0.25f, isLight ? -1.4f : 1.6f, 0f, 0f));
        if (shellMat.HasProperty("_PulseSpeed")) shellMat.SetFloat("_PulseSpeed", isLight ? 2.6f : 3.0f);

        for (int i = 0; i < _armorObjects.Count; i++)
        {
            var armorObj = _armorObjects[i];
            if (armorObj == null) continue;
            var srcSmr = armorObj.GetComponent<SkinnedMeshRenderer>();
            if (srcSmr == null || srcSmr.sharedMesh == null) continue;

            var shellGo = new GameObject($"Fashion_MysticShell_{i}");
            shellGo.transform.SetParent(modularGearRoot, false);
            shellGo.transform.localPosition = Vector3.zero;
            shellGo.transform.localRotation = Quaternion.identity;
            shellGo.transform.localScale = Vector3.one;
            shellGo.layer = layer;

            var dstSmr = shellGo.AddComponent<SkinnedMeshRenderer>();
            dstSmr.sharedMesh = srcSmr.sharedMesh;
            dstSmr.bones = srcSmr.bones;
            dstSmr.rootBone = srcSmr.rootBone;
            dstSmr.updateWhenOffscreen = true;
            dstSmr.shadowCastingMode = ShadowCastingMode.Off;
            dstSmr.receiveShadows = false;
            ApplySingleMaterial(dstSmr, shellMat);

            _fashionObjects.Add(shellGo);
        }
    }

    private void AttachMysticGodTierAura(bool isLight, EquipmentVisualCatalog cat, int layer)
    {
        if (!Application.isPlaying || cat == null) return;
        bool isPreviewLayer = layer == 31;
        Transform bodyRoot = targetAnimator != null ? targetAnimator.transform : transform;

        // เอฟเฟกต์พอดีตัว สวยคมชัด ไม่บังตัวละคร และไม่กินเฟรม (ใช้เฉพาะ Hovl Studio 2 ชิ้นกะทัดรัด — ตัดควันฟุ้ง 8m และเลเยอร์ซ้อนออกทั้งหมด!)
        if (isLight)
        {
            Color sunOrange = ItemData.MysticLightOrange;
            if (cat.hovlStarAuraPrefab != null)
                SpawnHovlAuraPrefab(cat.hovlStarAuraPrefab, "Fashion_Hovl_StarAuraLight", bodyRoot, new Vector3(0f, 0.90f, 0f), 0.50f, sunOrange, alphaScale: 0.45f, emissionScale: 0.42f, layer: layer, isPreviewLayer: isPreviewLayer);
            if (!isPreviewLayer && cat.hovlMagicCircleLightPrefab != null)
                SpawnHovlAuraPrefab(cat.hovlMagicCircleLightPrefab, "Fashion_Hovl_RunicCircleLight", bodyRoot, new Vector3(0f, 0.04f, 0f), 0.44f, sunOrange, alphaScale: 0.42f, emissionScale: 0.55f, layer: layer, isPreviewLayer: false);
        }
        else
        {
            Color voidViolet = new Color(0.58f, 0.14f, 1.00f, 1f);
            if (cat.hovlLightningAuraPrefab != null)
                SpawnHovlAuraPrefab(cat.hovlLightningAuraPrefab, "Fashion_Hovl_LightningDark", bodyRoot, new Vector3(0f, 0.92f, 0f), 0.50f, voidViolet, alphaScale: 0.48f, emissionScale: 0.42f, layer: layer, isPreviewLayer: isPreviewLayer);
            if (!isPreviewLayer && cat.hovlMagicCircleDarkPrefab != null)
                SpawnHovlAuraPrefab(cat.hovlMagicCircleDarkPrefab, "Fashion_Hovl_RunicCircleDark", bodyRoot, new Vector3(0f, 0.04f, 0f), 0.44f, voidViolet, alphaScale: 0.46f, emissionScale: 0.55f, layer: layer, isPreviewLayer: false);
        }
    }

    private static GameObject CreateStaticFashionPart(string objName, Mesh mesh, Material mat, Transform parent, Vector3 localPos, Quaternion localRot, Vector3 localScale, int layer)
    {
        var go = new GameObject(objName);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = localRot;
        go.transform.localScale = localScale;
        go.layer = layer;

        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.On;
        mr.receiveShadows = true;
        return go;
    }

    private void AttachBackFashionParticles(Color auraColor, int layer, float rate)
    {
        if (!Application.isPlaying || backFashionSocket == null) return;
        var cat = EquipmentVisualCatalog.Instance;
        Texture2D mistTex = cat != null ? cat.vfxMistTex : null;
        Texture2D flareTex = cat != null ? cat.vfxFlareTex : null;

        var root = new GameObject("Fashion_BackAuraVFX");
        root.transform.SetParent(backFashionSocket, false);
        root.transform.localPosition = new Vector3(0f, 0.02f, -0.14f);
        root.layer = layer;

        // 1. ละอองหมอกพลังงานนุ่มนวล (yeen VFX WindMist)
        SpawnStylizedParticleLayer(root.transform, "BackMist", Vector3.zero, new Vector3(0.46f, 0.54f, 0.14f),
            layer, mistTex, additive: true,
            coreCol: Color.Lerp(auraColor, Color.white, 0.35f), edgeCol: auraColor,
            rate: rate, lifetimeMin: 0.75f, lifetimeMax: 1.25f,
            sizeMin: 0.16f, sizeMax: 0.32f, speedMin: 0.14f, speedMax: 0.36f,
            gravity: -0.10f, noiseStrength: 0.18f, stretched: false, orbitalSpeed: 0f, worldSpace: true, maxParticles: 28);

        // 2. ประกายแสงดาวละเอียด (yeen VFX AirFlare)
        SpawnStylizedParticleLayer(root.transform, "BackGlints", Vector3.zero, new Vector3(0.52f, 0.62f, 0.18f),
            layer, flareTex != null ? flareTex : mistTex, additive: true,
            coreCol: Color.white, edgeCol: auraColor,
            rate: rate * 0.7f, lifetimeMin: 0.45f, lifetimeMax: 0.90f,
            sizeMin: 0.05f, sizeMax: 0.11f, speedMin: 0.10f, speedMax: 0.28f,
            gravity: -0.12f, noiseStrength: 0.22f, stretched: false, orbitalSpeed: 0f, worldSpace: true, maxParticles: 24);

        _fashionObjects.Add(root);
    }

    private void RebuildPantsVisuals(string pantsId)
    {
        ClearObjectList(_pantsObjects);
        _hasEquippedPants = false;
        var cat = EquipmentVisualCatalog.Instance;
        if (cat == null) return;

        ItemData item = !string.IsNullOrEmpty(pantsId) ? ItemRegistry.Get(pantsId) : null;
        if (item == null)
        {
            // ไม่ได้สวมกางเกง -> แสดงท่อนล่างตัวเปล่า
            return;
        }

        _hasEquippedPants = true;
        Material mat = cat.ResolveOutfitMaterial(item);
        bool useRangerSet = item.tier >= ItemTier.Epic;

        GameObject legsPrefab = isFemale
            ? (useRangerSet ? cat.femaleRangerLegs : cat.femalePeasantLegs)
            : (useRangerSet ? cat.maleRangerLegs : cat.malePeasantLegs);
        GameObject feetPrefab = isFemale
            ? (useRangerSet ? cat.femaleRangerFeet : cat.femalePeasantFeet)
            : (useRangerSet ? cat.maleRangerFeet : cat.malePeasantFeet);

        bool keepSkin = !useRangerSet;
        if (legsPrefab != null)
            AttachModularSkinnedPart(legsPrefab, "Pants_Legs", mat, _pantsObjects, preserveSkinSlots: keepSkin);
        if (feetPrefab != null)
            AttachModularSkinnedPart(feetPrefab, "Pants_Feet", mat, _pantsObjects, preserveSkinSlots: false);
    }

    private void SetHairVisible(bool visible)
    {
        for (int i = 0; i < _hairObjects.Count; i++)
        {
            var go = _hairObjects[i];
            if (go != null && !go.name.Contains("Eyebrow") && !go.name.Contains("Beard"))
                go.SetActive(visible);
        }
    }

    /// <summary>
    /// Rebind SkinnedMeshRenderer ของชิ้นส่วน Quaternius Modular เข้ากับโครงกระดูกหลักของตัวละคร
    /// ทำให้ชุดเกราะ/แขน/กางเกง/รองเท้า/เกราะไหล่/ฮู้ด ขยับตามอนิเมชัน DoubleL ทุกเฟรมแบบไร้รอยต่อ
    /// </summary>
    private void AttachModularSkinnedPart(GameObject partPrefab, string instanceName, Material overrideMat, List<GameObject> bucket, bool preserveSkinSlots = true)
    {
        if (partPrefab == null || modularGearRoot == null || _boneMap.Count == 0) return;

        GameObject temp = Instantiate(partPrefab, modularGearRoot);
        temp.name = instanceName + "_Temp";
        StripPhysicsFromVisual(temp);

        SkinnedMeshRenderer[] smrs = temp.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        if (smrs.Length == 0)
        {
            // กรณีชิ้นส่วนเป็น Static Mesh (เช่น อุปกรณ์เสริมยึดหัว) ให้เกาะไว้ที่กระดูก Head โดยตรง
            Transform headBone = targetAnimator != null && targetAnimator.isHuman ? targetAnimator.GetBoneTransform(HumanBodyBones.Head) : modularGearRoot;
            temp.name = instanceName;
            temp.transform.SetParent(headBone != null ? headBone : modularGearRoot, false);
            temp.transform.localPosition = Vector3.zero;
            temp.transform.localRotation = Quaternion.identity;
            temp.transform.localScale = Vector3.one;
            if (overrideMat != null)
            {
                foreach (var mr in temp.GetComponentsInChildren<MeshRenderer>(true))
                    ApplySingleMaterial(mr, overrideMat);
            }
            bucket.Add(temp);
            return;
        }

        for (int s = 0; s < smrs.Length; s++)
        {
            SkinnedMeshRenderer smr = smrs[s];
            if (smr == null) continue;

            Transform[] origBones = smr.bones;
            Transform[] rebound = new Transform[origBones.Length];
            int matched = 0;
            for (int b = 0; b < origBones.Length; b++)
            {
                if (origBones[b] != null && _boneMap.TryGetValue(origBones[b].name, out Transform targetBone))
                {
                    rebound[b] = targetBone;
                    matched++;
                }
                else
                {
                    rebound[b] = targetAnimator.transform;
                }
            }

            if (matched == 0) continue;

            smr.bones = rebound;
            if (smr.rootBone != null && _boneMap.TryGetValue(smr.rootBone.name, out Transform mappedRoot))
                smr.rootBone = mappedRoot;
            else if (_boneMap.TryGetValue("Hips", out Transform hips))
                smr.rootBone = hips;

            smr.updateWhenOffscreen = true;
            if (overrideMat != null)
            {
                if (preserveSkinSlots)
                    ApplyOutfitMaterialsPreservingSkin(smr, overrideMat, GetCurrentSkinMaterial());
                else
                    ApplySingleMaterial(smr, overrideMat);
            }

            GameObject detached = smr.gameObject;
            detached.name = smrs.Length == 1 ? instanceName : $"{instanceName}_{s}";
            detached.transform.SetParent(modularGearRoot, false);
            detached.transform.localPosition = Vector3.zero;
            detached.transform.localRotation = Quaternion.identity;
            detached.transform.localScale = Vector3.one;
            SetLayerRecursively(detached, modularGearRoot.gameObject.layer);
            bucket.Add(detached);
        }

        SafeDestroy(temp);
    }

    private GameObject SpawnWeaponMeshInstance(GameObject prefab, Transform parentSocket, string objName, ItemData item, bool isQuaterniusMesh, float scale)
    {
        var cat = EquipmentVisualCatalog.Instance;
        GameObject go = Instantiate(prefab, parentSocket);
        go.name = objName;

        bool isGreatSwordTitan = cat != null && prefab == cat.greatSwordTitanPrefab;
        if (isQuaterniusMesh && cat != null)
        {
            go.transform.localPosition = cat.bronzeSwordOffsetPos;
            go.transform.localRotation = Quaternion.Euler(cat.bronzeSwordOffsetEuler);
            go.transform.localScale = Vector3.one * (cat.bronzeSwordNormScale * scale);
        }
        else if (isGreatSwordTitan && cat != null)
        {
            go.transform.localPosition = cat.greatSwordOffsetPos;
            go.transform.localRotation = Quaternion.Euler(cat.greatSwordOffsetEuler);
            go.transform.localScale = Vector3.one * (cat.greatSwordNormScale * scale);
        }
        else
        {
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * scale;
        }
        StripPhysicsFromVisual(go);
        SetLayerRecursively(go, parentSocket.gameObject.layer);

        Material weaponMat = isQuaterniusMesh && (item == null || item.tier == ItemTier.Normal) && cat != null && cat.weaponTrimMetalMaterial != null
            ? cat.weaponTrimMetalMaterial
            : (cat != null ? cat.ResolveWeaponMaterial(item) : null);
        ApplyEquipmentMaterialAndTierTint(
            go,
            item,
            weaponMat,
            cat != null ? cat.weaponTrimMetalMaterial : null,
            isQuaterniusMesh);
        return go;
    }

    private static float ComputeWeaponScale(ItemData weapon)
    {
        if (weapon == null) return 0.94f;
        return weapon.tier switch
        {
            ItemTier.Normal => 0.94f,
            ItemTier.Rare => 1.00f,
            ItemTier.Epic => 1.06f,
            ItemTier.Legendary => 1.12f,
            ItemTier.Mythic => 1.18f,
            ItemTier.Mystic => 1.24f,
            _ => 0.96f
        };
    }

    private static void ApplyEquipmentMaterialAndTierTint(GameObject root, ItemData item, Material tierAssetMat, Material secondaryFallbackMat, bool isQuaterniusMesh)
    {
        if (root == null) return;
        Material chosenMat = tierAssetMat != null ? tierAssetMat : secondaryFallbackMat;
        if (chosenMat == null) return;

        // ใช้ Material Asset จริงจาก EquipmentVisualCatalog เสมอ (ไม่สร้าง new Material ชั่วคราว -> ไม่เกิด {fileID: 0} สีชมพูใน Prefab และไม่รั่วหน่วยความจำ!)
        Renderer[] rends = root.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < rends.Length; i++)
        {
            Renderer r = rends[i];
            if (r == null) continue;
            int count = Mathf.Max(1, r.sharedMaterials != null ? r.sharedMaterials.Length : 1);
            var outMats = new Material[count];
            for (int m = 0; m < count; m++)
                outMats[m] = chosenMat;
            r.sharedMaterials = outMats;
        }
    }

    private struct BladeAuraProfile
    {
        public bool enabled;
        public Color shellCore;
        public Color shellEdge;
        public float shellExpand;
        public float shellIntensity;
        public float scrollSpeedY;
        public float pulseSpeed;

        public Color mistCore;
        public Color mistEdge;
        public float mistRate;
        public float mistSizeMin;
        public float mistSizeMax;
        public float mistGravity;
        public float mistNoise;

        public bool addDarkVoidSmoke;

        public Color sparkCore;
        public Color sparkEdge;
        public float sparkRate;
        public float sparkSizeMin;
        public float sparkSizeMax;
        public float sparkSpeed;
        public bool sparkStretched;
        public bool useFlareForSparks;
        public bool useStreaksForSparks;

        public float orbitalMotesRate;
        public float orbitalSpeed;

        public bool addHiltCoreFlare;
        public bool addPointLight;
        public Color trailStart;
        public Color trailEnd;
        public float trailTime;
        public float trailWidth;
    }

    private static BladeAuraProfile ResolveBladeAuraProfile(ItemData item, int enh)
    {
        var p = new BladeAuraProfile();
        ItemTier tier = item != null ? item.tier : ItemTier.Normal;
        bool isMysticLight = item != null && tier == ItemTier.Mystic && ItemData.IsMysticLightItem(item);
        bool isMysticDark = item != null && tier == ItemTier.Mystic && !isMysticLight;

        // Normal จะสะอาดเรียบ (ยกเว้นตีบวก +11 ขึ้นไปจะได้ออร่าปลุกพลังสีเงินทองบางๆ)
        if (tier == ItemTier.Normal)
        {
            if (enh < 11) return p;
            p.enabled = true;
            p.shellCore = new Color(1.0f, 0.96f, 0.85f, 1f);
            p.shellEdge = new Color(0.82f, 0.88f, 1.0f, 1f);
            p.shellExpand = 0.006f;
            p.shellIntensity = 1.15f;
            p.scrollSpeedY = -1.2f;
            p.pulseSpeed = 2.0f;
            p.mistCore = new Color(0.95f, 0.96f, 1.0f, 0.55f);
            p.mistEdge = new Color(0.75f, 0.82f, 0.95f, 0.35f);
            p.mistRate = 8f;
            p.mistSizeMin = 0.07f; p.mistSizeMax = 0.13f;
            p.mistGravity = -0.05f; p.mistNoise = 0.12f;
            p.sparkCore = Color.white; p.sparkEdge = new Color(0.85f, 0.92f, 1f, 1f);
            p.sparkRate = 7f; p.sparkSizeMin = 0.03f; p.sparkSizeMax = 0.06f; p.sparkSpeed = 0.25f;
            p.useFlareForSparks = true;
            p.trailStart = new Color(0.95f, 0.98f, 1f, 0.55f); p.trailEnd = new Color(0.7f, 0.8f, 1f, 0f);
            p.trailTime = 0.16f; p.trailWidth = 0.12f;
            return p;
        }

        p.enabled = true;
        if (tier == ItemTier.Rare)
        {
            // RARE — Frost / Azure Steel (ไอเย็นน้ำแข็งไหลลง + เกล็ดประกายน้ำแข็งฟ้าใส)
            p.shellCore = new Color(0.70f, 0.95f, 1.00f, 1f);
            p.shellEdge = new Color(0.14f, 0.58f, 1.00f, 1f);
            p.shellExpand = 0.0065f;
            p.shellIntensity = 1.25f;
            p.scrollSpeedY = 0.85f; // ไหลลงช้าๆ แบบไอเย็น
            p.pulseSpeed = 1.8f;

            p.mistCore = new Color(0.65f, 0.92f, 1.00f, 0.52f);
            p.mistEdge = new Color(0.16f, 0.56f, 0.98f, 0.28f);
            p.mistRate = 11f;
            p.mistSizeMin = 0.08f; p.mistSizeMax = 0.16f;
            p.mistGravity = 0.07f; // ไอเย็นตกลงด้านล่างเบาๆ
            p.mistNoise = 0.10f;

            p.sparkCore = new Color(0.88f, 0.98f, 1.00f, 1f);
            p.sparkEdge = new Color(0.25f, 0.78f, 1.00f, 1f);
            p.sparkRate = 9f;
            p.sparkSizeMin = 0.035f; p.sparkSizeMax = 0.065f;
            p.sparkSpeed = 0.16f;
            p.useFlareForSparks = true;

            p.trailStart = new Color(0.45f, 0.86f, 1.00f, 0.65f);
            p.trailEnd = new Color(0.12f, 0.45f, 1.00f, 0f);
            p.trailTime = 0.18f; p.trailWidth = 0.14f;
        }
        else if (tier == ItemTier.Epic)
        {
            // EPIC — Amethyst Runic Storm (พายุออร่าม่วงอเมทิสต์ + ประกายสายฟ้าอาร์เคนพุ่งแตก)
            p.shellCore = new Color(0.88f, 0.66f, 1.00f, 1f);
            p.shellEdge = new Color(0.56f, 0.16f, 1.00f, 1f);
            p.shellExpand = 0.0075f;
            p.shellIntensity = 1.55f;
            p.scrollSpeedY = -1.65f;
            p.pulseSpeed = 2.6f;

            p.mistCore = new Color(0.76f, 0.42f, 1.00f, 0.58f);
            p.mistEdge = new Color(0.42f, 0.10f, 0.88f, 0.30f);
            p.mistRate = 15f;
            p.mistSizeMin = 0.10f; p.mistSizeMax = 0.19f;
            p.mistGravity = -0.08f;
            p.mistNoise = 0.22f;

            p.sparkCore = new Color(0.96f, 0.82f, 1.00f, 1f);
            p.sparkEdge = new Color(0.68f, 0.22f, 1.00f, 1f);
            p.sparkRate = 16f;
            p.sparkSizeMin = 0.028f; p.sparkSizeMax = 0.06f;
            p.sparkSpeed = 0.42f;
            p.sparkStretched = true;

            p.trailStart = new Color(0.78f, 0.38f, 1.00f, 0.76f);
            p.trailEnd = new Color(0.42f, 0.10f, 0.90f, 0f);
            p.trailTime = 0.21f; p.trailWidth = 0.16f;
        }
        else if (tier == ItemTier.Legendary)
        {
            // LEGENDARY — Sovereign Golden Radiance (เปลวรัศมีทองคำราชันย์ + ดาวประกายทอง + แก่นอัญมณีที่โคนดาบ)
            p.shellCore = new Color(1.00f, 0.95f, 0.72f, 1f);
            p.shellEdge = new Color(1.00f, 0.68f, 0.10f, 1f);
            p.shellExpand = 0.0085f;
            p.shellIntensity = 1.85f;
            p.scrollSpeedY = -1.9f;
            p.pulseSpeed = 2.4f;

            p.mistCore = new Color(1.00f, 0.88f, 0.46f, 0.62f);
            p.mistEdge = new Color(0.95f, 0.58f, 0.08f, 0.32f);
            p.mistRate = 18f;
            p.mistSizeMin = 0.11f; p.mistSizeMax = 0.22f;
            p.mistGravity = -0.14f;
            p.mistNoise = 0.16f;

            p.sparkCore = new Color(1.00f, 0.98f, 0.82f, 1f);
            p.sparkEdge = new Color(1.00f, 0.74f, 0.14f, 1f);
            p.sparkRate = 18f;
            p.sparkSizeMin = 0.04f; p.sparkSizeMax = 0.08f;
            p.sparkSpeed = 0.32f;
            p.useFlareForSparks = true;

            p.addHiltCoreFlare = true;
            p.trailStart = new Color(1.00f, 0.88f, 0.36f, 0.82f);
            p.trailEnd = new Color(0.95f, 0.56f, 0.06f, 0f);
            p.trailTime = 0.24f; p.trailWidth = 0.19f;
        }
        else if (tier == ItemTier.Mythic)
        {
            // MYTHIC — Blood-Crimson Inferno (เปลวไฟแดงเพลิงเดือดพล่าน + สะเก็ดไฟแดงส้มพุ่งแรง + แก่นเพลิง)
            p.shellCore = new Color(1.00f, 0.70f, 0.34f, 1f);
            p.shellEdge = new Color(1.00f, 0.12f, 0.16f, 1f);
            p.shellExpand = 0.0095f;
            p.shellIntensity = 2.15f;
            p.scrollSpeedY = -2.5f;
            p.pulseSpeed = 3.6f;

            p.mistCore = new Color(1.00f, 0.48f, 0.14f, 0.70f);
            p.mistEdge = new Color(0.92f, 0.08f, 0.14f, 0.36f);
            p.mistRate = 24f;
            p.mistSizeMin = 0.13f; p.mistSizeMax = 0.26f;
            p.mistGravity = -0.22f;
            p.mistNoise = 0.30f;

            p.sparkCore = new Color(1.00f, 0.84f, 0.36f, 1f);
            p.sparkEdge = new Color(1.00f, 0.18f, 0.12f, 1f);
            p.sparkRate = 24f;
            p.sparkSizeMin = 0.03f; p.sparkSizeMax = 0.07f;
            p.sparkSpeed = 0.58f;
            p.sparkStretched = true;

            p.addHiltCoreFlare = true;
            p.trailStart = new Color(1.00f, 0.32f, 0.16f, 0.88f);
            p.trailEnd = new Color(0.80f, 0.04f, 0.10f, 0f);
            p.trailTime = 0.26f; p.trailWidth = 0.22f;
        }
        else if (isMysticLight)
        {
            // MYSTIC LIGHT — Celestial Sun-Orange Divine Blade (เปลวสุริยันขาว-ส้มทอง + ลำแสงศักดิ์สิทธิ์ + ละอองหมุนวนรอบใบดาบ + แสงส่องตัว)
            p.shellCore = new Color(1.00f, 0.96f, 0.82f, 1f);
            p.shellEdge = ItemData.MysticLightOrange;
            p.shellExpand = 0.011f;
            p.shellIntensity = 2.45f;
            p.scrollSpeedY = -2.4f;
            p.pulseSpeed = 3.0f;

            p.mistCore = new Color(1.00f, 0.90f, 0.62f, 0.72f);
            p.mistEdge = ItemData.MysticLightOrange;
            p.mistRate = 26f;
            p.mistSizeMin = 0.14f; p.mistSizeMax = 0.28f;
            p.mistGravity = -0.20f;
            p.mistNoise = 0.22f;

            p.sparkCore = Color.white;
            p.sparkEdge = ItemData.MysticLightOrange;
            p.sparkRate = 24f;
            p.sparkSizeMin = 0.045f; p.sparkSizeMax = 0.095f;
            p.sparkSpeed = 0.52f;
            p.sparkStretched = true;
            p.useStreaksForSparks = true;

            p.orbitalMotesRate = 16f;
            p.orbitalSpeed = 4.2f;
            p.addHiltCoreFlare = true;
            p.addPointLight = true;
            p.trailStart = new Color(1.00f, 0.86f, 0.44f, 0.92f);
            p.trailEnd = new Color(1.00f, 0.46f, 0.06f, 0f);
            p.trailTime = 0.28f; p.trailWidth = 0.25f;
        }
        else if (isMysticDark)
        {
            // MYSTIC DARK — Abyssal Obsidian Void Blade (ควันดำทมิฬแท้ + รอยแยกม่วงนีออน + ประกายสายฟ้าอเวจีหมุนวนรอบใบดาบ + แสงม่วงอเวจี)
            p.shellCore = new Color(0.84f, 0.42f, 1.00f, 1f);
            p.shellEdge = new Color(0.36f, 0.06f, 0.92f, 1f);
            p.shellExpand = 0.011f;
            p.shellIntensity = 2.40f;
            p.scrollSpeedY = -2.6f;
            p.pulseSpeed = 3.4f;

            p.mistCore = new Color(0.56f, 0.14f, 1.00f, 0.68f);
            p.mistEdge = new Color(0.22f, 0.04f, 0.56f, 0.36f);
            p.mistRate = 22f;
            p.mistSizeMin = 0.14f; p.mistSizeMax = 0.28f;
            p.mistGravity = -0.14f;
            p.mistNoise = 0.28f;
            p.addDarkVoidSmoke = true;

            p.sparkCore = new Color(0.96f, 0.72f, 1.00f, 1f);
            p.sparkEdge = new Color(0.54f, 0.10f, 1.00f, 1f);
            p.sparkRate = 26f;
            p.sparkSizeMin = 0.032f; p.sparkSizeMax = 0.075f;
            p.sparkSpeed = 0.62f;
            p.sparkStretched = true;

            p.orbitalMotesRate = 18f;
            p.orbitalSpeed = -4.6f;
            p.addHiltCoreFlare = true;
            p.addPointLight = true;
            p.trailStart = new Color(0.68f, 0.20f, 1.00f, 0.92f);
            p.trailEnd = new Color(0.08f, 0.02f, 0.18f, 0f);
            p.trailTime = 0.28f; p.trailWidth = 0.25f;
        }

        // โบนัสตีบวก +11..+15: เร่งความเข้มออร่าและความเร็วประกายพลังงานเพิ่มอย่างนุ่มนวล
        if (enh >= 11)
        {
            float boost = 1f + Mathf.Clamp01((enh - 10) / 5f) * 0.45f;
            p.shellIntensity *= boost;
            p.mistRate *= boost;
            p.sparkRate *= boost;
            if (p.orbitalMotesRate <= 0f) { p.orbitalMotesRate = 10f; p.orbitalSpeed = 3.2f; }
            p.addHiltCoreFlare = true;
        }

        return p;
    }

    private GameObject AttachTierWeaponAura(Transform weaponRoot, ItemData item, int enh, bool isBackSheathed)
    {
        if (weaponRoot == null) return null;
        var profile = ResolveBladeAuraProfile(item, enh);
        if (!profile.enabled) return null;

        var cat = EquipmentVisualCatalog.Instance;
        int layer = weaponRoot.gameObject.layer;
        bool isPreviewLayer = layer == 31;

        var root = new GameObject(isBackSheathed ? "WeaponTierAura_Back" : "WeaponTierAura_Hand");
        root.transform.SetParent(weaponRoot, false);
        root.transform.localPosition = Vector3.zero;
        root.transform.localRotation = Quaternion.identity;
        root.transform.localScale = Vector3.one;
        root.layer = layer;

        // 1. Conformal Flowing Energy Shell หุ้มใบดาบด้วย Custom URP Shader (SHADER_WeaponBladeAura)
        Shader auraShader = (cat != null && cat.weaponBladeAuraShader != null)
            ? cat.weaponBladeAuraShader
            : Shader.Find("KingdomOfTheTitans/URP/WeaponBladeAura");
        if (auraShader != null)
        {
            MeshFilter srcMf = weaponRoot.GetComponentInChildren<MeshFilter>(true);
            if (srcMf != null && srcMf.sharedMesh != null)
            {
                var shellGo = new GameObject("BladeAura_EnergyShell");
                shellGo.transform.SetParent(srcMf.transform, false);
                shellGo.transform.localPosition = Vector3.zero;
                shellGo.transform.localRotation = Quaternion.identity;
                shellGo.transform.localScale = Vector3.one;
                shellGo.layer = layer;

                var mf = shellGo.AddComponent<MeshFilter>();
                mf.sharedMesh = srcMf.sharedMesh;
                var mr = shellGo.AddComponent<MeshRenderer>();
                var shellMat = new Material(auraShader);
                _runtimeVfxMaterials.Add(shellMat);

                Texture2D flowTex = cat != null ? (cat.vfxSlipstreamTex != null ? cat.vfxSlipstreamTex : cat.vfxMistTex) : null;
                if (flowTex != null && shellMat.HasProperty("_MainTex")) shellMat.SetTexture("_MainTex", flowTex);
                if (shellMat.HasProperty("_CoreColor")) shellMat.SetColor("_CoreColor", profile.shellCore);
                if (shellMat.HasProperty("_EdgeColor")) shellMat.SetColor("_EdgeColor", profile.shellEdge);
                if (shellMat.HasProperty("_ShellExpand")) shellMat.SetFloat("_ShellExpand", profile.shellExpand);
                if (shellMat.HasProperty("_Intensity")) shellMat.SetFloat("_Intensity", isBackSheathed ? profile.shellIntensity * 0.65f : profile.shellIntensity);
                if (shellMat.HasProperty("_ScrollSpeed")) shellMat.SetVector("_ScrollSpeed", new Vector4(0.22f, profile.scrollSpeedY, 0f, 0f));
                if (shellMat.HasProperty("_PulseSpeed")) shellMat.SetFloat("_PulseSpeed", profile.pulseSpeed);

                mr.sharedMaterial = shellMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
        }

        // คุมปริมาณ Particle ของอาวุธให้คมสวยแต่ประหยัด GPU Fill-rate (ไม่ดรอป FPS ในปาร์ตี้ 8 คน!)
        float scaleMul = isBackSheathed ? 0.30f : 0.52f;
        Texture2D mistTex = cat != null ? cat.vfxMistTex : null;
        Texture2D sparkTex = cat != null ? cat.vfxSparkTex : null;
        Texture2D flareTex = cat != null ? cat.vfxFlareTex : null;
        Texture2D streakTex = cat != null ? cat.vfxStreakTex : null;
        Texture2D trailTex = cat != null ? cat.vfxTrailTex : null;

        Vector3 bladeCenter = new Vector3(0f, 0.56f, 0f);
        Vector3 bladeBox = new Vector3(0.055f, 0.82f, 0.035f);

        // 2. ควันมืดทมิฬบางๆ สำหรับ Mystic Dark
        if (profile.addDarkVoidSmoke && mistTex != null && !isBackSheathed)
        {
            SpawnStylizedParticleLayer(root.transform, "BladeAura_DarkSmoke", bladeCenter, bladeBox,
                layer, mistTex, additive: false,
                coreCol: new Color(0.04f, 0.01f, 0.08f, 0.58f), edgeCol: new Color(0.10f, 0.02f, 0.20f, 0.42f),
                rate: 7f, lifetimeMin: 0.38f, lifetimeMax: 0.68f,
                sizeMin: 0.10f, sizeMax: 0.18f, speedMin: 0.06f, speedMax: 0.18f,
                gravity: -0.08f, noiseStrength: 0.18f, stretched: false, orbitalSpeed: 0f, worldSpace: !isPreviewLayer, maxParticles: 14);
        }

        // 3. ชั้นหมอก/เปลวพลังงานหลักตามแนวใบดาบ
        SpawnStylizedParticleLayer(root.transform, "BladeAura_Mist", bladeCenter, bladeBox,
            layer, mistTex, additive: true,
            coreCol: profile.mistCore, edgeCol: profile.mistEdge,
            rate: profile.mistRate * scaleMul, lifetimeMin: 0.32f, lifetimeMax: 0.58f,
            sizeMin: profile.mistSizeMin * 0.78f, sizeMax: profile.mistSizeMax * 0.78f, speedMin: 0.06f, speedMax: 0.20f,
            gravity: profile.mistGravity, noiseStrength: profile.mistNoise, stretched: false, orbitalSpeed: 0f, worldSpace: !isPreviewLayer, maxParticles: 16);

        if (!isBackSheathed)
        {
            // 4. ชั้นประกาย/สะเก็ดไฟ/เกล็ดน้ำแข็ง
            Texture2D chosenSparkTex = profile.useStreaksForSparks && streakTex != null
                ? streakTex
                : (profile.useFlareForSparks && flareTex != null ? flareTex : (sparkTex != null ? sparkTex : mistTex));
            SpawnStylizedParticleLayer(root.transform, "BladeAura_Sparks", bladeCenter, bladeBox,
                layer, chosenSparkTex, additive: true,
                coreCol: profile.sparkCore, edgeCol: profile.sparkEdge,
                rate: profile.sparkRate * 0.52f, lifetimeMin: 0.25f, lifetimeMax: 0.52f,
                sizeMin: profile.sparkSizeMin, sizeMax: profile.sparkSizeMax, speedMin: profile.sparkSpeed * 0.45f, speedMax: profile.sparkSpeed,
                gravity: profile.mistGravity * 0.6f, noiseStrength: profile.mistNoise * 1.0f,
                stretched: profile.sparkStretched, orbitalSpeed: 0f, worldSpace: !isPreviewLayer, maxParticles: 18);

            // 5. เส้นแสงพาดปลายดาบเวลาฟัน/วิ่ง (Dynamic TrailRenderer)
            if (!isPreviewLayer && profile.trailWidth > 0.01f)
            {
                var trailGo = new GameObject("BladeAura_SwingTrail");
                trailGo.transform.SetParent(root.transform, false);
                trailGo.transform.localPosition = new Vector3(0f, 0.92f, 0f);
                trailGo.layer = layer;

                var tr = trailGo.AddComponent<TrailRenderer>();
                tr.time = profile.trailTime;
                tr.minVertexDistance = 0.06f;
                tr.shadowCastingMode = ShadowCastingMode.Off;
                tr.receiveShadows = false;
                tr.widthCurve = new AnimationCurve(
                    new Keyframe(0f, profile.trailWidth),
                    new Keyframe(0.35f, profile.trailWidth * 0.72f),
                    new Keyframe(1f, 0f));

                var grad = new Gradient();
                grad.SetKeys(
                    new[] { new GradientColorKey(profile.trailStart, 0f), new GradientColorKey(profile.trailEnd, 1f) },
                    new[] { new GradientAlphaKey(profile.trailStart.a, 0f), new GradientAlphaKey(0f, 1f) });
                tr.colorGradient = grad;
                tr.sharedMaterial = CreateUrpParticleMaterial(trailTex != null ? trailTex : mistTex, additive: true, tint: Color.white);
            }
        }

        return root;
    }

    private void SpawnStylizedParticleLayer(
        Transform parent, string objName, Vector3 localPos, Vector3 boxScale, int layer,
        Texture2D tex, bool additive, Color coreCol, Color edgeCol,
        float rate, float lifetimeMin, float lifetimeMax,
        float sizeMin, float sizeMax, float speedMin, float speedMax,
        float gravity, float noiseStrength, bool stretched, float orbitalSpeed, bool worldSpace, int maxParticles)
    {
        var go = new GameObject(objName);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.layer = layer;

        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifetimeMin, lifetimeMax);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
        main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = Color.white;
        main.gravityModifier = gravity;
        main.maxParticles = maxParticles;
        main.simulationSpace = worldSpace ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;

        var emission = ps.emission;
        emission.rateOverTime = rate;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = boxScale;

        // ไล่สีและ Fade-In / Fade-Out เนียนกริบ (ไม่เด้งโผล่/หายแข็งเป็นกล่อง!)
        var colLife = ps.colorOverLifetime;
        colLife.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[]
            {
                new GradientColorKey(coreCol, 0.0f),
                new GradientColorKey(coreCol, 0.25f),
                new GradientColorKey(edgeCol, 0.72f),
                new GradientColorKey(edgeCol, 1.0f)
            },
            new[]
            {
                new GradientAlphaKey(0.0f, 0.0f),
                new GradientAlphaKey(coreCol.a, 0.18f),
                new GradientAlphaKey(edgeCol.a * 0.75f, 0.70f),
                new GradientAlphaKey(0.0f, 1.0f)
            });
        colLife.color = new ParticleSystem.MinMaxGradient(grad);

        var sizeLife = ps.sizeOverLifetime;
        sizeLife.enabled = true;
        sizeLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.35f),
            new Keyframe(0.28f, 1.0f),
            new Keyframe(1f, 0.12f)));

        if (!stretched)
        {
            var rotLife = ps.rotationOverLifetime;
            rotLife.enabled = true;
            rotLife.z = new ParticleSystem.MinMaxCurve(-1.4f, 1.4f);
        }

        if (Mathf.Abs(orbitalSpeed) > 0.01f)
        {
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            vel.orbitalY = new ParticleSystem.MinMaxCurve(orbitalSpeed);
            vel.y = new ParticleSystem.MinMaxCurve(0.16f);
        }

        if (noiseStrength > 0.01f)
        {
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = noiseStrength;
            noise.frequency = 1.6f;
            noise.scrollSpeed = 0.8f;
            noise.quality = ParticleSystemNoiseQuality.Medium;
        }

        var rend = go.GetComponent<ParticleSystemRenderer>();
        if (rend != null)
        {
            rend.renderMode = stretched ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            if (stretched)
            {
                rend.velocityScale = 0.22f;
                rend.lengthScale = 2.1f;
            }
            rend.sharedMaterial = CreateUrpParticleMaterial(tex, additive, Color.white);
            rend.shadowCastingMode = ShadowCastingMode.Off;
            rend.receiveShadows = false;
        }
    }

    private Material CreateUrpParticleMaterial(Texture2D tex, bool additive, Color tint)
    {
        Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Particles/Standard Unlit")
                ?? Shader.Find("Sprites/Default");
        var mat = new Material(s);
        _runtimeVfxMaterials.Add(mat);

        if (tex != null)
        {
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
        }
        Color finalTint = additive ? new Color(tint.r * 1.55f, tint.g * 1.55f, tint.b * 1.55f, tint.a) : tint;
        if (mat.HasProperty(BaseColorId)) mat.SetColor(BaseColorId, finalTint);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", finalTint);

        // ตั้งค่า URP Particles/Unlit ตรงตามมาตรฐาน Unity 6 URP (ไม่ขึ้นกล่องขาวตันและรับ HDR Bloom สวยคม!)
        mat.SetOverrideTag("RenderType", "Transparent");
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", additive ? 2f : 0f);
        if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
        if (mat.HasProperty("_SrcBlendAlpha")) mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        if (mat.HasProperty("_DstBlendAlpha")) mat.SetFloat("_DstBlendAlpha", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
        if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
        if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.renderQueue = 3010;
        return mat;
    }

    private static void ApplyOutfitMaterialsPreservingSkin(Renderer r, Material outfitMat, Material activeSkinMat)
    {
        if (r == null || outfitMat == null) return;
        Material skinMat = activeSkinMat;

        Material[] orig = r.sharedMaterials;
        int count = Mathf.Max(1, orig != null ? orig.Length : 1);
        var arr = new Material[count];
        for (int i = 0; i < count; i++)
        {
            string mName = (orig != null && i < orig.Length && orig[i] != null) ? orig[i].name : string.Empty;
            bool isSkinSlot = mName.IndexOf("Skin", StringComparison.OrdinalIgnoreCase) >= 0
                           || mName.IndexOf("Regular_Female", StringComparison.OrdinalIgnoreCase) >= 0
                           || mName.IndexOf("Regular_Male", StringComparison.OrdinalIgnoreCase) >= 0
                           || mName.IndexOf("Superhero", StringComparison.OrdinalIgnoreCase) >= 0;
            arr[i] = (isSkinSlot && skinMat != null) ? skinMat : outfitMat;
        }
        r.sharedMaterials = arr;
    }

    private static void SetLayerRecursively(GameObject go, int layer)
    {
        if (go == null) return;
        go.layer = layer;
        for (int i = 0; i < go.transform.childCount; i++)
            SetLayerRecursively(go.transform.GetChild(i).gameObject, layer);
    }

    private static void ApplySingleMaterial(Renderer r, Material mat)
    {
        if (r == null || mat == null) return;
        int count = Mathf.Max(1, r.sharedMaterials != null ? r.sharedMaterials.Length : 1);
        var arr = new Material[count];
        for (int i = 0; i < count; i++) arr[i] = mat;
        r.sharedMaterials = arr;
    }

    private static void StripPhysicsFromVisual(GameObject go)
    {
        if (go == null) return;
        foreach (var col in go.GetComponentsInChildren<Collider>(true))
            SafeDestroy(col);
        foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true))
            SafeDestroy(rb);
        foreach (var anim in go.GetComponentsInChildren<Animator>(true))
            SafeDestroy(anim);
    }

    private static void SafeDestroy(UnityEngine.Object obj)
    {
        if (obj == null) return;
        // ปิด Light ทั้งหมดก่อนลบเสมอ เพื่อป้องกัน Unity 6 URP RenderGraph ForwardLights.InitializeLightConstants NRE
        if (obj is Light directLight)
        {
            directLight.enabled = false;
            directLight.intensity = 0f;
            directLight.range = 0f;
            directLight.cullingMask = 0;
        }
        else if (obj is GameObject go)
        {
            var lights = go.GetComponentsInChildren<Light>(true);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] == null) continue;
                lights[i].enabled = false;
                lights[i].intensity = 0f;
                lights[i].range = 0f;
                lights[i].cullingMask = 0;
            }
        }
        if (Application.isPlaying) Destroy(obj);
        else DestroyImmediate(obj);
    }

    private static void ClearObject(ref GameObject obj)
    {
        if (obj != null)
        {
            SafeDestroy(obj);
            obj = null;
        }
    }

    private static void ClearObjectList(List<GameObject> list)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] != null) SafeDestroy(list[i]);
        }
        list.Clear();
    }
}
