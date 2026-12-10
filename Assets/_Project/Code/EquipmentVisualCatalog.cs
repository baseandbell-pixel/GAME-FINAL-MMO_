using UnityEngine;

/// <summary>
/// ศูนย์รวม Asset โมเดลตัวละครเปล่า Quaternius, ชิ้นส่วนชุดเกราะ Modular, ทรงผม, อาวุธ/โล่, Material URP และ AnimatorOverrideController (DoubleL)
/// โหลดผ่าน Resources.Load&lt;EquipmentVisualCatalog&gt;("EquipmentVisualCatalog") เพื่อให้ใช้ได้ทั้งในฉากเกมจริงและหน้า Lobby 3D
/// </summary>
[CreateAssetMenu(fileName = "EquipmentVisualCatalog", menuName = "Kingdom of the Titans/Equipment Visual Catalog")]
public sealed class EquipmentVisualCatalog : ScriptableObject
{
    public const string ResourcesPath = "EquipmentVisualCatalog";
    public const int CurrentCatalogVersion = 12;

    [HideInInspector] public int catalogVersion = 0;

    private static EquipmentVisualCatalog _cached;
    public static EquipmentVisualCatalog Instance
    {
        get
        {
            if (_cached == null)
                _cached = Resources.Load<EquipmentVisualCatalog>(ResourcesPath);
            return _cached;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticCache()
    {
        _cached = null;
    }

    [Header("Animator Override (DoubleL Sword & Shield)")]
    public RuntimeAnimatorController doubleLAnimatorOverride;

    [Header("Base Characters & Hairstyles (Quaternius)")]
    public GameObject femaleBasePrefab;
    public Avatar femaleAvatar;
    public Mesh femaleFullBodyMesh;
    public Mesh femaleHeadOnlyMesh;
    public Mesh femaleHeadAndLegsMesh;
    public Mesh femaleHeadAndTorsoMesh;
    public string[] femaleBodyBoneNames;
    public GameObject maleBasePrefab;
    public Avatar maleAvatar;
    public Mesh maleFullBodyMesh;
    public Mesh maleHeadOnlyMesh;
    public Mesh maleHeadAndLegsMesh;
    public Mesh maleHeadAndTorsoMesh;
    public string[] maleBodyBoneNames;
    public GameObject femaleDefaultHairPrefab;
    public GameObject femaleEyebrowsPrefab;
    public GameObject femaleBunsHairPrefab;
    public GameObject maleDefaultHairPrefab;
    public GameObject maleEyebrowsPrefab;
    public GameObject[] hairStylePrefabs;
    public GameObject hairBeardPrefab;

    [Header("Auto-Calibrated DoubleL -> Quaternius Socket Offsets")]
    public bool hasCalibratedSockets;
    public Vector3 swordHandLocalPos = new Vector3(0.03f, 0.08f, 0.01f);
    public Vector3 swordHandLocalEuler = new Vector3(0f, 0f, 0f);
    public Vector3 shieldHandLocalPos = new Vector3(0f, 0.05f, 0.04f);
    public Vector3 shieldHandLocalEuler = new Vector3(0f, 0f, 0f);
    public bool shieldAttachToLeftHand;
    public bool hasCalibratedBackSockets;
    public Vector3 swordBackLocalPos = new Vector3(0.10f, 0.14f, -0.18f);
    public Vector3 swordBackLocalEuler = new Vector3(0f, 0f, -35f);
    public Vector3 backFashionLocalPos = new Vector3(0f, 0.14f, -0.15f);
    public Vector3 backFashionLocalEuler = Vector3.zero;

    [Header("Auto-Calibrated DoubleL -> Male Quaternius Socket Offsets")]
    public bool maleHasCalibratedSockets;
    public Vector3 maleSwordHandLocalPos = new Vector3(0.03f, 0.08f, 0.01f);
    public Vector3 maleSwordHandLocalEuler = Vector3.zero;
    public Vector3 maleShieldHandLocalPos = new Vector3(0f, 0.05f, 0.04f);
    public Vector3 maleShieldHandLocalEuler = Vector3.zero;
    public bool maleShieldAttachToLeftHand;
    public bool maleHasCalibratedBackSockets;
    public Vector3 maleSwordBackLocalPos = new Vector3(0.10f, 0.14f, -0.18f);
    public Vector3 maleSwordBackLocalEuler = new Vector3(0f, 0f, -35f);
    public Vector3 maleBackFashionLocalPos = new Vector3(0f, 0.14f, -0.15f);
    public Vector3 maleBackFashionLocalEuler = Vector3.zero;

    [Header("Auto-Calibrated Alternate Weapon / Shield Mesh Alignment")]
    public Vector3 bronzeSwordOffsetPos = Vector3.zero;
    public Vector3 bronzeSwordOffsetEuler = Vector3.zero;
    public float bronzeSwordNormScale = 1.0f;
    public Vector3 greatSwordOffsetPos = Vector3.zero;
    public Vector3 greatSwordOffsetEuler = Vector3.zero;
    public float greatSwordNormScale = 1.0f;
    public Vector3 woodenShieldOffsetPos = Vector3.zero;
    public Vector3 woodenShieldOffsetEuler = Vector3.zero;
    public float woodenShieldNormScale = 1.0f;

    [Header("Modular Outfit Parts - Female Peasant (Normal / Rare)")]
    public GameObject femalePeasantBody;
    public GameObject femalePeasantArms;
    public GameObject femalePeasantLegs;
    public GameObject femalePeasantFeet;

    [Header("Modular Outfit Parts - Female Ranger (Epic / Legendary / Mythic / Mystic)")]
    public GameObject femaleRangerBody;
    public GameObject femaleRangerArms;
    public GameObject femaleRangerLegs;
    public GameObject femaleRangerFeet;
    public GameObject femaleRangerPauldrons;
    public GameObject femaleRangerHood;

    [Header("Modular Outfit Parts - Male Peasant & Ranger (Future Male Support)")]
    public GameObject malePeasantBody;
    public GameObject malePeasantArms;
    public GameObject malePeasantLegs;
    public GameObject malePeasantFeet;
    public GameObject maleRangerBody;
    public GameObject maleRangerArms;
    public GameObject maleRangerLegs;
    public GameObject maleRangerFeet;
    public GameObject maleRangerPauldrons;
    public GameObject maleRangerHood;

    [Header("3D Weapons & Shields")]
    public GameObject swordBronzePrefab;
    public GameObject axeBronzePrefab;
    public GameObject swordKnightPrefab;
    public GameObject greatSwordTitanPrefab;
    public GameObject shieldWoodenPrefab;
    public GameObject shieldKnightPrefab;

    [Header("3D Fashion Accessories (Capes, Mystic Halos & Wings)")]
    public Mesh royalCapeMesh;
    public Mesh mysticHaloMesh;
    public Mesh mysticWingsMesh;
    public Material capeMatLegendary;
    public Material capeMatMythic;
    public Material capeMatMysticLight;
    public Material capeMatMysticDark;
    public Material mysticEnergyLightMat;
    public Material mysticEnergyDarkMat;

    [Header("AAA Weapon & Armor Aura VFX Assets (yeen VFX + Custom Blade Shell Shader)")]
    public Shader weaponBladeAuraShader;
    public Texture2D vfxMistTex;
    public Texture2D vfxSparkTex;
    public Texture2D vfxFlareTex;
    public Texture2D vfxStreakTex;
    public Texture2D vfxTrailTex;
    public Texture2D vfxSlipstreamTex;

    [Header("Magic Effects FREE (Hovl Studio URP-Upgraded Prefabs)")]
    public GameObject hovlStarAuraPrefab;
    public GameObject hovlLightningAuraPrefab;
    public GameObject hovlBuffAuraPrefab;
    public GameObject hovlPlexusAuraPrefab;
    public GameObject hovlSmokeVortexPrefab;
    public GameObject hovlMagicCircleLightPrefab;
    public GameObject hovlMagicCircleDarkPrefab;
    public GameObject hovlAoeSlashOrangePrefab;
    public GameObject hovlChargeSlashPurplePrefab;
    public GameObject hovlChargeSlashRedPrefab;
    public GameObject hovlMagicShieldYellowPrefab;
    public GameObject hovlMagicShieldPinkPrefab;
    public GameObject hovlGroundAoeExplosionPrefab;
    public GameObject hovlRedEnergyExplosionPrefab;
    public GameObject hovlSmokeAoeExplosionPrefab;
    public GameObject hovlHolyHitPrefab;
    public GameObject hovlElectroHitPrefab;

    [Header("URP Lit Materials - Base Character & Hair")]
    public Material femaleSkinMaterial;
    public Material femaleSkinDarkMaterial;
    public Material maleSkinMaterial;
    public Material maleSkinDarkMaterial;
    public Material eyeMaterial;
    public Material[] eyeColorMaterials;
    public Material hairMaterial;

    [Header("URP Lit Materials - Outfit Tiers")]
    public Material peasantMatNormal;
    public Material peasantMatRare;
    public Material rangerMatEpic;
    public Material rangerMatLegendary;
    public Material rangerMatMythic;
    public Material rangerMatMysticLight;
    public Material rangerMatMysticDark;

    [Header("URP Lit Materials - Weapons & Shields (Real Assets, Zero Pink)")]
    public Material weaponTrimMetalMaterial;
    public Material weaponTrimPropsMaterial;
    public Material weaponMatNormal;
    public Material weaponMatRare;
    public Material weaponMatEpic;
    public Material weaponMatLegendary;
    public Material weaponMatMythic;
    public Material weaponMatMysticLight;
    public Material weaponMatMysticDark;

    public Material ResolveOutfitMaterial(ItemData item)
    {
        if (item == null) return peasantMatNormal;
        if (item.tier == ItemTier.Mystic)
            return ItemData.IsMysticLightItem(item) ? rangerMatMysticLight : rangerMatMysticDark;

        return item.tier switch
        {
            ItemTier.Normal => peasantMatNormal,
            ItemTier.Rare => peasantMatRare != null ? peasantMatRare : peasantMatNormal,
            ItemTier.Epic => rangerMatEpic != null ? rangerMatEpic : peasantMatNormal,
            ItemTier.Legendary => rangerMatLegendary != null ? rangerMatLegendary : rangerMatEpic,
            ItemTier.Mythic => rangerMatMythic != null ? rangerMatMythic : rangerMatLegendary,
            _ => peasantMatNormal
        };
    }

    public Material ResolveWeaponMaterial(ItemData item)
    {
        if (item == null) return weaponMatNormal != null ? weaponMatNormal : weaponTrimMetalMaterial;
        if (item.tier == ItemTier.Mystic)
            return ItemData.IsMysticLightItem(item)
                ? (weaponMatMysticLight != null ? weaponMatMysticLight : weaponMatLegendary)
                : (weaponMatMysticDark != null ? weaponMatMysticDark : weaponMatEpic);

        return item.tier switch
        {
            ItemTier.Normal => weaponMatNormal != null ? weaponMatNormal : weaponTrimMetalMaterial,
            ItemTier.Rare => weaponMatRare != null ? weaponMatRare : weaponMatNormal,
            ItemTier.Epic => weaponMatEpic != null ? weaponMatEpic : weaponMatNormal,
            ItemTier.Legendary => weaponMatLegendary != null ? weaponMatLegendary : weaponMatEpic,
            ItemTier.Mythic => weaponMatMythic != null ? weaponMatMythic : weaponMatLegendary,
            _ => weaponMatNormal != null ? weaponMatNormal : weaponTrimMetalMaterial
        };
    }

    public GameObject ResolveWeaponPrefab(ItemData weapon)
    {
        // ใช้โมเดลดาบอัศวิน SM_Wep_Sword_03 (ทรงดาบทอง/ม่วงที่คมสวยและจับเข้ามือ DoubleL เป๊ะที่สุด) ครบทุกเทียร์ แยกสีโลหะ/ขนาด/ออร่าตามระดับ!
        return swordKnightPrefab != null ? swordKnightPrefab : swordBronzePrefab;
    }

    public GameObject ResolveShieldPrefab(ItemData shield)
    {
        if (shield == null) return null;
        return shieldKnightPrefab != null ? shieldKnightPrefab : shieldWoodenPrefab;
    }

    public Material ResolveCapeMaterial(ItemData armor)
    {
        if (armor == null || armor.tier < ItemTier.Legendary) return null;
        if (armor.tier == ItemTier.Mystic)
            return ItemData.IsMysticLightItem(armor) ? capeMatMysticLight : capeMatMysticDark;
        return armor.tier == ItemTier.Mythic ? capeMatMythic : capeMatLegendary;
    }
}
