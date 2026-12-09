using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ระบบธีมสมุดบันทึกนักผจญภัย (Illuminated Grimoire Studio UI Kit — ครบชุด 1–4):
///   - โหลดภาพ PNG โปร่งใสจาก Resources/UI/Grimoire/ ด้วย Texture2D + Sprite.Create (ทำงานทันทีทั้ง Editor และ Standalone .exe)
///   - รองรับปุ่มเปล่า 4 สถานะแท้ (SpriteSwap: Normal / Hover Gold Glow / Pressed Dark / Disabled Grey)
///   - รวมกรอบตัวละครแนวตั้ง, กรอบ Avatar วงกลม+เพชรเลเวล, กล่องบทสนทนา NPC, เข็มทิศโบราณ, ช่องสวมใส่เงา, ปุ่มกรองกระเป๋า และหมุดแผนที่
///   - ปราศจากตัวดำเนินการ ?? บน UnityEngine.Object และล้างแคชอัตโนมัติเมื่อ Domain Reload ปิด
/// </summary>
public static class GrimoireTheme
{
    private const string ResourceRoot = "UI/Grimoire/";

    // พาเลตต์สีสมุดพาร์ชเมนต์อบอุ่น + ปกหนัง + หมึกน้ำตาลเข้ม
    public static readonly Color DeskScrim = new Color(0.03f, 0.025f, 0.022f, 0.78f);
    public static readonly Color LeatherDark = new Color(0.14f, 0.095f, 0.068f, 1.00f);
    public static readonly Color LeatherMid = new Color(0.24f, 0.165f, 0.115f, 1.00f);
    public static readonly Color BrassGold = new Color(0.78f, 0.62f, 0.30f, 1.00f);
    public static readonly Color BrassGoldBright = new Color(0.95f, 0.80f, 0.44f, 1.00f);
    public static readonly Color BrassGoldDark = new Color(0.46f, 0.34f, 0.16f, 1.00f);

    public static readonly Color ParchmentLight = new Color(0.93f, 0.87f, 0.74f, 1.00f);
    public static readonly Color ParchmentMid = new Color(0.87f, 0.78f, 0.60f, 1.00f);
    public static readonly Color ParchmentInset = new Color(0.82f, 0.72f, 0.54f, 0.86f);
    public static readonly Color ParchmentSlotEmpty = new Color(0.76f, 0.65f, 0.47f, 0.82f);
    public static readonly Color ParchmentSlotFilled = new Color(0.83f, 0.73f, 0.55f, 0.96f);
    public static readonly Color ParchmentSlotSelected = new Color(0.94f, 0.85f, 0.64f, 1.00f);

    public static readonly Color InkPrimary = new Color(0.11f, 0.07f, 0.04f, 1.00f);
    public static readonly Color InkSecondary = new Color(0.19f, 0.13f, 0.08f, 1.00f);
    public static readonly Color InkMuted = new Color(0.29f, 0.21f, 0.14f, 1.00f);
    public static readonly Color InkCrimson = new Color(0.56f, 0.12f, 0.11f, 1.00f);
    public static readonly Color InkGoldAccent = new Color(0.54f, 0.35f, 0.08f, 1.00f);
    public static readonly Color InkEmerald = new Color(0.11f, 0.44f, 0.30f, 1.00f);

    public static readonly Color RibbonRedTint = new Color(0.98f, 0.92f, 0.90f, 1.00f);
    public static readonly Color RibbonIdleTint = new Color(0.78f, 0.78f, 0.76f, 0.94f);
    public static readonly Color WaxSealText = new Color(0.98f, 0.94f, 0.84f, 1.00f);

    public static readonly Color BarTrackBrown = new Color(0.30f, 0.22f, 0.15f, 0.92f);
    public static readonly Color HpBarInk = new Color(0.66f, 0.16f, 0.14f, 1.00f);
    public static readonly Color StaBarInk = new Color(0.74f, 0.49f, 0.14f, 1.00f);
    public static readonly Color ExpBarInk = new Color(0.50f, 0.34f, 0.16f, 1.00f);

    private static readonly Dictionary<string, Sprite> _spriteCache = new Dictionary<string, Sprite>(64);
    private static Sprite _spineShadowSprite;
    private static Sprite _pageEdgeSprite;
    private static Sprite _parchmentDividerSprite;
    private static Sprite _parchmentInsetSprite;
    private static Sprite _circleMaskSprite;
    private static Sprite _vignetteSprite;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        _spriteCache.Clear();
        _spineShadowSprite = null;
        _pageEdgeSprite = null;
        _parchmentDividerSprite = null;
        _parchmentInsetSprite = null;
        _circleMaskSprite = null;
        _vignetteSprite = null;
    }

    // ------------------------------------------------------------------ ชุดที่ 1: ปกหนัง, กระดาษ, ริบบิ้น, สล็อต, ไอคอนหลัก

    public static Sprite GetParchmentPageSprite() => LoadSliced("Grimoire_ParchmentPage", new Vector4(48, 48, 48, 48));
    public static Sprite GetLeatherCoverSprite() => LoadSliced("Grimoire_LeatherCover", new Vector4(68, 68, 68, 68));
    public static Sprite GetWoodFrameSprite() => LoadSliced("Grimoire_WoodFrame", new Vector4(26, 20, 26, 20));
    public static Sprite GetWoodPlaqueSprite() => LoadSliced("Grimoire_WoodPlaque", new Vector4(24, 18, 24, 18));
    public static Sprite GetRibbonRedSprite() => LoadSliced("Grimoire_RibbonRed", new Vector4(28, 8, 28, 8));
    public static Sprite GetRibbonGreenSprite() => LoadSliced("Grimoire_RibbonGreen", new Vector4(28, 8, 28, 8));
    public static Sprite GetBannerRedSprite() => LoadSliced("Grimoire_BannerRed", new Vector4(28, 8, 28, 8));
    public static Sprite GetSlotGoldSprite() => LoadSliced("Grimoire_SlotGold", new Vector4(12, 12, 12, 12));
    public static Sprite GetSlotBronzeSprite() => LoadSliced("Grimoire_SlotBronze", new Vector4(12, 12, 12, 12));
    public static Sprite GetSlotRoundGoldSprite() => LoadSliced("Grimoire_SlotRoundGold", new Vector4(12, 12, 12, 12));
    public static Sprite GetCornerGoldSprite() => LoadSimple("Grimoire_CornerGold");

    public static Sprite GetIconHeart() => LoadSimple("Grimoire_IconHeart");
    public static Sprite GetIconStamina() => LoadSimple("Grimoire_IconStamina");
    public static Sprite GetIconSword() => LoadSimple("Grimoire_IconSword");
    public static Sprite GetIconShield() => LoadSimple("Grimoire_IconShield");
    public static Sprite GetIconArmor() => LoadSimple("Grimoire_IconArmor");
    public static Sprite GetIconBoots() => LoadSimple("Grimoire_IconBoots");
    public static Sprite GetIconGoldBag() => LoadSimple("Grimoire_IconGoldBag");
    public static Sprite GetIconBook() => LoadSimple("Grimoire_IconBook");

    // ------------------------------------------------------------------ ชุดที่ 2: ปุ่มไอคอนจิ๋ว & ลูกศร

    public static Sprite GetBtnCloseGold() => LoadSimple("Grimoire_BtnCloseGold");
    public static Sprite GetBtnCloseRed() => LoadSimple("Grimoire_BtnCloseRed");
    public static Sprite GetBtnGear() => LoadSimple("Grimoire_BtnGear");
    public static Sprite GetBtnHelp() => LoadSimple("Grimoire_BtnHelp");
    public static Sprite GetBtnPlus() => LoadSimple("Grimoire_BtnPlus");
    public static Sprite GetBtnMinus() => LoadSimple("Grimoire_BtnMinus");
    public static Sprite GetArrowLeft() => LoadSimple("Grimoire_ArrowLeft");
    public static Sprite GetArrowRight() => LoadSimple("Grimoire_ArrowRight");

    // ------------------------------------------------------------------ ชุดที่ 3: กรอบตัวละคร, Avatar วงกลม, กล่อง Dialogue, เข็มทิศ, ปุ่มเปล่า 4 สถานะ, เส้นคั่น, คลิปหนังสือ, ตราครั่ง

    public static Sprite GetPortraitFrameSprite() => LoadSliced("Grimoire_PortraitFrame", new Vector4(36, 44, 36, 44));
    public static Sprite GetAvatarRingSprite() => LoadSimple("Grimoire_AvatarRing");
    public static Sprite GetDialogBoxSprite() => LoadSliced("Grimoire_DialogBox", new Vector4(46, 36, 46, 42));
    public static Sprite GetMinimapBezelSprite() => LoadSimple("Grimoire_MinimapBezel");
    public static Sprite GetTooltipDarkSprite() => LoadSliced("Grimoire_TooltipDark", new Vector4(28, 24, 28, 24));
    public static Sprite GetCompassRoseSprite() => LoadSimple("Grimoire_CompassRose");

    public static Sprite GetBtnWoodNormal() => LoadSliced("Grimoire_BtnWoodNormal", new Vector4(24, 14, 24, 14));
    public static Sprite GetBtnWoodHover() => LoadSliced("Grimoire_BtnWoodHover", new Vector4(26, 16, 26, 16));
    public static Sprite GetBtnWoodPressed() => LoadSliced("Grimoire_BtnWoodPressed", new Vector4(24, 14, 24, 14));
    public static Sprite GetBtnWoodDisabled() => LoadSliced("Grimoire_BtnWoodDisabled", new Vector4(24, 14, 24, 14));

    public static Sprite GetDividerGoldSprite() => LoadSimple("Grimoire_DividerGold");
    public static Sprite GetBookClaspSprite() => LoadSimple("Grimoire_BookClasp");
    public static Sprite GetWaxSealSprite() => LoadSimple("Grimoire_WaxSeal");

    // ------------------------------------------------------------------ ชุดที่ 4: ช่องอุปกรณ์เงา, ปุ่มกรองกระเป๋า, หมุดแผนที่, บัฟ, เหรียญทอง

    public static Sprite GetEquipSilSword() => LoadSimple("Grimoire_EquipSilSword");
    public static Sprite GetEquipSilShield() => LoadSimple("Grimoire_EquipSilShield");
    public static Sprite GetEquipSilArmor() => LoadSimple("Grimoire_EquipSilArmor");
    public static Sprite GetEquipSilBoots() => LoadSimple("Grimoire_EquipSilBoots");
    public static Sprite GetEquipSilHelmet() => LoadSimple("Grimoire_EquipSilHelmet");

    public static Sprite GetFilterAll() => LoadSimple("Grimoire_FilterAll");
    public static Sprite GetFilterWeapons() => LoadSimple("Grimoire_FilterWeapons");
    public static Sprite GetFilterArmor() => LoadSimple("Grimoire_FilterArmor");
    public static Sprite GetFilterPotions() => LoadSimple("Grimoire_FilterPotions");
    public static Sprite GetFilterScroll() => LoadSimple("Grimoire_FilterScroll");
    public static Sprite GetFilterShop() => LoadSimple("Grimoire_FilterShop");

    public static Sprite GetPinQuest() => LoadSimple("Grimoire_PinQuest");
    public static Sprite GetPinTurnIn() => LoadSimple("Grimoire_PinTurnIn");
    public static Sprite GetPinBoss() => LoadSimple("Grimoire_PinBoss");
    public static Sprite GetPinChest() => LoadSimple("Grimoire_PinChest");
    public static Sprite GetPinCamp() => LoadSimple("Grimoire_PinCamp");
    public static Sprite GetPinWaypoint() => LoadSimple("Grimoire_PinWaypoint");

    public static Sprite GetIconCoinGold() => LoadSimple("Grimoire_IconCoinGold");
    public static Sprite GetIconBuffAtk() => LoadSimple("Grimoire_IconBuffAtk");
    public static Sprite GetIconBuffDef() => LoadSimple("Grimoire_IconBuffDef");
    public static Sprite GetIconBuffHeal() => LoadSimple("Grimoire_IconBuffHeal");
    public static Sprite GetIconLevelStar() => LoadSimple("Grimoire_IconLevelStar");

    // ------------------------------------------------------------------ ชุดที่ 5: Seamless BG, ฐานสมุดเปิดหน้าคู่, HUD/Boss/Hotbar, กรอบ Rarity 5 ระดับ, Scroll & 24 ไอคอน

    public static Sprite GetBgParchmentTileSprite() => LoadSimple("Grimoire_BgParchmentTile");
    public static Sprite GetBgLeatherTileSprite() => LoadSimple("Grimoire_BgLeatherTile");
    public static Sprite GetOpenBookBaseSprite() => LoadSimple("Grimoire_OpenBookBase");

    public static Sprite GetBossBarFrameSprite() => LoadSimple("Grimoire_BossBarFrame");
    public static Sprite GetCastBarFrameSprite() => LoadSliced("Grimoire_CastBarFrame", new Vector4(28, 8, 28, 8));
    public static Sprite GetHotbarBarFrameSprite() => LoadSliced("Grimoire_HotbarBarFrame", new Vector4(64, 14, 64, 14));

    public static Sprite GetRarityNormalSprite() => LoadSliced("Grimoire_RarityNormal", new Vector4(14, 14, 14, 14));
    public static Sprite GetRarityUncommonSprite() => LoadSliced("Grimoire_RarityUncommon", new Vector4(16, 16, 16, 16));
    public static Sprite GetRarityRareSprite() => LoadSliced("Grimoire_RarityRare", new Vector4(16, 16, 16, 16));
    public static Sprite GetRarityEpicSprite() => LoadSliced("Grimoire_RarityEpic", new Vector4(16, 16, 16, 16));
    public static Sprite GetRarityLegendarySprite() => LoadSliced("Grimoire_RarityLegendary", new Vector4(22, 22, 22, 22));

    public static Sprite GetBannerCrimsonSprite() => LoadSimple("Grimoire_BannerCrimson");
    public static Sprite GetBannerGoldSprite() => LoadSimple("Grimoire_BannerGold");
    public static Sprite GetQuestScrollSprite() => LoadSliced("Grimoire_QuestScroll", new Vector4(28, 34, 28, 34));
    public static Sprite GetRadialWheelSprite() => LoadSimple("Grimoire_RadialWheel");

    private static Sprite s_cycloneSwordIcon;

    /// <summary>โหลดไอคอน RPG จากชุด 24 ชิ้นใน Resources/UI/Grimoire/Icons/ (และรองรับไอคอนสกิลเฉพาะสาย "Icon_CycloneSword")</summary>
    public static Sprite GetRpgIcon(string iconName)
    {
        if (iconName == "Icon_CycloneSword")
            return GetCycloneSwordSkillIcon();
        return LoadSimple("Icons/" + iconName);
    }

    /// <summary>สร้างไอคอนสกิลพายุคมดาบ 360° (Aurelia Crimson Cyclone [Q]) แบบ 128x128 คมชัดเข้าชุด Dark Fantasy</summary>
    public static Sprite GetCycloneSwordSkillIcon()
    {
        if (s_cycloneSwordIcon != null) return s_cycloneSwordIcon;

        const int sz = 128;
        var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false)
        {
            name = "Icon_CycloneSword_Proc",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        var px = new Color[sz * sz];
        float half = (sz - 1) * 0.5f;
        float cosS = Mathf.Cos(38f * Mathf.Deg2Rad);
        float sinS = Mathf.Sin(38f * Mathf.Deg2Rad);

        for (int y = 0; y < sz; y++)
        {
            float ny = (y - half) / half;
            for (int x = 0; x < sz; x++)
            {
                float nx = (x - half) / half;
                float r = Mathf.Sqrt(nx * nx + ny * ny);
                float ang = Mathf.Atan2(ny, nx);

                // พื้นหลังเหรียญออบซิเดียนอมแดงเข้ม
                float bgMask = Mathf.Clamp01(1f - Mathf.Max(0f, r - 0.94f) / 0.06f);
                Color col = Color.Lerp(new Color(0.24f, 0.07f, 0.07f, 1f), new Color(0.05f, 0.035f, 0.045f, 1f), Mathf.Clamp01(r));
                col.a = bgMask;

                // วงคลื่นดาบหมุน 360 องศาซ้อนกัน 2 ชั้น (Crimson & Solar Gold)
                float outerBand = Mathf.Exp(-Mathf.Pow((r - 0.72f) / 0.085f, 2f));
                float outerSweep = 0.35f + 0.65f * Mathf.Clamp01(0.55f + 0.50f * Mathf.Sin(ang * 2f + 0.45f));
                float outerIntensity = outerBand * outerSweep;
                Color crimsonArc = Color.Lerp(new Color(0.88f, 0.16f, 0.14f, 1f), new Color(1.00f, 0.68f, 0.28f, 1f), outerSweep * 0.72f);

                float innerBand = Mathf.Exp(-Mathf.Pow((r - 0.47f) / 0.065f, 2f));
                float innerSweep = 0.25f + 0.75f * Mathf.Clamp01(0.5f + 0.5f * Mathf.Sin(ang * 2f - 1.35f));
                Color goldArc = new Color(1.00f, 0.84f, 0.42f, 1f);

                col = Color.Lerp(col, crimsonArc, Mathf.Clamp01(outerIntensity * 0.95f) * bgMask);
                col = Color.Lerp(col, goldArc, Mathf.Clamp01(innerBand * innerSweep * 0.85f) * bgMask);

                // ดาบใหญ่ตรงกลาง (เอียง 38 องศา — ใบดาบเงินขอบทอง + กั่นดาบ + ด้ามจับ)
                float sx = nx * cosS + ny * sinS;
                float sy = -nx * sinS + ny * cosS;

                bool inBlade = Mathf.Abs(sx) <= (sy > 0.44f ? Mathf.Lerp(0.075f, 0.005f, Mathf.Clamp01((sy - 0.44f) / 0.34f)) : 0.075f)
                               && sy >= -0.22f && sy <= 0.78f;
                bool inFullGuard = Mathf.Abs(sy + 0.22f) <= 0.045f && Mathf.Abs(sx) <= 0.24f;
                bool inGrip = Mathf.Abs(sx) <= 0.038f && sy < -0.22f && sy >= -0.58f;
                bool inPommel = ((sx * sx) + ((sy + 0.61f) * (sy + 0.61f))) <= (0.065f * 0.065f);

                if (inBlade)
                {
                    float ridge = 1f - Mathf.Clamp01(Mathf.Abs(sx) / 0.075f);
                    Color steel = Color.Lerp(new Color(0.62f, 0.68f, 0.76f, 1f), new Color(1.0f, 0.98f, 0.92f, 1f), ridge);
                    if (sx < 0f) steel *= 0.84f;
                    steel.a = 1f;
                    col = steel;
                }
                else if (inFullGuard || inPommel)
                {
                    col = new Color(0.92f, 0.74f, 0.30f, 1f);
                }
                else if (inGrip)
                {
                    col = new Color(0.32f, 0.12f, 0.10f, 1f);
                }

                // ขอบวงแหวนทองสลักบางรอบไอคอน
                float borderRing = Mathf.Exp(-Mathf.Pow((r - 0.91f) / 0.032f, 2f));
                col = Color.Lerp(col, new Color(0.95f, 0.78f, 0.36f, 1f), borderRing * 0.85f * bgMask);
                col.a = bgMask;

                px[y * sz + x] = col;
            }
        }
        tex.SetPixels(px);
        tex.Apply(false, true);
        s_cycloneSwordIcon = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f);
        return s_cycloneSwordIcon;
    }

    /// <summary>คืนกรอบ Rarity วาดมือตามระดับไอเทม (Normal / Rare / Epic / Legendary ทองประกาย)</summary>
    public static Sprite GetRarityFrameSprite(ItemTier tier)
    {
        return tier switch
        {
            ItemTier.Normal => GetRarityNormalSprite(),
            ItemTier.Rare => GetRarityRareSprite(),
            ItemTier.Epic => GetRarityEpicSprite(),
            ItemTier.Legendary => GetRarityLegendarySprite(),
            _ => GetSlotGoldSprite()
        };
    }

    public static Sprite GetSlotIconForEquipment(EquipmentSlotType slotType)
    {
        Sprite sp = slotType switch
        {
            EquipmentSlotType.Sword => GetIconSword(),
            EquipmentSlotType.Shield => GetIconShield(),
            EquipmentSlotType.Armor => GetIconArmor(),
            EquipmentSlotType.Pants => GetIconBoots(),
            _ => null
        };
        return sp != null ? sp : HudIcons.GetForEquipmentSlot(slotType);
    }

    public static Sprite GetEmptyEquipmentSilhouette(EquipmentSlotType slotType)
    {
        return slotType switch
        {
            EquipmentSlotType.Sword => GetEquipSilSword(),
            EquipmentSlotType.Shield => GetEquipSilShield(),
            EquipmentSlotType.Armor => GetEquipSilArmor(),
            EquipmentSlotType.Pants => GetEquipSilBoots(),
            _ => null
        };
    }

    /// <summary>
    /// สีระดับความหายากสำหรับข้อความ/กรอบบนพื้นกระดาษพาร์ชเมนต์สว่าง (คมชัด อ่านง่าย ไม่กลืนพื้นหลัง)
    /// </summary>
    public static Color GetInkTierColor(ItemTier tier)
    {
        return tier switch
        {
            ItemTier.Normal => new Color(0.24f, 0.17f, 0.11f, 1.0f),
            ItemTier.Rare => new Color(0.11f, 0.34f, 0.64f, 1.0f),
            ItemTier.Epic => new Color(0.45f, 0.16f, 0.62f, 1.0f),
            ItemTier.Legendary => new Color(0.68f, 0.30f, 0.04f, 1.0f),
            ItemTier.Mythic => new Color(0.76f, 0.14f, 0.28f, 1.0f),
            ItemTier.Mystic => new Color(0.08f, 0.08f, 0.11f, 1.0f),
            _ => InkPrimary
        };
    }

    public static Color GetInkTierColor(ItemData item)
    {
        if (ItemData.IsMysticLightItem(item))
            return new Color(0.78f, 0.34f, 0.04f, 1.0f);
        return item != null ? GetInkTierColor(item.tier) : InkPrimary;
    }

    public static Color GetSlotTierTint(ItemData item, bool selected)
    {
        if (ItemData.IsMysticLightItem(item))
            return selected ? new Color(0.96f, 0.78f, 0.56f, 1f) : new Color(0.95f, 0.85f, 0.72f, 1f);
        return item != null ? GetSlotTierTint(item.tier, selected) : (selected ? ParchmentSlotSelected : ParchmentSlotFilled);
    }

    /// <summary>
    /// สีพื้นหลังช่องไอเทมแบบพาร์ชเมนต์ผสมสีระดับความหายากอย่างนุ่มนวล (ระดับลึกลับ = กรอบ/พื้นดำเข้ม)
    /// </summary>
    public static Color GetSlotTierTint(ItemTier tier, bool selected)
    {
        if (tier == ItemTier.Mystic)
            return selected ? new Color(0.16f, 0.16f, 0.20f, 1f) : new Color(0.09f, 0.09f, 0.12f, 1f);
        Color ink = GetInkTierColor(tier);
        Color baseBg = selected ? ParchmentSlotSelected : ParchmentSlotFilled;
        return Color.Lerp(baseBg, ink, selected ? 0.22f : 0.10f);
    }

    /// <summary>
    /// สไปรต์เงาพับสันสมุดกลาง (Center Spine Gutter Shadow) เพิ่มมิติเหมือนสมุดจริงที่กางออก 2 หน้า
    /// </summary>
    public static Sprite GetBookSpineShadowSprite()
    {
        if (_spineShadowSprite != null) return _spineShadowSprite;

        const int w = 64;
        const int h = 8;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            name = "Grimoire_SpineShadow",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        for (int x = 0; x < w; x++)
        {
            float u = Mathf.Abs((x / (float)(w - 1)) * 2f - 1f);
            float alpha = Mathf.Pow(1f - u, 2.2f) * 0.72f;
            if (x == w / 2 || x == w / 2 - 1) alpha = 0.88f;
            Color c = new Color(0.08f, 0.05f, 0.03f, alpha);
            for (int y = 0; y < h; y++)
                tex.SetPixel(x, y, c);
        }

        tex.Apply(false, true);
        _spineShadowSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        return _spineShadowSprite;
    }

    /// <summary>
    /// สไปรต์สันกระดาษซ้อนหลายชั้น (Page Stack Edge) สำหรับวางขอบนอกซ้าย-ขวาของหน้ากระดาษ
    /// </summary>
    public static Sprite GetPageStackSprite()
    {
        if (_pageEdgeSprite != null) return _pageEdgeSprite;

        const int w = 16;
        const int h = 8;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            name = "Grimoire_PageStack",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        for (int x = 0; x < w; x++)
        {
            bool stripe = (x % 3) == 0;
            float shade = stripe ? 0.62f : 0.86f;
            Color c = new Color(shade * 0.92f, shade * 0.83f, shade * 0.65f, 1f);
            for (int y = 0; y < h; y++)
                tex.SetPixel(x, y, c);
        }

        tex.Apply(false, true);
        _pageEdgeSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        return _pageEdgeSprite;
    }

    /// <summary>
    /// เส้นแบ่งแนวนอนสีน้ำตาลหมึกหัวท้ายจางสำหรับคั่นส่วนบนหน้ากระดาษ (ใช้เป็น fallback เมื่อไม่มี DividerGold)
    /// </summary>
    public static Sprite GetParchmentDividerSprite()
    {
        if (_parchmentDividerSprite != null) return _parchmentDividerSprite;

        const int w = 64;
        const int h = 4;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            name = "Grimoire_Divider",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        for (int x = 0; x < w; x++)
        {
            float u = (x / (float)(w - 1)) * 2f - 1f;
            float fade = Mathf.Clamp01(1f - u * u);
            for (int y = 0; y < h; y++)
            {
                float a = ((y == 1 || y == 2) ? 0.72f : 0.22f) * fade;
                tex.SetPixel(x, y, new Color(0.42f, 0.28f, 0.14f, a));
            }
        }

        tex.Apply(false, true);
        _parchmentDividerSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        return _parchmentDividerSprite;
    }

    /// <summary>
    /// กรอบพาร์ชเมนต์แบบ 9-Slice สะอาดคมชัด (ขอบบรอนซ์บาง + พื้นกระดาษสว่างอุ่น)
    /// ใช้แทน SlotBronze เวลาขยายเป็นกล่องแนวนอน/แนวตั้งกว้าง เพื่อให้หมึกเข้ม (InkPrimary) อ่านชัด 100% ทุกสัดส่วน
    /// </summary>
    public static Sprite GetParchmentInsetSprite()
    {
        if (_parchmentInsetSprite != null) return _parchmentInsetSprite;

        const int s = 64;
        const int r = 6;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false)
        {
            name = "Grimoire_ParchmentInset9Slice",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        Color outerBorder = new Color(0.46f, 0.34f, 0.19f, 0.92f);
        Color innerBevel = new Color(0.97f, 0.92f, 0.80f, 0.95f);
        Color fillTop = new Color(0.95f, 0.90f, 0.77f, 0.94f);
        Color fillBottom = new Color(0.91f, 0.84f, 0.68f, 0.94f);

        for (int y = 0; y < s; y++)
        {
            float v = y / (float)(s - 1);
            Color fillCol = Color.Lerp(fillBottom, fillTop, v);
            for (int x = 0; x < s; x++)
            {
                float dx = Mathf.Max(0f, Mathf.Max(r - x, x - (s - 1 - r)));
                float dy = Mathf.Max(0f, Mathf.Max(r - y, y - (s - 1 - r)));
                float dist = Mathf.Sqrt(dx * dx + dy * dy);

                if (dist > r + 0.5f)
                {
                    tex.SetPixel(x, y, Color.clear);
                }
                else if (dist > r - 0.5f)
                {
                    float aa = Mathf.Clamp01(r + 0.5f - dist);
                    tex.SetPixel(x, y, new Color(outerBorder.r, outerBorder.g, outerBorder.b, outerBorder.a * aa));
                }
                else
                {
                    int edgeDist = Mathf.Min(Mathf.Min(x, s - 1 - x), Mathf.Min(y, s - 1 - y));
                    bool onCornerBorder = dist > r - 2.0f;
                    if (edgeDist < 2 || onCornerBorder)
                        tex.SetPixel(x, y, outerBorder);
                    else if (edgeDist == 2 || dist > r - 3.0f)
                        tex.SetPixel(x, y, innerBevel);
                    else
                        tex.SetPixel(x, y, fillCol);
                }
            }
        }

        tex.Apply(false, true);
        _parchmentInsetSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(10, 10, 10, 10));
        return _parchmentInsetSprite;
    }

    /// <summary>
    /// หน้ากากวงกลมความละเอียดสูง (128x128 Anti-Aliased) สำหรับตัดขอบรูป Avatar ให้กลมเนียนเข้ากรอบ AvatarRing
    /// </summary>
    public static Sprite GetCircleMaskSprite()
    {
        if (_circleMaskSprite != null) return _circleMaskSprite;

        const int s = 128;
        float half = (s - 1) * 0.5f;
        float radius = half - 1.5f;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false)
        {
            name = "Grimoire_CircleMask128",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        for (int y = 0; y < s; y++)
        {
            for (int x = 0; x < s; x++)
            {
                float dx = x - half;
                float dy = y - half;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(radius + 0.75f - d);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }

        tex.Apply(false, true);
        _circleMaskSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f));
        return _circleMaskSprite;
    }

    /// <summary>
    /// สไปรต์ขอบมืด/แดงแบบนุ่มนวลรอบขอบจอ (128x128 Radial Edge Vignette) สำหรับเตือนเลือดต่ำและแรงกระแทก
    /// </summary>
    public static Sprite GetVignetteSprite()
    {
        if (_vignetteSprite != null) return _vignetteSprite;

        const int s = 128;
        float half = (s - 1) * 0.5f;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false)
        {
            name = "Grimoire_EdgeVignette128",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        for (int y = 0; y < s; y++)
        {
            float ny = (y - half) / half;
            for (int x = 0; x < s; x++)
            {
                float nx = (x - half) / half;
                float dist = Mathf.Sqrt(nx * nx + ny * ny);
                float edge = Mathf.SmoothStep(0.56f, 1.32f, dist);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, edge * edge));
            }
        }

        tex.Apply(false, true);
        _vignetteSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f));
        return _vignetteSprite;
    }

    public static void ApplySliced(Image img, Sprite sprite, Color tint)
    {
        if (img == null) return;
        img.sprite = sprite != null ? sprite : UITheme.GetSlicedPanelSprite();
        img.type = Image.Type.Sliced;
        img.color = tint;
    }

    public static void ApplyWoodButtonColors(Button btn)
    {
        if (btn == null) return;
        UITheme.ApplyButtonColors(
            btn,
            normal: Color.white,
            hover: new Color(1.12f, 1.06f, 0.95f, 1f),
            pressed: new Color(0.82f, 0.76f, 0.68f, 1f),
            disabled: new Color(0.58f, 0.54f, 0.50f, 0.55f));
    }

    /// <summary>
    /// ตั้งค่าปุ่มไม้เปล่า 4 สถานะแท้ด้วย SpriteSwap (Normal / Hover Gold Glow / Pressed Dark / Disabled Grey จากชุดที่ 3)
    /// </summary>
    public static void ApplySpriteSwapWoodButton(Button btn, Image img)
    {
        if (btn == null || img == null) return;
        Sprite normal = GetBtnWoodNormal();
        Sprite hover = GetBtnWoodHover();
        Sprite pressed = GetBtnWoodPressed();
        Sprite disabled = GetBtnWoodDisabled();

        if (normal != null && hover != null && pressed != null && disabled != null)
        {
            ApplySliced(img, normal, Color.white);
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.SpriteSwap;
            var ss = new SpriteState
            {
                highlightedSprite = hover,
                selectedSprite = hover,
                pressedSprite = pressed,
                disabledSprite = disabled
            };
            btn.spriteState = ss;
        }
        else
        {
            ApplySliced(img, GetWoodPlaqueSprite(), Color.white);
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.ColorTint;
            ApplyWoodButtonColors(btn);
        }
    }

    /// <summary>
    /// ตั้งค่าปุ่มวงกลมปิดหน้าต่าง X (Normal ทอง / Hover-Pressed แดง จากชุดที่ 2)
    /// </summary>
    public static void ApplyCloseIconButton(Button btn, Image img)
    {
        if (btn == null || img == null) return;
        Sprite normal = GetBtnCloseGold();
        Sprite red = GetBtnCloseRed();
        if (normal != null && red != null)
        {
            img.sprite = normal;
            img.type = Image.Type.Simple;
            img.preserveAspect = true;
            img.color = Color.white;
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.SpriteSwap;
            btn.spriteState = new SpriteState
            {
                highlightedSprite = red,
                selectedSprite = red,
                pressedSprite = red,
                disabledSprite = normal
            };
        }
    }

    // =========================================================================
    // New 4-Sheet UI / Fishing / HUD Sprites
    // =========================================================================

    public static Sprite GetBannerWideRedSprite() => LoadSliced("Grimoire_BannerWideRed", new Vector4(76, 20, 76, 20));
    public static Sprite GetWoodCardDarkSprite() => LoadSliced("Grimoire_WoodCardDark", new Vector4(52, 52, 52, 52));
    public static Sprite GetStarGoldSprite() => LoadSimple("Grimoire_StarGold");
    public static Sprite GetStarIronSprite() => LoadSimple("Grimoire_StarIron");

    public static Sprite GetBaitIconSprite(string baitId)
    {
        if (string.IsNullOrEmpty(baitId)) return null;
        string lower = baitId.ToLowerInvariant();
        if (lower.Contains("worm")) return LoadSimple("Grimoire_BaitWorm");
        if (lower.Contains("firefly") || lower.Contains("glowfly")) return LoadSimple("Grimoire_BaitGlowfly");
        if (lower.Contains("kraken") || lower.Contains("tentacle")) return LoadSimple("Grimoire_BaitKraken");
        return null;
    }

    public static Sprite GetMedalSprite(ItemTier tier)
    {
        return tier switch
        {
            ItemTier.Normal => LoadSimple("Grimoire_MedalCommon"),
            ItemTier.Rare => LoadSimple("Grimoire_MedalRare"),
            ItemTier.Epic => LoadSimple("Grimoire_MedalEpic"),
            ItemTier.Legendary => LoadSimple("Grimoire_MedalLegendary"),
            ItemTier.Mythic => LoadSimple("Grimoire_MedalLegendary"),
            ItemTier.Mystic => LoadSimple("Grimoire_MedalLegendary"),
            _ => LoadSimple("Grimoire_MedalCommon")
        };
    }

    public static Sprite GetMedalSprite(int tierIndex)
    {
        return tierIndex switch
        {
            0 => LoadSimple("Grimoire_MedalCommon"),
            1 => LoadSimple("Grimoire_MedalRare"),
            2 => LoadSimple("Grimoire_MedalEpic"),
            3 => LoadSimple("Grimoire_MedalLegendary"),
            _ => LoadSimple("Grimoire_MedalCommon")
        };
    }

    public static Sprite GetFishCatchBarGreenSprite() => LoadSliced("Grimoire_FishCatchBarGreen", new Vector4(10, 34, 10, 34));
    public static Sprite GetQteOuterRingSprite() => LoadSimple("Grimoire_QteOuterRing");
    public static Sprite GetQteInnerRingSprite() => LoadSimple("Grimoire_QteInnerRing");
    public static Sprite GetSealPersonalBestSprite() => LoadSimple("Grimoire_SealPersonalBest");
    public static Sprite GetRibbonCatchBannerSprite() => LoadSimple("Grimoire_RibbonCatchBanner");

    public static Sprite GetZoneBadgeSprite(int zoneIndex)
    {
        return zoneIndex switch
        {
            1 => LoadSimple("Grimoire_ZoneSwamp"),
            2 => LoadSimple("Grimoire_ZoneCoast"),
            3 => LoadSimple("Grimoire_ZoneDeep"),
            _ => LoadSimple("Grimoire_ZoneLake")
        };
    }

    public static Sprite GetTargetFrameSprite() => LoadSliced("Grimoire_TargetFrame", new Vector4(68, 22, 68, 22));
    public static Sprite GetEnemyHpThinSprite() => LoadSliced("Grimoire_EnemyHpThin", new Vector4(38, 6, 38, 6));
    public static Sprite GetLoadBarBrassSprite() => LoadSliced("Grimoire_LoadBarBrass", new Vector4(76, 18, 76, 18));
    public static Sprite GetRollDiceSprite() => LoadSimple("Grimoire_RollDice");
    public static Sprite GetRollCoinsSprite() => LoadSimple("Grimoire_RollCoins");
    public static Sprite GetRollPassSprite() => LoadSimple("Grimoire_RollPass");
    public static Sprite GetRespawnBannerSprite() => LoadSliced("Grimoire_RespawnBanner", new Vector4(76, 28, 76, 28));
    public static Sprite GetRuneSpinnerSprite() => LoadSimple("Grimoire_RuneSpinner");
    public static Sprite GetAlertDotRedSprite() => LoadSimple("Grimoire_AlertDotRed");
    public static Sprite GetAlertDiamondGoldSprite() => LoadSimple("Grimoire_AlertDiamondGold");

    public static Sprite GetKeyPromptSprite(string keyLabel)
    {
        if (string.IsNullOrEmpty(keyLabel)) return null;
        string clean = keyLabel.Trim().Trim('[', ']').ToUpperInvariant();
        return clean switch
        {
            "E" => LoadSimple("Grimoire_KeyE"),
            "F" => LoadSimple("Grimoire_KeyF"),
            "R" => LoadSimple("Grimoire_KeyR"),
            "TAB" => LoadSimple("Grimoire_KeyTab"),
            "SPACE" => LoadSimple("Grimoire_KeySpace"),
            "LMB" => LoadSimple("Grimoire_MouseLMB"),
            "RMB" => LoadSimple("Grimoire_MouseRMB"),
            _ => null
        };
    }

    public static Sprite GetMousePromptSprite(bool rightButton)
        => LoadSimple(rightButton ? "Grimoire_MouseRMB" : "Grimoire_MouseLMB");

    public static Sprite GetTradeFrameSprite() => LoadSliced("Grimoire_TradeFrame", new Vector4(48, 48, 48, 48));
    public static Sprite GetLockSprite(bool locked) => LoadSimple(locked ? "Grimoire_LockGreenClosed" : "Grimoire_LockIronOpen");
    public static Sprite GetGuildShieldSprite() => LoadSimple("Grimoire_GuildShield");
    public static Sprite GetCrestWingedSwordSprite() => LoadSimple("Grimoire_CrestWingedSword");
    public static Sprite GetCrestLionSprite() => LoadSimple("Grimoire_CrestLion");
    public static Sprite GetMarketRowSprite(bool selected)
        => LoadSliced(selected ? "Grimoire_MarketRowSelected" : "Grimoire_MarketRowNormal", new Vector4(36, 16, 36, 16));
    public static Sprite GetMarketIconBoxSprite(bool selected)
        => LoadSliced(selected ? "Grimoire_MarketIconBoxSelected" : "Grimoire_MarketIconBoxNormal", new Vector4(14, 14, 14, 14));
    public static Sprite GetMailSprite(bool opened) => LoadSimple(opened ? "Grimoire_MailOpen" : "Grimoire_MailClosed");

    public static Sprite GetStatusGemSprite(int statusIndex)
    {
        return statusIndex switch
        {
            0 => LoadSimple("Grimoire_StatusGemOnline"),
            1 => LoadSimple("Grimoire_StatusGemAfk"),
            _ => LoadSimple("Grimoire_StatusGemOffline")
        };
    }

    private static Sprite LoadSliced(string assetName, Vector4 border)
    {
        string key = assetName + "_sliced";
        if (_spriteCache.TryGetValue(key, out Sprite cached) && cached != null)
            return cached;

        Texture2D tex = Resources.Load<Texture2D>(ResourceRoot + assetName);
        if (tex == null) return UITheme.GetSlicedPanelSprite();

        float maxX = Mathf.Max(2f, tex.width * 0.42f);
        float maxY = Mathf.Max(2f, tex.height * 0.42f);
        Vector4 safeBorder = new Vector4(
            Mathf.Min(border.x, maxX),
            Mathf.Min(border.y, maxY),
            Mathf.Min(border.z, maxX),
            Mathf.Min(border.w, maxY));

        Sprite sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, safeBorder);
        sp.name = key;
        _spriteCache[key] = sp;
        return sp;
    }

    private static Sprite LoadSimple(string assetName)
    {
        if (_spriteCache.TryGetValue(assetName, out Sprite cached) && cached != null)
            return cached;

        Texture2D tex = Resources.Load<Texture2D>(ResourceRoot + assetName);
        if (tex == null) return null;

        Sprite sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        sp.name = assetName;
        _spriteCache[assetName] = sp;
        return sp;
    }
}
