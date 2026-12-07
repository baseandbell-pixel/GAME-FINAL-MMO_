using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// ข้อมูลการแต่งหน้าตาและทรงผมของตัวละคร GanzSe Modular (ครบ 6 หมวด: ทรงผม, ดวงตา, คิ้ว, จมูก, หนวดเครา, หู)
/// บีบอัดเป็น uint 1 ตัว (29 bits) เพื่อบันทึกใน Profile และซิงก์ผ่าน Photon Fusion ได้ทันที
/// </summary>
[Serializable]
public struct ModularFaceConfig
{
    public byte hairType;      // 0 = หัวโล้น (Bald), 1..5 = Hair Type 1..5
    public byte hairColor;     // 1..5
    public byte eyesType;      // 1..5
    public byte eyesColor;     // 1..5
    public byte eyebrowType;   // 1..5
    public byte eyebrowColor;  // 1..5
    public byte noseType;      // 1..5
    public byte earsType;      // 1 = มนุษย์ (Human), 2 = เอลฟ์ (Elf)
    public byte faceHairType;  // 0 = ไม่มีหนวด (None), 1..5 = Face Hair Type 1..5
    public byte faceHairColor; // 1..5
    public byte skinTone;      // 0..5 (0=Default, 1=Fair, 2=Warm Tan, 3=Bronze, 4=Deep Espresso, 5=Moonlit Elf)

    public static readonly Color[] SkinTonePalette =
    {
        Color.white,                             // 0: Natural Peach (ต้นฉบับ)
        new Color(1.06f, 1.01f, 0.98f, 1f),      // 1: Porcelain Fair
        new Color(0.90f, 0.77f, 0.65f, 1f),      // 2: Warm Honey Tan
        new Color(0.70f, 0.53f, 0.40f, 1f),      // 3: Sun Bronze
        new Color(0.47f, 0.34f, 0.26f, 1f),      // 4: Deep Espresso
        new Color(0.84f, 0.88f, 0.96f, 1f)       // 5: Moonlit Pale
    };

    public static ModularFaceConfig DefaultForClass(bool isMage)
    {
        return isMage
            ? new ModularFaceConfig
            {
                hairType = 2, hairColor = 5,
                eyesType = 1, eyesColor = 4,
                eyebrowType = 1, eyebrowColor = 5,
                noseType = 1, earsType = 2,
                faceHairType = 0, faceHairColor = 1,
                skinTone = 0
            }
            : new ModularFaceConfig
            {
                hairType = 1, hairColor = 1,
                eyesType = 1, eyesColor = 2,
                eyebrowType = 1, eyebrowColor = 1,
                noseType = 1, earsType = 1,
                faceHairType = 0, faceHairColor = 1,
                skinTone = 0
            };
    }

    public static ModularFaceConfig Randomize(bool allowBeard = true)
    {
        byte hc = (byte)UnityEngine.Random.Range(1, 6);
        return new ModularFaceConfig
        {
            hairType = (byte)UnityEngine.Random.Range(0, 6),
            hairColor = hc,
            eyesType = (byte)UnityEngine.Random.Range(1, 6),
            eyesColor = (byte)UnityEngine.Random.Range(1, 6),
            eyebrowType = (byte)UnityEngine.Random.Range(1, 6),
            eyebrowColor = hc,
            noseType = (byte)UnityEngine.Random.Range(1, 6),
            earsType = (byte)UnityEngine.Random.Range(1, 3),
            faceHairType = allowBeard && UnityEngine.Random.value < 0.40f ? (byte)UnityEngine.Random.Range(1, 6) : (byte)0,
            faceHairColor = hc,
            skinTone = (byte)UnityEngine.Random.Range(0, 6)
        };
    }

    public uint Pack()
    {
        uint v = 0u;
        v |= (uint)(Mathf.Clamp(hairType, 0, 5) & 0x7) << 0;
        v |= (uint)(Mathf.Clamp(hairColor, 1, 5) & 0x7) << 3;
        v |= (uint)(Mathf.Clamp(eyesType, 1, 5) & 0x7) << 6;
        v |= (uint)(Mathf.Clamp(eyesColor, 1, 5) & 0x7) << 9;
        v |= (uint)(Mathf.Clamp(eyebrowType, 1, 5) & 0x7) << 12;
        v |= (uint)(Mathf.Clamp(eyebrowColor, 1, 5) & 0x7) << 15;
        v |= (uint)(Mathf.Clamp(noseType, 1, 5) & 0x7) << 18;
        v |= (uint)(earsType == 2 ? 1u : 0u) << 21;
        v |= (uint)(Mathf.Clamp(faceHairType, 0, 5) & 0x7) << 22;
        v |= (uint)(Mathf.Clamp(faceHairColor, 1, 5) & 0x7) << 25;
        v |= (uint)(Mathf.Clamp(skinTone, 0, 5) & 0x7) << 28;
        v |= 1u << 31; // valid flag (so 0 always means unset -> use default)
        return v;
    }

    public static ModularFaceConfig Unpack(uint packed, bool isMage)
    {
        if (packed == 0u) return DefaultForClass(isMage);
        return new ModularFaceConfig
        {
            hairType = (byte)Mathf.Clamp((int)((packed >> 0) & 0x7), 0, 5),
            hairColor = (byte)Mathf.Clamp((int)((packed >> 3) & 0x7), 1, 5),
            eyesType = (byte)Mathf.Clamp((int)((packed >> 6) & 0x7), 1, 5),
            eyesColor = (byte)Mathf.Clamp((int)((packed >> 9) & 0x7), 1, 5),
            eyebrowType = (byte)Mathf.Clamp((int)((packed >> 12) & 0x7), 1, 5),
            eyebrowColor = (byte)Mathf.Clamp((int)((packed >> 15) & 0x7), 1, 5),
            noseType = (byte)Mathf.Clamp((int)((packed >> 18) & 0x7), 1, 5),
            earsType = ((packed >> 21) & 0x1) == 1u ? (byte)2 : (byte)1,
            faceHairType = (byte)Mathf.Clamp((int)((packed >> 22) & 0x7), 0, 5),
            faceHairColor = (byte)Mathf.Clamp((int)((packed >> 25) & 0x7), 1, 5),
            skinTone = (byte)Mathf.Clamp((int)((packed >> 28) & 0x7), 0, 5)
        };
    }
}

/// <summary>
/// ระบบเปลี่ยนโมเดลตัวละครเป็น GanzSe Modular Character (Low-Poly Fantasy Humanoid) ทั้งสายดาบใหญ่ (Aurelia) และสายเวทย์ (Elara)
/// เริ่มต้นแบบตัวเปล่า (Bare) ไม่มีเกราะ -> ฟาร์มมอนสเตอร์/บอสเก็บชุดเกราะแยกอิสระครบ 6 ช่อง (หมวก/เกราะอก/ถุงมือ/เข็มขัด/เกราะขา/รองเท้า)
/// + อาวุธ + โล่/ตำราเวทย์ + ระบบแต่งหน้าตาทรงผมครบ 6 หมวด และซิงก์ให้เพื่อนในห้อง Co-op/PvP เห็นตรงกันทุกเครื่อง
/// </summary>
[DisallowMultipleComponent]
public sealed class ModularArmorVisualController : MonoBehaviour
{
    public const string ResourcePrefabPath = "ModularCharacter/GanzSeModularHero";

    // ---------------- Compact Visual IDs (1 byte each -> 4 bytes total across Photon Fusion) ----------------
    public const byte ArmorUnarmoredWarrior = 0;
    public const byte ArmorHunterVest = 1;
    public const byte ArmorChainmailWarrior = 2;
    public const byte ArmorEpicKnight = 3;
    public const byte ArmorBossSovereignWarrior = 4;
    public const byte ArmorUnarmoredMage = 5;
    public const byte ArmorMageRare = 6;
    public const byte ArmorMageEpic = 7;
    public const byte ArmorBossSovereignMage = 8;

    public const byte PantsUnarmoredWarrior = 0;
    public const byte PantsLeatherGreaves = 1;
    public const byte PantsPlatedGreaves = 2;
    public const byte PantsValkyrieGreaves = 3;
    public const byte PantsFrostVoidGreaves = 4;
    public const byte PantsSovereignGreaves = 5;
    public const byte PantsUnarmoredMage = 6;

    public const byte WeaponStarterSword = 0;
    public const byte WeaponIronSword = 1;
    public const byte WeaponBronzeWarblade = 2;
    public const byte WeaponSteelClaymore = 3;
    public const byte WeaponMinotaurWaraxe = 4;
    public const byte WeaponRunedGreatsword = 5;
    public const byte WeaponInfernoSkyfang = 6;
    public const byte WeaponDeathScythe = 7;
    // Mage Weapons (8..14)
    public const byte WeaponApprenticeStaff = 8;
    public const byte WeaponDruidStaff = 9;
    public const byte WeaponAstralStaff = 10;
    public const byte WeaponFrostspireRod = 11;
    public const byte WeaponVoidweaverStaff = 12;
    public const byte WeaponSkyfireStaff = 13;
    public const byte WeaponStarlightScepter = 14;

    public const byte ShieldNone = 0;
    public const byte ShieldWoodenBuckler = 1;
    public const byte ShieldGuardianKite = 2;
    public const byte ShieldAegisTower = 3;
    public const byte ShieldDragonscale = 4;
    public const byte ShieldSoulEaterAegis = 5;
    public const byte OffhandFrostOrb = 6;
    public const byte OffhandSovereignGrimoire = 7;
    public const byte OffhandSoulEaterCodex = 8;

    private static GameObject s_cachedPrefab;

    public bool IsInitialized { get; private set; }
    public bool IsMageClass { get; private set; }
    public GameObject ModularRoot => _modularRoot;
    public Animator ModularAnimator => _modularAnimator;
    public GameObject ModularWeaponHand => _weaponHandObj;
    public GameObject ModularWeaponBack => _weaponBackObj;

    private GameObject _modularRoot;
    private Animator _modularAnimator;

    // Cached GanzSe armor & face categories
    private Transform _armorPartsRoot;
    private Transform _facePartsRoot;
    private Transform _headsGroup;
    private Transform _chestsGroup;
    private Transform _armsGroup;
    private Transform _beltsGroup;
    private Transform _legsGroup;
    private Transform _feetGroup;

    // Weapon / Shield / Offhand mounts
    private Transform _rightHandBone;
    private Transform _leftHandBone;
    private Transform _leftForearmBone;
    private Transform _backChestBone;
    private GameObject _weaponHandObj;
    private GameObject _weaponBackObj;
    private GameObject _shieldObj;
    private GameObject _offhandOrbRoot;
    private Transform _offhandSpinTarget;
    private Transform _staffRingA;
    private Transform _staffRingB;
    private GameObject _clonedSwordTemplate;

    private readonly List<Material> _runtimeMaterials = new List<Material>();
    private ulong _lastPackedGear = ulong.MaxValue;
    private uint _lastPackedFace = uint.MaxValue;
    private byte _lastArmorId = 255;
    private byte _lastPantsId = 255;
    private byte _lastWeaponId = 255;
    private byte _lastShieldId = 255;
    private bool _lastHideHelmet;
    private bool _hasAppliedOnce;
    private ModularFaceConfig _currentFace;

    public static GameObject LoadModularPrefab()
    {
        if (s_cachedPrefab == null)
            s_cachedPrefab = Resources.Load<GameObject>(ResourcePrefabPath);
        return s_cachedPrefab;
    }

    private void OnDestroy()
    {
        for (int i = 0; i < _runtimeMaterials.Count; i++)
        {
            if (_runtimeMaterials[i] != null) Destroy(_runtimeMaterials[i]);
        }
        _runtimeMaterials.Clear();
    }

    private void LateUpdate()
    {
        if (!IsInitialized) return;
        float t = Time.unscaledTime;

        // เอฟเฟกต์หมุนลอยเบาๆ ของตำราเวทย์/ลูกแก้วมือซ้ายและวงแหวนปลายคทา
        if (_offhandSpinTarget != null && _offhandSpinTarget.gameObject.activeInHierarchy)
        {
            _offhandSpinTarget.localPosition = new Vector3(0f, Mathf.Sin(t * 2.6f) * 0.045f, 0f);
            _offhandSpinTarget.localRotation = Quaternion.Euler(10f, t * 52f, Mathf.Sin(t * 1.9f) * 6f);
        }
        if (_staffRingA != null && _staffRingA.gameObject.activeInHierarchy)
            _staffRingA.Rotate(0f, 110f * Time.unscaledDeltaTime, 35f * Time.unscaledDeltaTime, Space.Self);
        if (_staffRingB != null && _staffRingB.gameObject.activeInHierarchy)
            _staffRingB.Rotate(45f * Time.unscaledDeltaTime, -135f * Time.unscaledDeltaTime, 0f, Space.Self);
    }

    // ------------------------------------------------------------------ INITIALIZATION & VISUAL SWAP

    private bool _isPreviewOnly;

    /// <summary>
    /// สลับโมเดลตัวละครหลัก (Greek9 / Elf6) เป็น GanzSe Modular Character โดยคง AnimatorController,
    /// NetworkMecanimAnimator, WeaponHitbox และระบบต่อสู้เดิมไว้ครบ 100%
    /// </summary>
    public bool InitializeOnHero(bool isMage, bool isPreviewOnly = false)
    {
        if (IsInitialized) return true;
        IsMageClass = isMage;
        _isPreviewOnly = isPreviewOnly;

        GameObject prefab = LoadModularPrefab();
        if (prefab == null)
        {
            Debug.LogWarning($"[ModularArmorVisual] Missing prefab at Resources/{ResourcePrefabPath}.prefab");
            return false;
        }

        // 1) ดึง AnimatorController และดาบใหญ่ต้นแบบ (GreatSword.FBX) จากโมเดลเดิมก่อนซ่อน
        Animator oldAnimator = FindOriginalAnimator();
        RuntimeAnimatorController controller = oldAnimator != null ? oldAnimator.runtimeAnimatorController : null;
        _clonedSwordTemplate = FindLegacySwordTemplate();

        // 2) ซ่อน Mesh เดิมของ Greek9 / Elf6 และปิดสคริปต์ฟิสิกส์ผม/หมวกเดิม (เว้น VFX/BlockShieldVFX)
        HideLegacyVisuals(oldAnimator);

        // 3) สร้าง GanzSe Modular Character ใต้ตัวละครหลัก พร้อมปรับขนาดให้เป็นสัดส่วนมนุษย์มาตรฐานเสมอ
        // (กันกรณี Elf6.prefab ที่มี root scale = 1.6x ทำให้ตัวละครใหญ่ยักษ์ผิดสัดส่วน!)
        _modularRoot = Instantiate(prefab, transform);
        _modularRoot.name = "ModularVisualRoot";
        _modularRoot.transform.localPosition = Vector3.zero;
        _modularRoot.transform.localRotation = Quaternion.identity;
        ApplyNormalizedScale(isMage);

        // ถอด Demo ModularHeroController ออกหากมีติดมา เพื่อไม่ให้ชน
        var demoCtrl = _modularRoot.GetComponentInChildren<GanzSe.ModularHeroController>(true);
        if (demoCtrl != null) Destroy(demoCtrl);

        // 4) ผูก AnimatorController เดิมเข้ากับ Humanoid Animator ของ GanzSe
        _modularAnimator = _modularRoot.GetComponentInChildren<Animator>(true);
        if (_modularAnimator != null)
        {
            if (controller != null)
                _modularAnimator.runtimeAnimatorController = controller;
            _modularAnimator.applyRootMotion = false;
            _modularAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (isPreviewOnly)
                _modularAnimator.updateMode = AnimatorUpdateMode.UnscaledTime;

            // ส่งต่อ AnimationEvent (AnimEvent_SkillHit / DashStart / DashEnd / Recover / HitWindow)
            // จาก ModularVisualRoot ขึ้นไปยัง PlayerSkillController และ PlayerCombat บนตัวละครหลัก
            var relay = _modularAnimator.gameObject.GetComponent<ModularAnimEventRelay>();
            if (relay == null)
                relay = _modularAnimator.gameObject.AddComponent<ModularAnimEventRelay>();
            relay.Bind(GetComponentInParent<PlayerSkillController>(), GetComponentInParent<PlayerCombat>());
        }

        if (oldAnimator != null && oldAnimator != _modularAnimator)
            oldAnimator.enabled = false;

        // 5) แคชกลุ่มชิ้นส่วนเกราะ/หน้าตาและกระดูก Humanoid
        CacheGanzSeGroups();
        CacheHumanoidBones();
        SetupDefaultBaseFace(isMage);

        // 6) สร้างจุดติดอาวุธ (ดาบใหญ่หรือคทาเวทย์) + โล่/ตำราเวทย์
        BuildWeaponMounts(isMage);

        // 7) เชื่อมกลับเข้า PlayerAnimationDriver, PlayerCombat, PlayerCapsule, BladeSweepDetector และ WeaponHitbox
        if (!isPreviewOnly)
        {
            RebindGameplayDrivers(isMage);
        }
        else
        {
            // โหมด Preview: แสดงอาวุธให้เห็นชัด (สายดาบสะพายกลางหลัง, สายเวทย์ถือคทาตั้งตรง)
            if (_weaponHandObj != null) _weaponHandObj.SetActive(isMage);
            if (_weaponBackObj != null) _weaponBackObj.SetActive(!isMage);
        }

        IsInitialized = true;

        // เริ่มต้นแบบ "ตัวเปล่า / ตัวโล้น" ไม่มีชุดเกราะทั้ง 6 ช่อง (จนกว่าจะใส่ของที่ฟาร์มได้!)
        ApplyBareStarterForClass(isMage, 0u);

        return true;
    }

    /// <summary>สลับคลาสบนหุ่นโชว์หน้าเมนูหลัก (Main Menu 3D) ระหว่าง Aurelia (ดาบใหญ่) และ Elara (สายเวทย์)</summary>
    public void SetClassStyle(bool isMage)
    {
        if (!IsInitialized || IsMageClass == isMage) return;
        IsMageClass = isMage;
        ApplyNormalizedScale(isMage);
        SetupDefaultBaseFace(isMage);
        BuildWeaponMounts(isMage);
        if (_isPreviewOnly)
        {
            if (_weaponHandObj != null) _weaponHandObj.SetActive(isMage);
            if (_weaponBackObj != null) _weaponBackObj.SetActive(!isMage);
        }
        _hasAppliedOnce = false;
        _lastPackedGear = ulong.MaxValue;
        _lastPackedFace = uint.MaxValue;
    }

    private void ApplyNormalizedScale(bool isMage)
    {
        if (_modularRoot == null) return;
        float parentScaleY = Mathf.Max(0.1f, Mathf.Abs(transform.lossyScale.y));
        float targetWorldScale = isMage ? 0.96f : 1.05f;
        _modularRoot.transform.localScale = Vector3.one * (targetWorldScale / parentScaleY);
    }

    private GameObject FindLegacySwordTemplate()
    {
        var drv = GetComponent<PlayerAnimationDriver>();
        if (drv != null)
        {
            if (drv.SwordHand != null) return drv.SwordHand;
            if (drv.SwordBack != null) return drv.SwordBack;
        }

        GameObject found = FindChildByName(transform, "Sword_Hand")
                           ?? FindChildByName(transform, "Sword_Back")
                           ?? FindChildByName(transform, "SwordSocket")
                           ?? FindChildByName(transform, "BackSwordSocket");
        if (found != null) return found;

        // ค้นหาจาก MeshFilter ที่มีชื่อหรือเมชเป็นดาบ GreatSword โดยตรง (รองรับกรณีถอดสคริปต์แล้วใน PreviewStudio)
        var mfs = GetComponentsInChildren<MeshFilter>(true);
        for (int i = 0; i < mfs.Length; i++)
        {
            var mf = mfs[i];
            if (mf == null || mf.sharedMesh == null) continue;
            string goName = mf.gameObject.name;
            string meshName = mf.sharedMesh.name;
            if (goName.IndexOf("Hitbox", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (goName.IndexOf("Sword", StringComparison.OrdinalIgnoreCase) >= 0 ||
                meshName.IndexOf("Sword", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return mf.gameObject;
            }
        }
        return null;
    }

    /// <summary>
    /// โหมดเริ่มต้นตัวเปล่า (Bare Lv.1) — ไม่มีเกราะเลยทั้ง 6 ช่อง + แสดงหน้าตาและทรงผมที่แต่งเอง + อาวุธเริ่มต้น
    /// </summary>
    public void ApplyBareStarterForClass(bool isMage, uint packedFace = 0u)
    {
        if (!IsInitialized) return;
        ulong bareGear = PackGear(
            helm: 0, chest: 0, gloves: 0, belt: 0, legs: 0, boots: 0,
            weapon: isMage ? WeaponApprenticeStaff : WeaponStarterSword,
            shield: ShieldNone);
        ApplyPackedAppearance(bareGear, packedFace, hideHelmet: false, force: true);
        if (_isPreviewOnly)
        {
            if (_weaponHandObj != null) _weaponHandObj.SetActive(isMage);
            if (_weaponBackObj != null) _weaponBackObj.SetActive(!isMage);
        }
    }

    /// <summary>
    /// โหมดลองสวมชุดเกราะตัวอย่าง (Preview Full Set) ในหน้าสร้าง/แต่งตัวละคร
    /// </summary>
    public void ApplyShowcasePresetForClass(bool isMage, uint packedFace = 0u)
    {
        if (!IsInitialized) return;
        ulong gear = isMage
            ? PackGear(
                helm: EncodeArmorCode(3, 3),
                chest: EncodeArmorCode(4, 3),
                gloves: EncodeArmorCode(4, 3),
                belt: EncodeArmorCode(4, 3),
                legs: EncodeArmorCode(4, 3),
                boots: EncodeArmorCode(4, 3),
                weapon: WeaponAstralStaff,
                shield: OffhandSovereignGrimoire)
            : PackGear(
                helm: EncodeArmorCode(4, 2),
                chest: EncodeArmorCode(4, 2),
                gloves: EncodeArmorCode(4, 2),
                belt: EncodeArmorCode(4, 2),
                legs: EncodeArmorCode(4, 2),
                boots: EncodeArmorCode(4, 2),
                weapon: WeaponSteelClaymore,
                shield: ShieldAegisTower);

        ApplyPackedAppearance(gear, packedFace, hideHelmet: false, force: true);
        if (_isPreviewOnly)
        {
            if (_weaponHandObj != null) _weaponHandObj.SetActive(isMage);
            if (_weaponBackObj != null) _weaponBackObj.SetActive(!isMage);
        }
    }

    // ------------------------------------------------------------------ 6-SLOT PACKING & INVENTORY MAPPING

    public static byte EncodeArmorCode(int armorType, int armorColor)
    {
        if (armorType < 1 || armorType > 6) return 0;
        int c = Mathf.Clamp(armorColor, 1, 3);
        return (byte)((armorType - 1) * 3 + c);
    }

    public static bool DecodeArmorCode(byte code, out int armorType, out int armorColor)
    {
        if (code < 1 || code > 18)
        {
            armorType = 0;
            armorColor = 1;
            return false;
        }
        int zeroBased = code - 1;
        armorType = (zeroBased / 3) + 1;
        armorColor = (zeroBased % 3) + 1;
        return true;
    }

    public static ulong PackGear(byte helm, byte chest, byte gloves, byte belt, byte legs, byte boots, byte weapon, byte shield)
    {
        return ((ulong)helm << 0) |
               ((ulong)chest << 8) |
               ((ulong)gloves << 16) |
               ((ulong)belt << 24) |
               ((ulong)legs << 32) |
               ((ulong)boots << 40) |
               ((ulong)weapon << 48) |
               ((ulong)shield << 56);
    }

    public static void UnpackGear(ulong packed,
        out byte helm, out byte chest, out byte gloves, out byte belt,
        out byte legs, out byte boots, out byte weapon, out byte shield)
    {
        helm = (byte)((packed >> 0) & 0xFF);
        chest = (byte)((packed >> 8) & 0xFF);
        gloves = (byte)((packed >> 16) & 0xFF);
        belt = (byte)((packed >> 24) & 0xFF);
        legs = (byte)((packed >> 32) & 0xFF);
        boots = (byte)((packed >> 40) & 0xFF);
        weapon = (byte)((packed >> 48) & 0xFF);
        shield = (byte)((packed >> 56) & 0xFF);
    }

    public static byte ResolveModularArmorCode(ItemData item, EquipmentSlotType slot)
    {
        if (item == null) return 0; // ช่องว่าง = ไม่ใส่เกราะ (ตัวเปล่า!)
        byte explicitCode = item.GetModularArmorCode();
        if (explicitCode > 0) return explicitCode;

        // Fallback อัตโนมัติสำหรับไอเทมเกราะเก่าที่ยังไม่ได้ตั้ง modularArmorType
        int t = item.tier switch
        {
            ItemTier.Legendary => 6,
            ItemTier.Epic => 4,
            ItemTier.Rare => 2,
            _ => 1
        };
        return EncodeArmorCode(t, 1);
    }

    public static ulong ComputePackedGearFromInventory(InventoryManager inv, bool isMage)
    {
        if (inv == null)
        {
            return PackGear(0, 0, 0, 0, 0, 0, isMage ? WeaponApprenticeStaff : WeaponStarterSword, ShieldNone);
        }

        byte helm = ResolveModularArmorCode(inv.GetEquippedItem(EquipmentSlotType.Helmet), EquipmentSlotType.Helmet);
        byte chest = ResolveModularArmorCode(inv.GetEquippedItem(EquipmentSlotType.Armor), EquipmentSlotType.Armor);
        byte gloves = ResolveModularArmorCode(inv.GetEquippedItem(EquipmentSlotType.Gloves), EquipmentSlotType.Gloves);
        byte belt = ResolveModularArmorCode(inv.GetEquippedItem(EquipmentSlotType.Belt), EquipmentSlotType.Belt);
        byte legs = ResolveModularArmorCode(inv.GetEquippedItem(EquipmentSlotType.Pants), EquipmentSlotType.Pants);
        byte boots = ResolveModularArmorCode(inv.GetEquippedItem(EquipmentSlotType.Boots), EquipmentSlotType.Boots);
        byte weapon = ResolveWeaponVisualId(inv.GetEquippedItem(EquipmentSlotType.Sword), isMage);
        byte shield = ResolveShieldVisualId(inv.GetEquippedItem(EquipmentSlotType.Shield), isMage);

        return PackGear(helm, chest, gloves, belt, legs, boots, weapon, shield);
    }

    public static ulong ComputePackedGearFromProfileSlot(int slotIndex, bool isMage)
    {
        byte helm = 0, chest = 0, gloves = 0, belt = 0, legs = 0, boots = 0;
        byte weapon = isMage ? WeaponApprenticeStaff : WeaponStarterSword;
        byte shield = ShieldNone;

        if (slotIndex < 0 || slotIndex >= CharacterProfileManager.MaxProfileSlots)
            return PackGear(helm, chest, gloves, belt, legs, boots, weapon, shield);

        try
        {
            string baseKey = PlayerSaveManager.ResolveBaseAccountKey();
            string slotKey = CharacterProfileManager.ResolveSaveKeyForSlot(baseKey, slotIndex);
            string path = PlayerSaveManager.GetSavePath(slotKey);
            if (!File.Exists(path))
                return PackGear(helm, chest, gloves, belt, legs, boots, weapon, shield);

            string raw = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(raw))
                return PackGear(helm, chest, gloves, belt, legs, boots, weapon, shield);

            var save = JsonUtility.FromJson<PlayerSaveData>(raw);
            if (save == null || save.equippedSlots == null)
                return PackGear(helm, chest, gloves, belt, legs, boots, weapon, shield);

            for (int i = 0; i < save.equippedSlots.Count; i++)
            {
                var eq = save.equippedSlots[i];
                if (eq == null || string.IsNullOrEmpty(eq.itemId)) continue;
                ItemData item = ItemRegistry.Get(eq.itemId);
                var slotType = (EquipmentSlotType)eq.slotType;

                switch (slotType)
                {
                    case EquipmentSlotType.Helmet:
                        helm = ResolveModularArmorCode(item, slotType);
                        break;
                    case EquipmentSlotType.Armor:
                        chest = ResolveModularArmorCode(item, slotType);
                        break;
                    case EquipmentSlotType.Gloves:
                        gloves = ResolveModularArmorCode(item, slotType);
                        break;
                    case EquipmentSlotType.Belt:
                        belt = ResolveModularArmorCode(item, slotType);
                        break;
                    case EquipmentSlotType.Pants:
                        legs = ResolveModularArmorCode(item, slotType);
                        break;
                    case EquipmentSlotType.Boots:
                        boots = ResolveModularArmorCode(item, slotType);
                        break;
                    case EquipmentSlotType.Sword:
                        weapon = item != null ? ResolveWeaponVisualId(item, isMage) : ResolveWeaponVisualIdByItemId(eq.itemId, isMage);
                        break;
                    case EquipmentSlotType.Shield:
                        shield = item != null ? ResolveShieldVisualId(item, isMage) : ResolveShieldVisualIdByItemId(eq.itemId, isMage);
                        break;
                }
            }
        }
        catch { }

        return PackGear(helm, chest, gloves, belt, legs, boots, weapon, shield);
    }

    /// <summary>
    /// สวมใส่ชิ้นส่วนเกราะแยกอิสระทั้ง 6 ช่อง (0 = เปลือย/ไม่ใส่) + อาวุธ + โล่/ตำรา + หน้าตาทรงผมที่ผู้เล่นแต่งเอง
    /// </summary>
    public void ApplyPackedAppearance(ulong packedGear, uint packedFace, bool hideHelmet = false, bool force = false)
    {
        if (!IsInitialized) return;
        if (_hasAppliedOnce && !force &&
            packedGear == _lastPackedGear &&
            packedFace == _lastPackedFace &&
            hideHelmet == _lastHideHelmet)
        {
            return;
        }

        UnpackGear(packedGear,
            out byte helm, out byte chest, out byte gloves, out byte belt,
            out byte legs, out byte boots, out byte weapon, out byte shield);

        UnpackGear(_lastPackedGear,
            out byte prevHelm, out byte prevChest, out byte prevGloves, out byte prevBelt,
            out byte prevLegs, out byte prevBoots, out byte prevWeapon, out byte prevShield);

        bool first = !_hasAppliedOnce || force;
        bool faceChanged = first || packedFace != _lastPackedFace;
        bool helmChanged = first || helm != prevHelm || hideHelmet != _lastHideHelmet;
        bool chestChanged = first || chest != prevChest;
        bool glovesChanged = first || gloves != prevGloves;
        bool beltChanged = first || belt != prevBelt;
        bool legsChanged = first || legs != prevLegs;
        bool bootsChanged = first || boots != prevBoots;
        bool weaponChanged = first || weapon != prevWeapon;
        bool shieldChanged = first || shield != prevShield;

        _lastPackedGear = packedGear;
        _lastPackedFace = packedFace;
        _lastHideHelmet = hideHelmet;
        _hasAppliedOnce = true;

        if (faceChanged)
            ApplyFaceConfig(ModularFaceConfig.Unpack(packedFace, IsMageClass));

        if (chestChanged) ApplySingleArmorSlot(_chestsGroup, "Chest Armor", chest);
        if (glovesChanged) ApplySingleArmorSlot(_armsGroup, "Arm Armor", gloves);
        if (beltChanged) ApplySingleArmorSlot(_beltsGroup, "Belt Armor", belt);
        if (legsChanged) ApplySingleArmorSlot(_legsGroup, "Legs Armor", legs);
        if (bootsChanged) ApplySingleArmorSlot(_feetGroup, "Feet Armor", boots);

        if (helmChanged || faceChanged)
        {
            bool showHelm = helm > 0 && !hideHelmet;
            if (showHelm)
            {
                if (_headsGroup != null) _headsGroup.gameObject.SetActive(true);
                ApplySingleArmorSlot(_headsGroup, "Head Armor", helm);
                if (_facePartsRoot != null) _facePartsRoot.gameObject.SetActive(false);
            }
            else
            {
                DeactivateAllChildren(_headsGroup);
                if (_headsGroup != null) _headsGroup.gameObject.SetActive(false);
                if (_facePartsRoot != null) _facePartsRoot.gameObject.SetActive(true);
            }
        }

        if (weaponChanged) ApplyWeaponVisual(weapon);
        if (shieldChanged) ApplyShieldOrOffhandVisual(shield);
    }

    public void ApplyFaceConfig(ModularFaceConfig cfg)
    {
        _currentFace = cfg;
        if (_facePartsRoot == null) return;

        Transform hairs = _facePartsRoot.Find("HAIRS");
        Transform eyes = _facePartsRoot.Find("EYES");
        Transform eyebrows = _facePartsRoot.Find("EYEBROWS");
        Transform noses = _facePartsRoot.Find("NOSES");
        Transform ears = _facePartsRoot.Find("EARS");
        Transform faceHairs = _facePartsRoot.Find("FACE HAIRS");

        if (cfg.hairType == 0)
            DeactivateAllChildren(hairs);
        else
            ActivatePart(hairs, $"Hair Type {Mathf.Clamp(cfg.hairType, 1, 5)} Color {Mathf.Clamp(cfg.hairColor, 1, 5)}");

        ActivatePart(eyes, $"Eyes Type {Mathf.Clamp(cfg.eyesType, 1, 5)} Color {Mathf.Clamp(cfg.eyesColor, 1, 5)}");
        ActivatePart(eyebrows, $"Eyebrow Type {Mathf.Clamp(cfg.eyebrowType, 1, 5)} Color {Mathf.Clamp(cfg.eyebrowColor, 1, 5)}");
        ActivatePart(noses, $"Nose Type {Mathf.Clamp(cfg.noseType, 1, 5)}");
        ActivatePart(ears, $"Ears Type {Mathf.Clamp(cfg.earsType, 1, 2)}");

        if (cfg.faceHairType == 0)
            DeactivateAllChildren(faceHairs);
        else
            ActivatePart(faceHairs, $"Face Hair Type {Mathf.Clamp(cfg.faceHairType, 1, 5)} Color {Mathf.Clamp(cfg.faceHairColor, 1, 5)}");

        ApplySkinTone(cfg.skinTone);
    }

    private Material _skinMaterialInstance;

    private void ApplySkinTone(byte skinTone)
    {
        if (_modularRoot == null) return;
        int idx = Mathf.Clamp(skinTone, 0, ModularFaceConfig.SkinTonePalette.Length - 1);
        Color tint = ModularFaceConfig.SkinTonePalette[idx];

        Transform baseMeshTr = FindChildByName(_modularRoot.transform, "Base Character Mesh")?.transform;
        Transform noses = _facePartsRoot != null ? _facePartsRoot.Find("NOSES") : null;
        Transform ears = _facePartsRoot != null ? _facePartsRoot.Find("EARS") : null;

        if (_skinMaterialInstance == null && baseMeshTr != null)
        {
            var baseSmr = baseMeshTr.GetComponent<SkinnedMeshRenderer>();
            if (baseSmr != null && baseSmr.sharedMaterial != null)
            {
                _skinMaterialInstance = new Material(baseSmr.sharedMaterial);
                _runtimeMaterials.Add(_skinMaterialInstance);
            }
        }
        if (_skinMaterialInstance == null) return;

        if (_skinMaterialInstance.HasProperty("_BaseColor")) _skinMaterialInstance.SetColor("_BaseColor", tint);
        if (_skinMaterialInstance.HasProperty("_Color")) _skinMaterialInstance.SetColor("_Color", tint);

        ApplyMaterialToRenderer(baseMeshTr, _skinMaterialInstance);
        ApplyMaterialToGroup(noses, _skinMaterialInstance);
        ApplyMaterialToGroup(ears, _skinMaterialInstance);
    }

    private static void ApplyMaterialToRenderer(Transform tr, Material mat)
    {
        if (tr == null || mat == null) return;
        var smr = tr.GetComponent<SkinnedMeshRenderer>();
        if (smr != null) smr.sharedMaterial = mat;
    }

    private static void ApplyMaterialToGroup(Transform grp, Material mat)
    {
        if (grp == null || mat == null) return;
        for (int i = 0; i < grp.childCount; i++)
            ApplyMaterialToRenderer(grp.GetChild(i), mat);
    }

    private static void ApplySingleArmorSlot(Transform group, string partPrefix, byte code)
    {
        if (group == null) return;
        if (!DecodeArmorCode(code, out int type, out int color))
        {
            // code == 0 -> ช่องว่าง ไม่ใส่เกราะ (เห็นตัวเปล่า!)
            DeactivateAllChildren(group);
            return;
        }
        group.gameObject.SetActive(true);
        ActivatePart(group, $"{partPrefix} Type {type} Color {color}");
    }

    // ------------------------------------------------------------------ ITEM -> VISUAL ID MAPPING

    public static void ComputeVisualIdsFromInventory(
        InventoryManager inv,
        bool isMage,
        out byte armorId,
        out byte pantsId,
        out byte weaponId,
        out byte shieldId)
    {
        ItemData eqArmor = inv != null ? inv.GetEquippedItem(EquipmentSlotType.Armor) : null;
        ItemData eqPants = inv != null ? inv.GetEquippedItem(EquipmentSlotType.Pants) : null;
        ItemData eqWeapon = inv != null ? inv.GetEquippedItem(EquipmentSlotType.Sword) : null;
        ItemData eqShield = inv != null ? inv.GetEquippedItem(EquipmentSlotType.Shield) : null;

        armorId = ResolveArmorVisualId(eqArmor, isMage);
        pantsId = ResolvePantsVisualId(eqPants, isMage);
        weaponId = ResolveWeaponVisualId(eqWeapon, isMage);
        shieldId = ResolveShieldVisualId(eqShield, isMage);
    }

    /// <summary>
    /// โหลดชุดเกราะ/กางเกง/อาวุธ/โล่จริงจากไฟล์เซฟของช่องโปรไฟล์ (ใช้โชว์ในหน้า Main Menu 3D, หน้าเลือกตัวละคร 3D และ 3D Lobby)
    /// </summary>
    public static bool ComputeVisualIdsFromProfileSlot(
        int slotIndex,
        bool isMage,
        out byte armorId,
        out byte pantsId,
        out byte weaponId,
        out byte shieldId)
    {
        armorId = isMage ? ArmorUnarmoredMage : ArmorUnarmoredWarrior;
        pantsId = isMage ? PantsUnarmoredMage : PantsUnarmoredWarrior;
        weaponId = isMage ? WeaponApprenticeStaff : WeaponStarterSword;
        shieldId = ShieldNone;

        if (slotIndex < 0 || slotIndex >= CharacterProfileManager.MaxProfileSlots)
            return false;

        try
        {
            string baseKey = PlayerSaveManager.ResolveBaseAccountKey();
            string slotKey = CharacterProfileManager.ResolveSaveKeyForSlot(baseKey, slotIndex);
            string path = PlayerSaveManager.GetSavePath(slotKey);
            if (!File.Exists(path)) return false;

            string raw = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(raw)) return false;

            var save = JsonUtility.FromJson<PlayerSaveData>(raw);
            if (save == null || save.equippedSlots == null || save.equippedSlots.Count == 0)
                return false;

            for (int i = 0; i < save.equippedSlots.Count; i++)
            {
                var eq = save.equippedSlots[i];
                if (eq == null || string.IsNullOrEmpty(eq.itemId)) continue;
                ItemData item = ItemRegistry.Get(eq.itemId);
                var slotType = (EquipmentSlotType)eq.slotType;

                if (slotType == EquipmentSlotType.Armor)
                    armorId = item != null ? ResolveArmorVisualId(item, isMage) : ResolveArmorVisualIdByItemId(eq.itemId, isMage);
                else if (slotType == EquipmentSlotType.Pants)
                    pantsId = item != null ? ResolvePantsVisualId(item, isMage) : ResolvePantsVisualIdByItemId(eq.itemId, isMage);
                else if (slotType == EquipmentSlotType.Sword)
                    weaponId = item != null ? ResolveWeaponVisualId(item, isMage) : ResolveWeaponVisualIdByItemId(eq.itemId, isMage);
                else if (slotType == EquipmentSlotType.Shield)
                    shieldId = item != null ? ResolveShieldVisualId(item, isMage) : ResolveShieldVisualIdByItemId(eq.itemId, isMage);
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static byte ResolveArmorVisualIdByItemId(string id, bool isMage)
    {
        if (string.IsNullOrEmpty(id)) return isMage ? ArmorUnarmoredMage : ArmorUnarmoredWarrior;
        if (id.Equals("boss_death_sovereign_plate", StringComparison.OrdinalIgnoreCase))
            return isMage ? ArmorBossSovereignMage : ArmorBossSovereignWarrior;
        if (id.Equals("chainmail_cuirass", StringComparison.OrdinalIgnoreCase))
            return isMage ? ArmorMageRare : ArmorChainmailWarrior;
        if (id.Equals("hunter_vest", StringComparison.OrdinalIgnoreCase))
            return isMage ? ArmorUnarmoredMage : ArmorHunterVest;
        return isMage ? ArmorMageEpic : ArmorEpicKnight;
    }

    public static byte ResolvePantsVisualIdByItemId(string id, bool isMage)
    {
        if (string.IsNullOrEmpty(id)) return isMage ? PantsUnarmoredMage : PantsUnarmoredWarrior;
        if (id.Equals("sovereign_war_greaves", StringComparison.OrdinalIgnoreCase)) return PantsSovereignGreaves;
        if (id.Equals("boss_unknown_frost_greaves", StringComparison.OrdinalIgnoreCase)) return PantsFrostVoidGreaves;
        if (id.Equals("valkyrie_greaves", StringComparison.OrdinalIgnoreCase)) return PantsValkyrieGreaves;
        if (id.Equals("plated_greaves", StringComparison.OrdinalIgnoreCase)) return PantsPlatedGreaves;
        if (id.Equals("leather_greaves", StringComparison.OrdinalIgnoreCase)) return PantsLeatherGreaves;
        return isMage ? PantsUnarmoredMage : PantsUnarmoredWarrior;
    }

    public static byte ResolveWeaponVisualIdByItemId(string id, bool isMage)
    {
        if (string.IsNullOrEmpty(id)) return isMage ? WeaponApprenticeStaff : WeaponIronSword;
        if (id.Equals("astral_sovereign_scepter", StringComparison.OrdinalIgnoreCase)) return WeaponStarlightScepter;
        if (id.Equals("skyfire_meteor_staff", StringComparison.OrdinalIgnoreCase)) return WeaponSkyfireStaff;
        if (id.Equals("voidweaver_staff", StringComparison.OrdinalIgnoreCase)) return WeaponVoidweaverStaff;
        if (id.Equals("frostspire_rod", StringComparison.OrdinalIgnoreCase)) return WeaponFrostspireRod;
        if (id.Equals("astral_crystal_staff", StringComparison.OrdinalIgnoreCase)) return WeaponAstralStaff;
        if (id.Equals("emerald_wand_staff", StringComparison.OrdinalIgnoreCase)) return WeaponDruidStaff;
        if (id.Equals("apprentice_arcane_staff", StringComparison.OrdinalIgnoreCase)) return WeaponApprenticeStaff;
        if (id.Equals("boss_death_scythe", StringComparison.OrdinalIgnoreCase)) return WeaponDeathScythe;
        if (id.Equals("boss_inferno_fang_blade", StringComparison.OrdinalIgnoreCase) ||
            id.Equals("sovereign_greatsword_shard", StringComparison.OrdinalIgnoreCase)) return WeaponInfernoSkyfang;
        if (id.Equals("runed_whetstone", StringComparison.OrdinalIgnoreCase)) return WeaponRunedGreatsword;
        if (id.Equals("boss_minotaur_greataxe", StringComparison.OrdinalIgnoreCase) ||
            id.Equals("obsidian_cleaver", StringComparison.OrdinalIgnoreCase)) return WeaponMinotaurWaraxe;
        if (id.Equals("steel_claymore", StringComparison.OrdinalIgnoreCase)) return WeaponSteelClaymore;
        if (id.Equals("bronze_warblade", StringComparison.OrdinalIgnoreCase)) return WeaponBronzeWarblade;
        if (id.Equals("iron_sword", StringComparison.OrdinalIgnoreCase)) return WeaponIronSword;
        return isMage ? WeaponApprenticeStaff : WeaponIronSword;
    }

    public static byte ResolveShieldVisualIdByItemId(string id, bool isMage)
    {
        if (string.IsNullOrEmpty(id)) return ShieldNone;
        if (id.Equals("souleater_arcane_codex", StringComparison.OrdinalIgnoreCase) ||
            id.Equals("boneyard_astral_tome", StringComparison.OrdinalIgnoreCase)) return OffhandSoulEaterCodex;
        if (id.Equals("sovereign_arcane_grimoire", StringComparison.OrdinalIgnoreCase)) return OffhandSovereignGrimoire;
        if (id.Equals("frostvoid_spirit_orb", StringComparison.OrdinalIgnoreCase)) return OffhandFrostOrb;
        if (id.Equals("boss_soul_eater_bulwark", StringComparison.OrdinalIgnoreCase)) return ShieldSoulEaterAegis;
        if (id.Equals("dragonscale_bulwark", StringComparison.OrdinalIgnoreCase)) return ShieldDragonscale;
        if (id.Equals("aegis_tower_shield", StringComparison.OrdinalIgnoreCase)) return ShieldAegisTower;
        if (id.Equals("guardian_kite_shield", StringComparison.OrdinalIgnoreCase)) return ShieldGuardianKite;
        if (id.Equals("wooden_buckler", StringComparison.OrdinalIgnoreCase)) return ShieldWoodenBuckler;
        return ShieldNone;
    }

    public static byte ResolveArmorVisualId(ItemData item, bool isMage)
    {
        if (item == null)
            return isMage ? ArmorUnarmoredMage : ArmorUnarmoredWarrior;

        string id = item.itemId ?? string.Empty;
        if (id.Equals("boss_death_sovereign_plate", StringComparison.OrdinalIgnoreCase))
            return isMage ? ArmorBossSovereignMage : ArmorBossSovereignWarrior;

        if (id.Equals("chainmail_cuirass", StringComparison.OrdinalIgnoreCase))
            return isMage ? ArmorMageRare : ArmorChainmailWarrior;

        if (id.Equals("hunter_vest", StringComparison.OrdinalIgnoreCase))
            return isMage ? ArmorUnarmoredMage : ArmorHunterVest;

        // Fallback ตามระดับ ItemTier (รองรับไอเทมใหม่ในอนาคตอัตโนมัติ!)
        if (isMage)
        {
            return item.tier switch
            {
                ItemTier.Legendary => ArmorBossSovereignMage,
                ItemTier.Epic => ArmorMageEpic,
                ItemTier.Rare => ArmorMageRare,
                _ => ArmorUnarmoredMage
            };
        }

        return item.tier switch
        {
            ItemTier.Legendary => ArmorBossSovereignWarrior,
            ItemTier.Epic => ArmorEpicKnight,
            ItemTier.Rare => ArmorChainmailWarrior,
            _ => ArmorHunterVest
        };
    }

    public static byte ResolvePantsVisualId(ItemData item, bool isMage)
    {
        if (item == null)
            return isMage ? PantsUnarmoredMage : PantsUnarmoredWarrior;

        string id = item.itemId ?? string.Empty;
        if (id.Equals("sovereign_war_greaves", StringComparison.OrdinalIgnoreCase))
            return PantsSovereignGreaves;
        if (id.Equals("boss_unknown_frost_greaves", StringComparison.OrdinalIgnoreCase))
            return PantsFrostVoidGreaves;
        if (id.Equals("valkyrie_greaves", StringComparison.OrdinalIgnoreCase))
            return PantsValkyrieGreaves;
        if (id.Equals("plated_greaves", StringComparison.OrdinalIgnoreCase))
            return PantsPlatedGreaves;
        if (id.Equals("leather_greaves", StringComparison.OrdinalIgnoreCase))
            return PantsLeatherGreaves;

        return item.tier switch
        {
            ItemTier.Legendary => PantsSovereignGreaves,
            ItemTier.Epic => PantsValkyrieGreaves,
            ItemTier.Rare => PantsPlatedGreaves,
            _ => PantsLeatherGreaves
        };
    }

    public static byte ResolveWeaponVisualId(ItemData item, bool isMage)
    {
        if (item == null)
            return isMage ? WeaponApprenticeStaff : WeaponIronSword;

        if (item.modularWeaponVisualId > 0)
            return item.modularWeaponVisualId;

        string id = item.itemId ?? string.Empty;
        byte byId = ResolveWeaponVisualIdByItemId(id, isMage);
        if (byId != (isMage ? WeaponApprenticeStaff : WeaponIronSword))
            return byId;

        if (isMage || item.requiredClass == CombatClassType.Magic || item.weaponArchetype == WeaponArchetype.MagicStaff)
        {
            return item.tier switch
            {
                ItemTier.Legendary => WeaponSkyfireStaff,
                ItemTier.Epic => WeaponVoidweaverStaff,
                ItemTier.Rare => WeaponAstralStaff,
                _ => WeaponApprenticeStaff
            };
        }

        return item.tier switch
        {
            ItemTier.Legendary => WeaponInfernoSkyfang,
            ItemTier.Epic => WeaponRunedGreatsword,
            ItemTier.Rare => WeaponSteelClaymore,
            _ => WeaponIronSword
        };
    }

    public static byte ResolveShieldVisualId(ItemData item, bool isMage)
    {
        if (item == null) return ShieldNone;

        string id = item.itemId ?? string.Empty;
        if (id.Equals("souleater_arcane_codex", StringComparison.OrdinalIgnoreCase) ||
            id.Equals("boneyard_astral_tome", StringComparison.OrdinalIgnoreCase))
            return OffhandSoulEaterCodex;
        if (id.Equals("sovereign_arcane_grimoire", StringComparison.OrdinalIgnoreCase))
            return OffhandSovereignGrimoire;
        if (id.Equals("frostvoid_spirit_orb", StringComparison.OrdinalIgnoreCase))
            return OffhandFrostOrb;

        if (id.Equals("boss_soul_eater_bulwark", StringComparison.OrdinalIgnoreCase))
            return ShieldSoulEaterAegis;
        if (id.Equals("dragonscale_bulwark", StringComparison.OrdinalIgnoreCase))
            return ShieldDragonscale;
        if (id.Equals("aegis_tower_shield", StringComparison.OrdinalIgnoreCase))
            return ShieldAegisTower;
        if (id.Equals("guardian_kite_shield", StringComparison.OrdinalIgnoreCase))
            return ShieldGuardianKite;
        if (id.Equals("wooden_buckler", StringComparison.OrdinalIgnoreCase))
            return ShieldWoodenBuckler;

        if (isMage)
        {
            return item.tier switch
            {
                ItemTier.Legendary => OffhandSoulEaterCodex,
                ItemTier.Epic => OffhandSovereignGrimoire,
                _ => OffhandFrostOrb
            };
        }

        return item.tier switch
        {
            ItemTier.Legendary => ShieldDragonscale,
            ItemTier.Epic => ShieldAegisTower,
            ItemTier.Rare => ShieldGuardianKite,
            _ => ShieldWoodenBuckler
        };
    }

    // ------------------------------------------------------------------ APPLY VISUALS

    public void ApplyVisualIds(byte armorId, byte pantsId, byte weaponId, byte shieldId, bool hideHelmet = false, bool force = false)
    {
        if (!IsInitialized) return;
        if (_hasAppliedOnce && !force &&
            armorId == _lastArmorId &&
            pantsId == _lastPantsId &&
            weaponId == _lastWeaponId &&
            shieldId == _lastShieldId &&
            hideHelmet == _lastHideHelmet)
        {
            return;
        }

        bool armorChanged = !_hasAppliedOnce || force || armorId != _lastArmorId || hideHelmet != _lastHideHelmet;
        bool pantsChanged = !_hasAppliedOnce || force || pantsId != _lastPantsId;
        bool weaponChanged = !_hasAppliedOnce || force || weaponId != _lastWeaponId;
        bool shieldChanged = !_hasAppliedOnce || force || shieldId != _lastShieldId;

        _lastArmorId = armorId;
        _lastPantsId = pantsId;
        _lastWeaponId = weaponId;
        _lastShieldId = shieldId;
        _lastHideHelmet = hideHelmet;
        _hasAppliedOnce = true;

        if (armorChanged) ApplyArmorSet(armorId, hideHelmet);
        if (pantsChanged) ApplyPantsSet(pantsId);
        if (weaponChanged) ApplyWeaponVisual(weaponId);
        if (shieldChanged) ApplyShieldOrOffhandVisual(shieldId);
    }

    private void ApplyArmorSet(byte armorId, bool hideHelmet)
    {
        int chestType = 1, chestColor = 1;
        int armType = 1, armColor = 1;
        int beltType = 1, beltColor = 1;
        int headType = 0, headColor = 1; // 0 = no helmet (show face & hair)

        switch (armorId)
        {
            case ArmorUnarmoredWarrior:
                chestType = 1; chestColor = 1;
                armType = 1; armColor = 1;
                beltType = 1; beltColor = 1;
                headType = 0;
                break;
            case ArmorHunterVest:
                chestType = 2; chestColor = 1;
                armType = 2; armColor = 1;
                beltType = 2; beltColor = 1;
                headType = 0;
                break;
            case ArmorChainmailWarrior:
                chestType = 3; chestColor = 1;
                armType = 3; armColor = 1;
                beltType = 3; beltColor = 1;
                headType = 2; headColor = 1;
                break;
            case ArmorEpicKnight:
                chestType = 4; chestColor = 2;
                armType = 4; armColor = 2;
                beltType = 4; beltColor = 2;
                headType = 4; headColor = 2;
                break;
            case ArmorBossSovereignWarrior:
                chestType = 6; chestColor = 3;
                armType = 6; armColor = 3;
                beltType = 6; beltColor = 3;
                headType = 6; headColor = 3;
                break;

            // Mage Progression (ชุดคลุม/เกราะจอมเวทปิดมิดชิด โทนน้ำเงิน-ม่วง-ทอง ไม่เปิดอก)
            case ArmorUnarmoredMage:
                chestType = 2; chestColor = 3;
                armType = 2; armColor = 3;
                beltType = 2; beltColor = 3;
                headType = 0;
                break;
            case ArmorMageRare:
                chestType = 3; chestColor = 3;
                armType = 3; armColor = 3;
                beltType = 3; beltColor = 3;
                headType = 3; headColor = 3;
                break;
            case ArmorMageEpic:
                chestType = 4; chestColor = 3;
                armType = 4; armColor = 3;
                beltType = 4; beltColor = 3;
                headType = 3; headColor = 2;
                break;
            case ArmorBossSovereignMage:
                chestType = 6; chestColor = 2;
                armType = 6; armColor = 2;
                beltType = 6; beltColor = 2;
                headType = 6; headColor = 2;
                break;
        }

        ActivatePart(_chestsGroup, $"Chest Armor Type {chestType} Color {chestColor}");
        ActivatePart(_armsGroup, $"Arm Armor Type {armType} Color {armColor}");
        ActivatePart(_beltsGroup, $"Belt Armor Type {beltType} Color {beltColor}");

        bool showHelm = headType > 0 && !hideHelmet;
        if (showHelm)
        {
            if (_headsGroup != null) _headsGroup.gameObject.SetActive(true);
            ActivatePart(_headsGroup, $"Head Armor Type {headType} Color {headColor}");
            if (_facePartsRoot != null) _facePartsRoot.gameObject.SetActive(false);
        }
        else
        {
            DeactivateAllChildren(_headsGroup);
            if (_headsGroup != null) _headsGroup.gameObject.SetActive(false);
            if (_facePartsRoot != null) _facePartsRoot.gameObject.SetActive(true);
        }
    }

    private void ApplyPantsSet(byte pantsId)
    {
        int legsType = 1, legsColor = 1;
        int feetType = 1, feetColor = 1;

        switch (pantsId)
        {
            case PantsUnarmoredWarrior:
                legsType = 1; legsColor = 1;
                feetType = 1; feetColor = 1;
                break;
            case PantsLeatherGreaves:
                legsType = 2; legsColor = 1;
                feetType = 2; feetColor = 1;
                break;
            case PantsPlatedGreaves:
                legsType = 3; legsColor = 1;
                feetType = 3; feetColor = 1;
                break;
            case PantsValkyrieGreaves:
                legsType = 4; legsColor = 2;
                feetType = 4; feetColor = 2;
                break;
            case PantsFrostVoidGreaves:
                legsType = 5; legsColor = 2;
                feetType = 5; feetColor = 2;
                break;
            case PantsSovereignGreaves:
                legsType = 6; legsColor = 1;
                feetType = 6; feetColor = 1;
                break;
            case PantsUnarmoredMage:
                legsType = 2; legsColor = 3;
                feetType = 2; feetColor = 3;
                break;
        }

        ActivatePart(_legsGroup, $"Legs Armor Type {legsType} Color {legsColor}");
        ActivatePart(_feetGroup, $"Feet Armor Type {feetType} Color {feetColor}");
    }

    private void ApplyWeaponVisual(byte weaponId)
    {
        if (IsMageClass || weaponId >= WeaponApprenticeStaff)
        {
            RebuildWeaponOnMount(_weaponHandObj, weaponId, trackRings: true);
            return;
        }

        RebuildWeaponOnMount(_weaponHandObj, weaponId, trackRings: true);
        RebuildWeaponOnMount(_weaponBackObj, weaponId, trackRings: false);
    }

    private void RebuildWeaponOnMount(GameObject mountObj, byte weaponId, bool trackRings)
    {
        if (mountObj == null) return;
        for (int i = mountObj.transform.childCount - 1; i >= 0; i--)
        {
            Transform child = mountObj.transform.GetChild(i);
            // คง WeaponHitbox / ModularBladeBase / ModularBladeTip ไว้ไม่ให้หายเวลาเปลี่ยนดาบ!
            string cn = child.name;
            if (cn == "WeaponHitbox" || cn == "ModularBladeBase" || cn == "ModularBladeTip")
                continue;
            Destroy(child.gameObject);
        }

        BuildWeaponModelGeometry(mountObj.transform, weaponId, CreateUrpLitMat, out Transform rA, out Transform rB);
        if (trackRings)
        {
            _staffRingA = rA;
            _staffRingB = rB;
        }
    }

    private void ApplyShieldOrOffhandVisual(byte shieldId)
    {
        if (_shieldObj != null) { Destroy(_shieldObj); _shieldObj = null; }
        if (_offhandOrbRoot != null) { Destroy(_offhandOrbRoot); _offhandOrbRoot = null; _offhandSpinTarget = null; }

        if (shieldId == ShieldNone) return;

        if (shieldId >= OffhandFrostOrb)
        {
            BuildFloatingArcaneOffhand(shieldId);
        }
        else
        {
            BuildForearmShield(shieldId);
        }
    }

    // ------------------------------------------------------------------ GANZSE GROUP HELPERS

    private void CacheGanzSeGroups()
    {
        if (_modularRoot == null) return;
        _armorPartsRoot = FindChildByName(_modularRoot.transform, "ARMOR PARTS")?.transform;
        _facePartsRoot = FindChildByName(_modularRoot.transform, "FACE DETAILS PARTS")?.transform;

        if (_armorPartsRoot != null)
        {
            _headsGroup = _armorPartsRoot.Find("HEADS");
            _chestsGroup = _armorPartsRoot.Find("CHESTS");
            _armsGroup = _armorPartsRoot.Find("ARMS");
            _beltsGroup = _armorPartsRoot.Find("BELTS");
            _legsGroup = _armorPartsRoot.Find("LEGS");
            _feetGroup = _armorPartsRoot.Find("FEET");
        }
    }

    private void CacheHumanoidBones()
    {
        if (_modularAnimator != null && _modularAnimator.isHuman)
        {
            _rightHandBone = _modularAnimator.GetBoneTransform(HumanBodyBones.RightHand);
            _leftHandBone = _modularAnimator.GetBoneTransform(HumanBodyBones.LeftHand);
            _leftForearmBone = _modularAnimator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            _backChestBone = _modularAnimator.GetBoneTransform(HumanBodyBones.UpperChest)
                             ?? _modularAnimator.GetBoneTransform(HumanBodyBones.Chest)
                             ?? _modularAnimator.GetBoneTransform(HumanBodyBones.Spine);
        }

        // Fallback ค้นจากชื่อกระดูกของ GanzSe โดยตรง (hand_r, hand_l, forearm_l, spine_02/spine_03)
        if (_rightHandBone == null) _rightHandBone = FindChildByName(_modularRoot.transform, "hand_r")?.transform;
        if (_leftHandBone == null) _leftHandBone = FindChildByName(_modularRoot.transform, "hand_l")?.transform;
        if (_leftForearmBone == null) _leftForearmBone = FindChildByName(_modularRoot.transform, "forearm_l")?.transform ?? _leftHandBone;
        if (_backChestBone == null)
            _backChestBone = FindChildByName(_modularRoot.transform, "spine_03")?.transform
                             ?? FindChildByName(_modularRoot.transform, "spine_02")?.transform
                             ?? FindChildByName(_modularRoot.transform, "spine_01")?.transform;
    }

    private void SetupDefaultBaseFace(bool isMage)
    {
        if (_facePartsRoot == null) return;

        Transform hairs = _facePartsRoot.Find("HAIRS");
        Transform eyes = _facePartsRoot.Find("EYES");
        Transform eyebrows = _facePartsRoot.Find("EYEBROWS");
        Transform noses = _facePartsRoot.Find("NOSES");
        Transform ears = _facePartsRoot.Find("EARS");
        Transform faceHairs = _facePartsRoot.Find("FACE HAIRS");

        DeactivateAllChildren(faceHairs); // ใบหน้าสะอาดไร้หนวดสำหรับฮีโร่หลักทั้งสองสาย

        if (isMage)
        {
            ActivatePart(hairs, "Hair Type 1 Color 4");
            ActivatePart(eyes, "Eyes Type 1 Color 4");
            ActivatePart(eyebrows, "Eyebrow Type 1 Color 4");
            ActivatePart(noses, "Nose Type 1");
            ActivatePart(ears, "Ears Type 1");
        }
        else
        {
            ActivatePart(hairs, "Hair Type 1 Color 2");
            ActivatePart(eyes, "Eyes Type 1 Color 2");
            ActivatePart(eyebrows, "Eyebrow Type 1 Color 2");
            ActivatePart(noses, "Nose Type 1");
            ActivatePart(ears, "Ears Type 1");
        }
    }

    private static void ActivatePart(Transform group, string exactChildName)
    {
        if (group == null) return;
        Transform matched = null;
        for (int i = 0; i < group.childCount; i++)
        {
            Transform c = group.GetChild(i);
            bool hit = string.Equals(c.name, exactChildName, StringComparison.OrdinalIgnoreCase);
            if (hit && matched == null) matched = c;
            c.gameObject.SetActive(hit);
        }

        // Fallback: ถ้าชื่อไม่ตรงเป๊ะ ให้เปิดชิ้นแรกในหมวดเพื่อไม่ให้ตัวแหว่ง
        if (matched == null && group.childCount > 0)
            group.GetChild(0).gameObject.SetActive(true);
    }

    private static void DeactivateAllChildren(Transform group)
    {
        if (group == null) return;
        for (int i = 0; i < group.childCount; i++)
            group.GetChild(i).gameObject.SetActive(false);
    }

    // ------------------------------------------------------------------ WEAPON / SHIELD / OFFHAND BUILDERS

    private void BuildWeaponMounts(bool isMage)
    {
        if (_weaponHandObj != null) { Destroy(_weaponHandObj); _weaponHandObj = null; }
        if (_weaponBackObj != null) { Destroy(_weaponBackObj); _weaponBackObj = null; }
        _staffRingA = null;
        _staffRingB = null;

        Transform rHand = _rightHandBone != null ? _rightHandBone : _modularRoot.transform;
        Transform back = _backChestBone != null ? _backChestBone : _modularRoot.transform;

        if (isMage)
        {
            _weaponHandObj = new GameObject("ModularStaff_Hand");
            _weaponHandObj.transform.SetParent(rHand, false);
            // ปรับจุดจับให้เข้ากลางอุ้งมือและร่องนิ้วมือขวาพอดี (ไม่ลอยหรือทะลุหลังมือ!)
            _weaponHandObj.transform.localPosition = new Vector3(0.032f, 0.112f, 0.020f);
            _weaponHandObj.transform.localRotation = Quaternion.Euler(168f, 0f, 4f);
            RebuildWeaponOnMount(_weaponHandObj, WeaponApprenticeStaff, trackRings: true);
            return;
        }

        // สายดาบใหญ่: มือขวาจับด้ามเข้ากลางกำปั้นพอดี ใบดาบพุ่งออกฝั่งนิ้วโป้ง (+Z)
        _weaponHandObj = new GameObject("ModularSword_Hand");
        _weaponHandObj.transform.SetParent(rHand, false);
        _weaponHandObj.transform.localPosition = new Vector3(0.030f, 0.108f, 0.018f);
        _weaponHandObj.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        RebuildWeaponOnMount(_weaponHandObj, WeaponIronSword, trackRings: true);

        // กลางหลัง (spine_03): ด้ามอยู่เหนือไหล่ขวา ใบดาบพาดทแยงแนบแผ่นหลัง
        _weaponBackObj = new GameObject("ModularSword_Back");
        _weaponBackObj.transform.SetParent(back, false);
        _weaponBackObj.transform.localPosition = new Vector3(0.22f, 0.30f, -0.21f);
        _weaponBackObj.transform.localRotation = Quaternion.Euler(4f, 0f, 148f);
        RebuildWeaponOnMount(_weaponBackObj, WeaponIronSword, trackRings: false);
    }

    /// <summary>
    /// ปั้นโมเดลอาวุธ Low-Poly 3D แยกดีไซน์ชัดเจนครบ 14 แบบ (7 อาวุธสายดาบใหญ่ + 7 อาวุธสายเวทย์)
    /// ยิ่งระดับ Rare -> Epic -> Legendary ยิ่งอลังการ มีผลึกเรืองแสง/ปีกมังกร/วงแหวนหมุน และใช้ร่วมกับ 3D Icon Generator ได้ทันที!
    /// </summary>
    public static void BuildWeaponModelGeometry(
        Transform parent,
        byte weaponId,
        Func<Color, float, float, Color, Material> makeMat,
        out Transform ringA,
        out Transform ringB)
    {
        ringA = null;
        ringB = null;
        if (parent == null || makeMat == null) return;

        if (weaponId >= WeaponApprenticeStaff)
        {
            BuildMageWeaponGeometry(parent, weaponId, makeMat, out ringA, out ringB);
        }
        else
        {
            BuildWarriorWeaponGeometry(parent, weaponId, makeMat, out ringA, out ringB);
        }
    }

    private static void BuildWarriorWeaponGeometry(
        Transform parent,
        byte weaponId,
        Func<Color, float, float, Color, Material> makeMat,
        out Transform ringA,
        out Transform ringB)
    {
        ringA = null;
        ringB = null;

        // 1. Iron GreatSword (Normal)
        if (weaponId == WeaponStarterSword || weaponId == WeaponIronSword)
        {
            Material blade = makeMat(new Color(0.76f, 0.79f, 0.84f, 1f), 0.78f, 0.65f, Color.black);
            Material edge = makeMat(new Color(0.90f, 0.92f, 0.96f, 1f), 0.85f, 0.78f, Color.black);
            Material hilt = makeMat(new Color(0.42f, 0.30f, 0.18f, 1f), 0.30f, 0.40f, Color.black);
            Material guard = makeMat(new Color(0.46f, 0.48f, 0.52f, 1f), 0.78f, 0.62f, Color.black);
            CreatePrimitiveChild(parent, PrimitiveType.Cylinder, "Grip", new Vector3(0f, 0f, 0f), new Vector3(0.044f, 0.22f, 0.044f), Vector3.zero, hilt);
            CreatePrimitiveChild(parent, PrimitiveType.Sphere, "Pommel", new Vector3(0f, -0.24f, 0f), Vector3.one * 0.088f, Vector3.zero, guard);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "Guard", new Vector3(0f, 0.20f, 0f), new Vector3(0.38f, 0.055f, 0.072f), Vector3.zero, guard);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "BladeCore", new Vector3(0f, 0.82f, 0f), new Vector3(0.13f, 1.18f, 0.032f), Vector3.zero, blade);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "BladeFuller", new Vector3(0f, 0.80f, 0f), new Vector3(0.05f, 1.05f, 0.040f), Vector3.zero, edge);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "BladeTip", new Vector3(0f, 1.43f, 0f), new Vector3(0.095f, 0.15f, 0.028f), new Vector3(0f, 0f, 45f), edge);
            return;
        }

        // 2. Bronze Heavy Warblade (Normal)
        if (weaponId == WeaponBronzeWarblade)
        {
            Material bronze = makeMat(new Color(0.76f, 0.52f, 0.26f, 1f), 0.82f, 0.64f, Color.black);
            Material dark = makeMat(new Color(0.28f, 0.20f, 0.14f, 1f), 0.35f, 0.40f, Color.black);
            CreatePrimitiveChild(parent, PrimitiveType.Cylinder, "Grip", new Vector3(0f, 0f, 0f), new Vector3(0.048f, 0.22f, 0.048f), Vector3.zero, dark);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "Pommel", new Vector3(0f, -0.24f, 0f), new Vector3(0.10f, 0.08f, 0.08f), Vector3.zero, bronze);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "Guard", new Vector3(0f, 0.20f, 0f), new Vector3(0.42f, 0.075f, 0.08f), new Vector3(0f, 0f, 5f), dark);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "HeavyBlade", new Vector3(0.02f, 0.80f, 0f), new Vector3(0.21f, 1.16f, 0.036f), Vector3.zero, bronze);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "Spine", new Vector3(-0.08f, 0.78f, 0f), new Vector3(0.05f, 1.10f, 0.048f), Vector3.zero, dark);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "CleaverTip", new Vector3(0.01f, 1.40f, 0f), new Vector3(0.16f, 0.16f, 0.032f), new Vector3(0f, 0f, 40f), bronze);
            return;
        }

        // 3. Knight's Steel Claymore (Rare)
        if (weaponId == WeaponSteelClaymore)
        {
            Material silver = makeMat(new Color(0.86f, 0.92f, 0.98f, 1f), 0.88f, 0.82f, new Color(0.08f, 0.20f, 0.38f, 1f));
            Material gold = makeMat(new Color(0.92f, 0.74f, 0.26f, 1f), 0.88f, 0.78f, Color.black);
            Material gem = makeMat(new Color(0.26f, 0.72f, 1.00f, 1f), 0.15f, 0.95f, new Color(0.25f, 0.78f, 1.35f, 1f));
            Material grip = makeMat(new Color(0.18f, 0.22f, 0.34f, 1f), 0.25f, 0.45f, Color.black);
            CreatePrimitiveChild(parent, PrimitiveType.Cylinder, "Grip", new Vector3(0f, 0f, 0f), new Vector3(0.046f, 0.24f, 0.046f), Vector3.zero, grip);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "PommelGem", new Vector3(0f, -0.27f, 0f), new Vector3(0.085f, 0.085f, 0.085f), new Vector3(45f, 45f, 0f), gem);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "WingL", new Vector3(-0.18f, 0.24f, 0f), new Vector3(0.26f, 0.055f, 0.075f), new Vector3(0f, 0f, 20f), gold);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "WingR", new Vector3(0.18f, 0.24f, 0f), new Vector3(0.26f, 0.055f, 0.075f), new Vector3(0f, 0f, -20f), gold);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "GuardGem", new Vector3(0f, 0.21f, 0f), new Vector3(0.08f, 0.08f, 0.09f), new Vector3(0f, 0f, 45f), gem);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "Blade", new Vector3(0f, 0.88f, 0f), new Vector3(0.15f, 1.32f, 0.032f), Vector3.zero, silver);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "RuneCore", new Vector3(0f, 0.82f, 0f), new Vector3(0.04f, 0.96f, 0.042f), Vector3.zero, gem);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "Tip", new Vector3(0f, 1.56f, 0f), new Vector3(0.11f, 0.16f, 0.028f), new Vector3(0f, 0f, 45f), silver);
            return;
        }

        // 4. Minotaur Twin-Edge Greataxe (Rare/Epic)
        if (weaponId == WeaponMinotaurWaraxe)
        {
            Material shaft = makeMat(new Color(0.22f, 0.16f, 0.14f, 1f), 0.35f, 0.45f, Color.black);
            Material obsidian = makeMat(new Color(0.24f, 0.20f, 0.22f, 1f), 0.82f, 0.72f, Color.black);
            Material magmaEdge = makeMat(new Color(0.95f, 0.34f, 0.12f, 1f), 0.70f, 0.82f, new Color(0.85f, 0.22f, 0.04f, 1f));
            CreatePrimitiveChild(parent, PrimitiveType.Cylinder, "AxeShaft", new Vector3(0f, 0.56f, 0f), new Vector3(0.052f, 0.82f, 0.052f), Vector3.zero, shaft);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "AxeHub", new Vector3(0f, 1.18f, 0f), new Vector3(0.16f, 0.22f, 0.12f), Vector3.zero, obsidian);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "AxeHeadL", new Vector3(-0.24f, 1.18f, 0f), new Vector3(0.32f, 0.44f, 0.042f), new Vector3(0f, 0f, 12f), obsidian);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "AxeHeadR", new Vector3(0.24f, 1.18f, 0f), new Vector3(0.32f, 0.44f, 0.042f), new Vector3(0f, 0f, -12f), obsidian);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "AxeEdgeL", new Vector3(-0.38f, 1.18f, 0f), new Vector3(0.06f, 0.48f, 0.032f), new Vector3(0f, 0f, 12f), magmaEdge);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "AxeEdgeR", new Vector3(0.38f, 1.18f, 0f), new Vector3(0.06f, 0.48f, 0.032f), new Vector3(0f, 0f, -12f), magmaEdge);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "TopSpike", new Vector3(0f, 1.46f, 0f), new Vector3(0.09f, 0.24f, 0.04f), new Vector3(0f, 0f, 45f), magmaEdge);
            return;
        }

        // 5. Runed Crystal Greatsword (Epic)
        if (weaponId == WeaponRunedGreatsword)
        {
            Material darkSteel = makeMat(new Color(0.22f, 0.20f, 0.30f, 1f), 0.85f, 0.78f, Color.black);
            Material runeGlow = makeMat(new Color(0.76f, 0.32f, 1.00f, 1f), 0.20f, 0.95f, new Color(0.85f, 0.24f, 1.45f, 1f));
            Material silver = makeMat(new Color(0.84f, 0.82f, 0.94f, 1f), 0.88f, 0.84f, Color.black);
            CreatePrimitiveChild(parent, PrimitiveType.Cylinder, "Grip", new Vector3(0f, 0f, 0f), new Vector3(0.048f, 0.25f, 0.048f), Vector3.zero, darkSteel);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "Pommel", new Vector3(0f, -0.28f, 0f), new Vector3(0.10f, 0.10f, 0.10f), new Vector3(45f, 45f, 0f), runeGlow);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "GuardL", new Vector3(-0.22f, 0.26f, 0f), new Vector3(0.30f, 0.065f, 0.08f), new Vector3(0f, 0f, 26f), silver);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "GuardR", new Vector3(0.22f, 0.26f, 0f), new Vector3(0.30f, 0.065f, 0.08f), new Vector3(0f, 0f, -26f), silver);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "BladeL", new Vector3(-0.075f, 0.90f, 0f), new Vector3(0.07f, 1.32f, 0.034f), Vector3.zero, darkSteel);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "BladeR", new Vector3(0.075f, 0.90f, 0f), new Vector3(0.07f, 1.32f, 0.034f), Vector3.zero, darkSteel);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "ArcaneCore", new Vector3(0f, 0.88f, 0f), new Vector3(0.055f, 1.24f, 0.044f), Vector3.zero, runeGlow);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "Tip", new Vector3(0f, 1.58f, 0f), new Vector3(0.14f, 0.20f, 0.032f), new Vector3(0f, 0f, 45f), runeGlow);
            return;
        }

        // 7. Death Sovereign Scythe (Legendary Boss)
        if (weaponId == WeaponDeathScythe)
        {
            Material boneDark = makeMat(new Color(0.14f, 0.10f, 0.18f, 1f), 0.72f, 0.65f, Color.black);
            Material voidBlade = makeMat(new Color(0.68f, 0.24f, 0.98f, 1f), 0.65f, 0.92f, new Color(0.90f, 0.22f, 1.60f, 1f));
            Material gold = makeMat(new Color(0.88f, 0.72f, 0.30f, 1f), 0.88f, 0.80f, Color.black);
            CreatePrimitiveChild(parent, PrimitiveType.Cylinder, "ScythePole", new Vector3(0f, 0.62f, 0f), new Vector3(0.048f, 0.94f, 0.048f), Vector3.zero, boneDark);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "CrownCollar", new Vector3(0f, 1.48f, 0f), new Vector3(0.16f, 0.14f, 0.14f), Vector3.zero, gold);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "ScytheArmA", new Vector3(0.28f, 1.50f, 0f), new Vector3(0.56f, 0.12f, 0.036f), new Vector3(0f, 0f, -14f), boneDark);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "ScytheArmB", new Vector3(0.62f, 1.28f, 0f), new Vector3(0.46f, 0.11f, 0.034f), new Vector3(0f, 0f, -52f), voidBlade);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "ScytheEdgeA", new Vector3(0.28f, 1.44f, 0f), new Vector3(0.56f, 0.045f, 0.042f), new Vector3(0f, 0f, -14f), voidBlade);
            CreatePrimitiveChild(parent, PrimitiveType.Sphere, "SoulOrb", new Vector3(-0.08f, 1.54f, 0f), Vector3.one * 0.16f, Vector3.zero, voidBlade);
            return;
        }

        // 6. Sovereign Flame Greatsword (Legendary Boss — Default Epic/Leg Blade)
        {
            Material obsidian = makeMat(new Color(0.16f, 0.12f, 0.14f, 1f), 0.85f, 0.75f, Color.black);
            Material gold = makeMat(new Color(1.00f, 0.74f, 0.20f, 1f), 0.92f, 0.84f, new Color(0.45f, 0.22f, 0.02f, 1f));
            Material magma = makeMat(new Color(1.00f, 0.42f, 0.08f, 1f), 0.25f, 0.95f, new Color(1.75f, 0.52f, 0.06f, 1f));
            CreatePrimitiveChild(parent, PrimitiveType.Cylinder, "Grip", new Vector3(0f, 0f, 0f), new Vector3(0.050f, 0.26f, 0.050f), Vector3.zero, obsidian);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "PommelFlame", new Vector3(0f, -0.30f, 0f), new Vector3(0.11f, 0.11f, 0.11f), new Vector3(45f, 45f, 0f), magma);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "DragonWingL", new Vector3(-0.24f, 0.28f, 0f), new Vector3(0.36f, 0.075f, 0.085f), new Vector3(0f, 0f, 28f), gold);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "DragonWingR", new Vector3(0.24f, 0.28f, 0f), new Vector3(0.36f, 0.075f, 0.085f), new Vector3(0f, 0f, -28f), gold);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "BladeFrame", new Vector3(0f, 0.94f, 0f), new Vector3(0.22f, 1.38f, 0.036f), Vector3.zero, obsidian);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "MagmaCore", new Vector3(0f, 0.94f, 0f), new Vector3(0.09f, 1.32f, 0.048f), Vector3.zero, magma);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "FangL", new Vector3(-0.14f, 1.24f, 0f), new Vector3(0.10f, 0.22f, 0.034f), new Vector3(0f, 0f, 22f), gold);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "FangR", new Vector3(0.14f, 1.24f, 0f), new Vector3(0.10f, 0.22f, 0.034f), new Vector3(0f, 0f, -22f), gold);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "Tip", new Vector3(0f, 1.66f, 0f), new Vector3(0.16f, 0.22f, 0.036f), new Vector3(0f, 0f, 45f), magma);

            var halo = new GameObject("EmberOrbit");
            halo.transform.SetParent(parent, false);
            halo.transform.localPosition = new Vector3(0f, 1.05f, 0f);
            ringA = halo.transform;
            for (int i = 0; i < 4; i++)
            {
                float a = i * 90f * Mathf.Deg2Rad;
                CreatePrimitiveChild(halo.transform, PrimitiveType.Cube, $"Ember_{i}",
                    new Vector3(Mathf.Cos(a) * 0.20f, (i % 2 == 0 ? 0.14f : -0.14f), Mathf.Sin(a) * 0.20f),
                    Vector3.one * 0.036f, new Vector3(45f, i * 90f, 0f), magma);
            }
        }
    }

    private static void BuildMageWeaponGeometry(
        Transform parent,
        byte weaponId,
        Func<Color, float, float, Color, Material> makeMat,
        out Transform ringA,
        out Transform ringB)
    {
        ringA = null;
        ringB = null;

        Color shaftColor = new Color(0.36f, 0.22f, 0.13f, 1f);
        Color accentColor = new Color(0.76f, 0.58f, 0.24f, 1f);
        Color crystalColor = new Color(0.28f, 0.74f, 1.00f, 1f);
        Color crystalEmit = new Color(0.24f, 0.72f, 1.30f, 1f);
        float staffLen = 1.48f;
        bool addRingA = false;
        bool addRingB = false;
        bool isCrescent = false;
        bool isWingScepter = false;
        bool isFrostSpire = false;

        switch (weaponId)
        {
            case WeaponDruidStaff:
                shaftColor = new Color(0.26f, 0.18f, 0.10f, 1f);
                accentColor = new Color(0.26f, 0.62f, 0.32f, 1f);
                crystalColor = new Color(0.22f, 0.96f, 0.48f, 1f);
                crystalEmit = new Color(0.18f, 1.15f, 0.42f, 1f);
                staffLen = 1.50f;
                break;
            case WeaponAstralStaff:
                shaftColor = new Color(0.22f, 0.26f, 0.38f, 1f);
                accentColor = new Color(0.90f, 0.76f, 0.30f, 1f);
                crystalColor = new Color(0.32f, 0.92f, 1.00f, 1f);
                crystalEmit = new Color(0.28f, 1.25f, 1.55f, 1f);
                staffLen = 1.60f;
                addRingA = true;
                break;
            case WeaponFrostspireRod:
                shaftColor = new Color(0.56f, 0.72f, 0.86f, 1f);
                accentColor = new Color(0.84f, 0.94f, 1.00f, 1f);
                crystalColor = new Color(0.50f, 0.96f, 1.00f, 1f);
                crystalEmit = new Color(0.45f, 1.30f, 1.65f, 1f);
                staffLen = 1.58f;
                isFrostSpire = true;
                addRingA = true;
                break;
            case WeaponVoidweaverStaff:
                shaftColor = new Color(0.14f, 0.10f, 0.20f, 1f);
                accentColor = new Color(0.76f, 0.68f, 0.92f, 1f);
                crystalColor = new Color(0.72f, 0.24f, 1.00f, 1f);
                crystalEmit = new Color(0.95f, 0.22f, 1.65f, 1f);
                staffLen = 1.66f;
                isCrescent = true;
                addRingA = true;
                break;
            case WeaponSkyfireStaff:
                shaftColor = new Color(0.14f, 0.09f, 0.14f, 1f);
                accentColor = new Color(1.00f, 0.74f, 0.20f, 1f);
                crystalColor = new Color(1.00f, 0.44f, 0.10f, 1f);
                crystalEmit = new Color(1.80f, 0.56f, 0.08f, 1f);
                staffLen = 1.72f;
                addRingA = true;
                addRingB = true;
                break;
            case WeaponStarlightScepter:
                shaftColor = new Color(0.84f, 0.88f, 0.98f, 1f);
                accentColor = new Color(1.00f, 0.82f, 0.28f, 1f);
                crystalColor = new Color(0.60f, 0.94f, 1.00f, 1f);
                crystalEmit = new Color(0.75f, 1.45f, 1.85f, 1f);
                staffLen = 1.74f;
                isWingScepter = true;
                addRingA = true;
                addRingB = true;
                break;
        }

        Material shaftMat = makeMat(shaftColor, 0.30f, 0.48f, Color.black);
        Material accentMat = makeMat(accentColor, 0.85f, 0.78f, Color.black);
        Material crystalMat = makeMat(crystalColor, 0.15f, 0.95f, crystalEmit);

        // จุดจับคทาอยู่ช่วงกลางด้าม (y=0) -> ด้ามล่างลงใกล้พื้น, หัวคริสตัลพุ่งขึ้นเหนือไหล่ขวา
        float shaftCenterY = 0.08f;
        CreatePrimitiveChild(parent, PrimitiveType.Cylinder, "Shaft",
            new Vector3(0f, shaftCenterY, 0f), new Vector3(0.042f, staffLen * 0.5f, 0.042f), Vector3.zero, shaftMat);
        CreatePrimitiveChild(parent, PrimitiveType.Cylinder, "GripWrap",
            new Vector3(0f, 0f, 0f), new Vector3(0.054f, 0.14f, 0.054f), Vector3.zero, accentMat);

        float headY = shaftCenterY + staffLen * 0.5f;
        CreatePrimitiveChild(parent, PrimitiveType.Cylinder, "Collar",
            new Vector3(0f, headY - 0.04f, 0f), new Vector3(0.088f, 0.045f, 0.088f), Vector3.zero, accentMat);

        if (isCrescent)
        {
            // พระจันทร์เสี้ยว Voidweaver
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "CrescentLow",
                new Vector3(0.06f, headY + 0.06f, 0f), new Vector3(0.24f, 0.055f, 0.045f), new Vector3(0f, 0f, 22f), accentMat);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "CrescentMid",
                new Vector3(0.15f, headY + 0.20f, 0f), new Vector3(0.055f, 0.26f, 0.045f), new Vector3(0f, 0f, 8f), accentMat);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "CrescentTop",
                new Vector3(0.06f, headY + 0.33f, 0f), new Vector3(0.24f, 0.055f, 0.045f), new Vector3(0f, 0f, -24f), accentMat);
            CreatePrimitiveChild(parent, PrimitiveType.Sphere, "EclipseOrb",
                new Vector3(-0.02f, headY + 0.19f, 0f), Vector3.one * 0.16f, Vector3.zero, crystalMat);
        }
        else if (isWingScepter)
        {
            // ปีกนางฟ้า Starlight Scepter
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "WingL1", new Vector3(-0.18f, headY + 0.14f, 0f), new Vector3(0.26f, 0.06f, 0.03f), new Vector3(0f, 0f, 34f), accentMat);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "WingR1", new Vector3(0.18f, headY + 0.14f, 0f), new Vector3(0.26f, 0.06f, 0.03f), new Vector3(0f, 0f, -34f), accentMat);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "WingL2", new Vector3(-0.14f, headY + 0.24f, 0f), new Vector3(0.20f, 0.045f, 0.028f), new Vector3(0f, 0f, 52f), accentMat);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "WingR2", new Vector3(0.14f, headY + 0.24f, 0f), new Vector3(0.20f, 0.045f, 0.028f), new Vector3(0f, 0f, -52f), accentMat);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "StarCore", new Vector3(0f, headY + 0.19f, 0f), new Vector3(0.13f, 0.22f, 0.13f), new Vector3(45f, 45f, 0f), crystalMat);
        }
        else if (isFrostSpire)
        {
            // หอกน้ำแข็งคู่ Frostspire
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "IceBladeL", new Vector3(-0.09f, headY + 0.18f, 0f), new Vector3(0.04f, 0.34f, 0.03f), new Vector3(0f, 0f, 14f), crystalMat);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "IceBladeR", new Vector3(0.09f, headY + 0.18f, 0f), new Vector3(0.04f, 0.34f, 0.03f), new Vector3(0f, 0f, -14f), crystalMat);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "IceDiamond", new Vector3(0f, headY + 0.20f, 0f), new Vector3(0.12f, 0.20f, 0.12f), new Vector3(45f, 45f, 0f), crystalMat);
        }
        else
        {
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "ProngL",
                new Vector3(-0.09f, headY + 0.10f, 0f), new Vector3(0.028f, 0.22f, 0.028f), new Vector3(0f, 0f, 18f), accentMat);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "ProngR",
                new Vector3(0.09f, headY + 0.10f, 0f), new Vector3(0.028f, 0.22f, 0.028f), new Vector3(0f, 0f, -18f), accentMat);
            CreatePrimitiveChild(parent, PrimitiveType.Cube, "CrystalCore",
                new Vector3(0f, headY + 0.17f, 0f), new Vector3(0.12f, 0.18f, 0.12f), new Vector3(45f, 45f, 0f), crystalMat);
        }

        if (addRingA)
        {
            var ringGo = new GameObject("ArcaneHaloA");
            ringGo.transform.SetParent(parent, false);
            ringGo.transform.localPosition = new Vector3(0f, headY + 0.18f, 0f);
            ringA = ringGo.transform;
            for (int i = 0; i < 4; i++)
            {
                float ang = i * 90f * Mathf.Deg2Rad;
                CreatePrimitiveChild(ringGo.transform, PrimitiveType.Cube, $"OrbShardA_{i}",
                    new Vector3(Mathf.Cos(ang) * 0.19f, 0f, Mathf.Sin(ang) * 0.19f),
                    new Vector3(0.038f, 0.038f, 0.038f), new Vector3(45f, i * 90f, 0f), accentMat);
            }
        }
        if (addRingB)
        {
            var ringGo = new GameObject("ArcaneHaloB");
            ringGo.transform.SetParent(parent, false);
            ringGo.transform.localPosition = new Vector3(0f, headY + 0.18f, 0f);
            ringB = ringGo.transform;
            for (int i = 0; i < 4; i++)
            {
                float ang = (i * 90f + 45f) * Mathf.Deg2Rad;
                CreatePrimitiveChild(ringGo.transform, PrimitiveType.Cube, $"OrbShardB_{i}",
                    new Vector3(Mathf.Cos(ang) * 0.26f, 0.04f, Mathf.Sin(ang) * 0.26f),
                    new Vector3(0.036f, 0.036f, 0.036f), new Vector3(30f, i * 90f, 45f), crystalMat);
            }
        }
    }

    private void BuildForearmShield(byte shieldId)
    {
        Transform mount = _leftForearmBone != null ? _leftForearmBone : _modularRoot.transform;
        _shieldObj = new GameObject("ModularShield_LeftArm");
        _shieldObj.transform.SetParent(mount, false);
        // forearm_l: +Y ตามแนวแขนลงข้อมือ, -X ด้านนอกแขนซ้าย -> หมุน Y=-90° ให้หน้าโล่หันออกด้านนอกและแนวตั้งขนานแขนซ้ายเป๊ะๆ
        _shieldObj.transform.localPosition = new Vector3(-0.085f, 0.14f, 0.00f);
        _shieldObj.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);

        Color bodyColor = new Color(0.42f, 0.28f, 0.16f, 1f);
        Color rimColor = new Color(0.58f, 0.60f, 0.64f, 1f);
        Color crestEmit = Color.black;
        Vector3 bodyScale = new Vector3(0.36f, 0.36f, 0.04f);
        bool isRound = false;

        switch (shieldId)
        {
            case ShieldWoodenBuckler:
                isRound = true;
                bodyColor = new Color(0.46f, 0.30f, 0.16f, 1f);
                rimColor = new Color(0.55f, 0.56f, 0.60f, 1f);
                bodyScale = new Vector3(0.36f, 0.032f, 0.36f);
                break;
            case ShieldGuardianKite:
                bodyColor = new Color(0.28f, 0.38f, 0.58f, 1f);
                rimColor = new Color(0.80f, 0.84f, 0.90f, 1f);
                bodyScale = new Vector3(0.36f, 0.52f, 0.04f);
                break;
            case ShieldAegisTower:
                bodyColor = new Color(0.68f, 0.72f, 0.80f, 1f);
                rimColor = new Color(0.95f, 0.76f, 0.28f, 1f);
                crestEmit = new Color(0.30f, 0.22f, 0.05f, 1f);
                bodyScale = new Vector3(0.40f, 0.60f, 0.048f);
                break;
            case ShieldDragonscale:
                bodyColor = new Color(0.58f, 0.14f, 0.12f, 1f);
                rimColor = new Color(0.98f, 0.76f, 0.24f, 1f);
                crestEmit = new Color(0.85f, 0.28f, 0.05f, 1f);
                bodyScale = new Vector3(0.42f, 0.64f, 0.052f);
                break;
            case ShieldSoulEaterAegis:
                bodyColor = new Color(0.16f, 0.10f, 0.24f, 1f);
                rimColor = new Color(0.72f, 0.42f, 0.98f, 1f);
                crestEmit = new Color(0.68f, 0.18f, 1.20f, 1f);
                bodyScale = new Vector3(0.44f, 0.66f, 0.052f);
                break;
        }

        Material bodyMat = CreateUrpLitMat(bodyColor, isRound ? 0.15f : 0.72f, 0.55f, Color.black);
        Material rimMat = CreateUrpLitMat(rimColor, 0.85f, 0.75f, crestEmit);

        if (isRound)
        {
            CreatePrimitiveChild(_shieldObj.transform, PrimitiveType.Cylinder, "BucklerDisk",
                Vector3.zero, bodyScale, new Vector3(90f, 0f, 0f), bodyMat);
            CreatePrimitiveChild(_shieldObj.transform, PrimitiveType.Sphere, "BucklerBoss",
                new Vector3(0f, 0f, 0.03f), new Vector3(0.13f, 0.13f, 0.06f), Vector3.zero, rimMat);
        }
        else
        {
            CreatePrimitiveChild(_shieldObj.transform, PrimitiveType.Cube, "ShieldPlate",
                Vector3.zero, bodyScale, Vector3.zero, bodyMat);
            CreatePrimitiveChild(_shieldObj.transform, PrimitiveType.Cube, "ShieldBorder",
                new Vector3(0f, 0f, -0.008f), new Vector3(bodyScale.x + 0.045f, bodyScale.y + 0.045f, 0.03f), Vector3.zero, rimMat);
            CreatePrimitiveChild(_shieldObj.transform, PrimitiveType.Cube, "ShieldCrest",
                new Vector3(0f, 0.04f, 0.028f), new Vector3(0.12f, 0.12f, 0.026f), new Vector3(0f, 0f, 45f), rimMat);
        }
    }

    private void BuildFloatingArcaneOffhand(byte shieldId)
    {
        // ผูกกับกระดูกอก (_backChestBone) เพื่อให้ตำราเวทย์/ลูกแก้วลอยหมุนสง่างามข้างไหล่ซ้าย ไม่จมเข้าไปในขาหรือมือ!
        Transform anchor = _backChestBone != null ? _backChestBone : _modularRoot.transform;
        _offhandOrbRoot = new GameObject("ModularArcaneOffhand");
        _offhandOrbRoot.transform.SetParent(anchor, false);
        _offhandOrbRoot.transform.localPosition = new Vector3(-0.46f, 0.28f, 0.22f);
        _offhandOrbRoot.transform.localRotation = Quaternion.identity;

        var spinGo = new GameObject("SpinPivot");
        spinGo.transform.SetParent(_offhandOrbRoot.transform, false);
        _offhandSpinTarget = spinGo.transform;

        if (shieldId == OffhandFrostOrb)
        {
            Material orbMat = CreateUrpLitMat(new Color(0.40f, 0.92f, 1.00f, 1f), 0.1f, 0.95f, new Color(0.28f, 0.95f, 1.35f, 1f));
            Material ringMat = CreateUrpLitMat(new Color(0.84f, 0.94f, 1.00f, 1f), 0.85f, 0.8f, Color.black);
            CreatePrimitiveChild(spinGo.transform, PrimitiveType.Sphere, "FrostOrb", Vector3.zero, Vector3.one * 0.17f, Vector3.zero, orbMat);
            CreatePrimitiveChild(spinGo.transform, PrimitiveType.Cylinder, "OrbitBand", Vector3.zero, new Vector3(0.26f, 0.012f, 0.26f), new Vector3(22f, 0f, 18f), ringMat);
        }
        else
        {
            bool isCodex = shieldId == OffhandSoulEaterCodex;
            Material coverMat = CreateUrpLitMat(
                isCodex ? new Color(0.18f, 0.08f, 0.28f, 1f) : new Color(0.46f, 0.14f, 0.12f, 1f),
                0.30f, 0.50f, Color.black);
            Material goldMat = CreateUrpLitMat(
                isCodex ? new Color(0.76f, 0.42f, 1.00f, 1f) : new Color(0.95f, 0.76f, 0.26f, 1f),
                0.85f, 0.80f,
                isCodex ? new Color(0.55f, 0.14f, 1.05f, 1f) : new Color(0.40f, 0.28f, 0.05f, 1f));
            Material pagesMat = CreateUrpLitMat(new Color(0.94f, 0.89f, 0.76f, 1f), 0.05f, 0.25f, Color.black);

            // สมุดเวทย์ Grimoire / Codex ลอยหมุนข้างไหล่ซ้าย
            CreatePrimitiveChild(spinGo.transform, PrimitiveType.Cube, "BookCover", Vector3.zero, new Vector3(0.20f, 0.26f, 0.055f), Vector3.zero, coverMat);
            CreatePrimitiveChild(spinGo.transform, PrimitiveType.Cube, "BookPages", new Vector3(0.01f, 0f, 0f), new Vector3(0.18f, 0.23f, 0.044f), Vector3.zero, pagesMat);
            CreatePrimitiveChild(spinGo.transform, PrimitiveType.Cube, "BookSigil", new Vector3(0f, 0f, 0.032f), new Vector3(0.085f, 0.085f, 0.012f), new Vector3(0f, 0f, 45f), goldMat);
        }
    }

    private void ApplyTintAndScaleToWeapon(GameObject weaponRoot, float scaleMul, Color tint, Color emission)
    {
        if (weaponRoot == null) return;
        weaponRoot.transform.localScale = Vector3.one * scaleMul;

        var renderers = weaponRoot.GetComponentsInChildren<MeshRenderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            var r = renderers[i];
            if (r == null) continue;
            var mats = r.materials; // สร้าง instance เฉพาะตัวละครนี้เพื่อไม่ให้ทับเพื่อน
            for (int m = 0; m < mats.Length; m++)
            {
                var mat = mats[m];
                if (mat == null) continue;
                _runtimeMaterials.Add(mat);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
                else if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);

                if (emission.maxColorComponent > 0.01f)
                {
                    mat.EnableKeyword("_EMISSION");
                    if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", emission);
                }
                else
                {
                    if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", Color.black);
                }
            }
        }
    }

    private Material CreateUrpLitMat(Color baseColor, float metallic, float smoothness, Color emission)
    {
        Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var mat = new Material(s);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
        else if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (emission.maxColorComponent > 0.01f)
        {
            mat.EnableKeyword("_EMISSION");
            if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", emission);
        }
        _runtimeMaterials.Add(mat);
        return mat;
    }

    private static GameObject CreatePrimitiveChild(Transform parent, PrimitiveType type, string name,
        Vector3 localPos, Vector3 localScale, Vector3 localEuler, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        var col = go.GetComponent<Collider>();
        if (col != null) Destroy(col);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.Euler(localEuler);
        go.transform.localScale = localScale;
        var mr = go.GetComponent<MeshRenderer>();
        if (mr != null && mat != null)
        {
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.On;
        }
        return go;
    }

    // ------------------------------------------------------------------ LEGACY VISUAL HIDE & REBIND

    private Animator FindOriginalAnimator()
    {
        var anims = GetComponentsInChildren<Animator>(true);
        for (int i = 0; i < anims.Length; i++)
        {
            if (anims[i] != null && anims[i].runtimeAnimatorController != null)
                return anims[i];
        }
        return anims.Length > 0 ? anims[0] : null;
    }

    private void HideLegacyVisuals(Animator oldAnimator)
    {
        // ปิดสคริปต์ฟิสิกส์ผม/หมวกของโมเดลเก่า
        var sec = GetComponentInChildren<GreekSecondaryMotion>(true);
        if (sec != null) sec.enabled = false;
        var hat = GetComponentInChildren<HatBonePhysics>(true);
        if (hat != null) hat.enabled = false;
        var oldIk = GetComponentInChildren<GreatSwordLeftHandIK>(true);
        if (oldIk != null) oldIk.enabled = false;

        // ซ่อน MeshRenderer / SkinnedMeshRenderer ของตัวละครเก่าทั้งหมด (เว้น TextMeshPro/ป้ายชื่อ, BlockShieldVFX และ VFX!)
        var renderers = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            var r = renderers[i];
            if (r == null) continue;
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
            if (r.GetComponent<TMPro.TMP_Text>() != null || r.GetComponentInParent<Canvas>() != null) continue;
            if (IsProtectedVfxTransform(r.transform)) continue;

            if (r is SkinnedMeshRenderer || r is MeshRenderer)
            {
                r.enabled = false;
            }
        }
    }

    private bool IsProtectedVfxTransform(Transform t)
    {
        Transform cur = t;
        while (cur != null && cur != transform)
        {
            string n = cur.name;
            if (n.IndexOf("WeaponHitbox", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("BlockShieldVFX", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("ShieldDome", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("ShieldRing", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("VFX", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Aura", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
            cur = cur.parent;
        }
        return false;
    }

    private void RebindGameplayDrivers(bool isMage)
    {
        var animDriver = GetComponent<PlayerAnimationDriver>();
        if (animDriver != null && _modularAnimator != null)
        {
            animDriver.BindModularVisual(_modularAnimator, _weaponHandObj, _weaponBackObj);
        }

        var combat = GetComponent<PlayerCombat>();
        if (combat != null && _modularAnimator != null)
            combat.BindModularAnimator(_modularAnimator);

        var capsule = GetComponent<PlayerCapsule>();
        if (capsule != null && _modularAnimator != null)
            capsule.BindModularAnimator(_modularAnimator);

        // ย้าย WeaponHitbox + BladeBase / BladeTip มาเกาะที่ดาบใหญ่ในมือใหม่ (ยาว 1.52m ตามแกน +Y) เพื่อให้ระยะฟันตรงกับแอนิเมชันเป๊ะๆ
        if (!isMage && _weaponHandObj != null)
        {
            var wh = FindChildByName(transform, "WeaponHitbox");
            if (wh != null)
            {
                wh.transform.SetParent(_weaponHandObj.transform, false);
                wh.transform.localPosition = Vector3.zero;
                wh.transform.localRotation = Quaternion.identity;
                wh.transform.localScale = Vector3.one;
                var box = wh.GetComponent<BoxCollider>();
                if (box != null)
                {
                    box.center = new Vector3(0f, 0.82f, 0f);
                    box.size = new Vector3(0.42f, 1.48f, 0.42f);
                }
            }

            var baseGo = new GameObject("ModularBladeBase");
            baseGo.transform.SetParent(_weaponHandObj.transform, false);
            baseGo.transform.localPosition = new Vector3(0f, 0.16f, 0f);

            var tipGo = new GameObject("ModularBladeTip");
            tipGo.transform.SetParent(_weaponHandObj.transform, false);
            tipGo.transform.localPosition = new Vector3(0f, 1.52f, 0f);

            var sweep = GetComponent<BladeSweepDetector>();
            if (sweep != null)
                sweep.BindBladeTransforms(_weaponHandObj.transform, baseGo.transform, tipGo.transform);
        }
    }

    private static GameObject FindChildByName(Transform root, string exactName)
    {
        if (root == null) return null;
        var all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i].name == exactName) return all[i].gameObject;
        }
        return null;
    }
}

/// <summary>
/// ตัวส่งต่อ AnimationEvent จาก Animator บน ModularVisualRoot ขึ้นไปยัง PlayerSkillController และ PlayerCombat บนตัวละครหลัก
/// แก้ Error "AnimationEvent '...' has no receiver!" และทำให้ VFX / Dash / HitWindow ของสกิลตรงเฟรมอนิเมชัน 100%
/// </summary>
[DisallowMultipleComponent]
public sealed class ModularAnimEventRelay : MonoBehaviour
{
    private PlayerSkillController _skillController;
    private PlayerCombat _combat;

    public void Bind(PlayerSkillController skillController, PlayerCombat combat)
    {
        _skillController = skillController;
        _combat = combat;
    }

    private void EnsureResolved()
    {
        if (_skillController == null) _skillController = GetComponentInParent<PlayerSkillController>();
        if (_combat == null) _combat = GetComponentInParent<PlayerCombat>();
    }

    public void AnimEvent_SkillHit(int hitIndex)
    {
        EnsureResolved();
        _skillController?.AnimEvent_SkillHit(hitIndex);
    }

    public void AnimEvent_SkillDashStart(int slotCode)
    {
        EnsureResolved();
        _skillController?.AnimEvent_SkillDashStart(slotCode);
    }

    public void AnimEvent_SkillDashEnd(int slotCode)
    {
        EnsureResolved();
        _skillController?.AnimEvent_SkillDashEnd(slotCode);
    }

    public void AnimEvent_SkillRecover(int slotCode)
    {
        EnsureResolved();
        _skillController?.AnimEvent_SkillRecover(slotCode);
    }

    public void AnimEvent_OpenHitWindow()
    {
        EnsureResolved();
        _combat?.AnimEvent_OpenHitWindow();
    }

    public void AnimEvent_CloseHitWindow()
    {
        EnsureResolved();
        _combat?.AnimEvent_CloseHitWindow();
    }
}
