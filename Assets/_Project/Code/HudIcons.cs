using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ระบบสร้างและโหลดไอคอน Sprite สำหรับ HUD, รูปโปรไฟล์ตัวละครจากฉาก Lobby (Avatar_0..3),
/// ช่องอุปกรณ์ 4 ชิ้น (Sword, Shield, Armor, Pants), ไอเทมกดใช้ และหมุดบนแผนที่โลก (World Map)
/// </summary>
public static class HudIcons
{
    private static readonly Dictionary<string, Sprite> _cache = new Dictionary<string, Sprite>();
    private static readonly Dictionary<int, Sprite> _lobbyAvatars = new Dictionary<int, Sprite>();
    private static readonly Dictionary<string, Sprite> _paintedItemIcons = new Dictionary<string, Sprite>(32);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCache()
    {
        _cache.Clear();
        _lobbyAvatars.Clear();
        _paintedItemIcons.Clear();
    }

    /// <summary>
    /// โหลดรูปโปรไฟล์ Avatar (0..9) ที่ผู้เล่นเลือกจากหน้า Lobby หรือในสมุด Grimoire (Resources/Avatars/Avatar_0..9)
    /// หากหาไม่เจอจะคืนค่าไอคอน Avatar มาตรฐานแทน
    /// </summary>
    public static Sprite GetLobbyAvatarSprite(int avatarIndex)
    {
        int maxIdx = Mathf.Max(0, LobbyNetwork.AvatarCount - 1);
        int clamped = Mathf.Clamp(avatarIndex, 0, maxIdx);
        if (_lobbyAvatars.TryGetValue(clamped, out Sprite sp) && sp != null)
            return sp;

        sp = Resources.Load<Sprite>($"Avatars/Avatar_{clamped}");
        if (sp == null)
        {
            var tex = Resources.Load<Texture2D>($"Avatars/Avatar_{clamped}");
            if (tex != null)
            {
                sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f));
            }
        }

        if (sp != null)
        {
            _lobbyAvatars[clamped] = sp;
            return sp;
        }

        return GetSprite("avatar");
    }

    /// <summary>
    /// โหลดชุดรูปโปรไฟล์ตัวละครทั้งหมด (Avatar_0..Avatar_9) สำหรับหน้า Lobby / EditPlayerPanel / Grimoire
    /// </summary>
    public static Sprite[] GetAllLobbyAvatarSprites()
    {
        int count = Mathf.Max(1, LobbyNetwork.AvatarCount);
        var arr = new Sprite[count];
        for (int i = 0; i < count; i++)
            arr[i] = GetLobbyAvatarSprite(i);
        return arr;
    }

    /// <summary>
    /// คืนค่าไอคอนวาดมือสีเต็ม (Hand-Painted Studio Icons) สำหรับไอเทมทุกชิ้นในเกม
    /// โดยคง fallback เป็นไอคอนเรขาคณิตอัตโนมัติหากไฟล์ PNG ไม่มีในโปรเจกต์
    /// </summary>
    public static Sprite GetForItem(ItemData item)
    {
        if (item == null) return GetSprite("empty");

        // ชิ้นส่วนชุดเกราะ GanzSe Modular ทั้ง 6 ช่อง + อาวุธ 3D ปั้นใหม่ทั้ง 14 แบบ -> ใช้ไอคอน 3D ของจริงแทนภาพ 2D เดิม!
        if (item.modularArmorType > 0 || item.GetEquipmentSlot() == EquipmentSlotType.Sword)
        {
            Sprite modular3d = ModularArmorIconGenerator.GetOrRenderIcon(item);
            if (modular3d != null) return modular3d;
        }

        if (item.icon != null) return item.icon;

        Sprite painted = ResolvePaintedItemSprite(item);
        if (painted != null) return painted;

        return item.type switch
        {
            ItemType.Weapon => GetSprite("sword"),
            ItemType.Shield => GetSprite("shield"),
            ItemType.Helmet => GetSprite("armor"),
            ItemType.Armor => GetSprite("armor"),
            ItemType.Equipment => GetSprite("armor"),
            ItemType.Gloves => GetSprite("armor"),
            ItemType.Belt => GetSprite("armor"),
            ItemType.Pants => GetSprite("pants"),
            ItemType.Boots => GetSprite("pants"),
            ItemType.Consumable => GetSprite("potion"),
            _ => GetSprite("material")
        };
    }

    /// <summary>
    /// คืนสีที่ควรตั้งให้ Image.color ของไอคอนไอเทม:
    ///   - ไอคอน 3D Modular / วาดมือสีเต็ม / custom item.icon -> Color.white เพื่อรักษาสีงานจริงให้สดคมชัด
    ///   - ไอคอน Fallback สีขาว -> ใช้สีประจำ Tier
    /// </summary>
    public static Color GetIconTintColor(ItemData item)
    {
        if (item == null) return Color.white;
        if (item.modularArmorType > 0 || item.GetEquipmentSlot() == EquipmentSlotType.Sword || item.icon != null || ResolvePaintedItemSprite(item) != null)
            return Color.white;
        return ItemData.GetTierColor(item.tier);
    }

    private static Sprite ResolvePaintedItemSprite(ItemData item)
    {
        if (item == null) return null;
        string assetName = MapItemToPaintedAsset(item);
        if (string.IsNullOrEmpty(assetName)) return null;

        if (_paintedItemIcons.TryGetValue(assetName, out Sprite cached))
            return cached;

        Texture2D tex = Resources.Load<Texture2D>("UI/Grimoire/ItemIcons/" + assetName);
        if (tex == null)
        {
            _paintedItemIcons[assetName] = null;
            return null;
        }

        Sprite sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f));
        sp.name = assetName;
        _paintedItemIcons[assetName] = sp;
        return sp;
    }

    private static string MapItemToPaintedAsset(ItemData item)
    {
        // จับคู่เจาะจงตาม itemId เพื่อให้ทุกชิ้นมีไอคอนเฉพาะตัวชัดเจน
        switch (item.itemId)
        {
            case "health_potion": return "Item_HealthPotion";
            case "stamina_elixir": return "Item_StaminaElixir";
            case "reinforced_greatsword_oil": return "Item_BladeOil";

            case "iron_sword": return "Item_IronSword";
            case "steel_claymore": return "Item_SteelClaymore";
            case "runed_whetstone": return "Item_RunedSword";
            case "sovereign_greatsword_shard": return "Item_SovereignSword";

            case "wooden_buckler": return "Item_BucklerShield";
            case "guardian_kite_shield": return "Item_KiteShield";
            case "aegis_tower_shield": return "Item_AegisShield";
            case "dragonscale_bulwark": return "Item_DragonShield";

            case "hunter_vest": return "Item_HunterArmor";
            case "chainmail_cuirass": return "Item_ChainmailArmor";
            case "knights_crest": return "Item_RoyalArmor";
            case "dragon_slayer_relic": return "Item_DragonArmor";

            case "leather_greaves": return "Item_LeatherGreaves";
            case "plated_greaves": return "Item_PlatedGreaves";
            case "valkyrie_greaves": return "Item_ValkyrieGreaves";
            case "sovereign_war_greaves": return "Item_SovereignGreaves";
        }

        // จับคู่อัตโนมัติสำหรับไอเทมใหม่ในอนาคตตามประเภทและระดับความหายาก
        if (item.type == ItemType.Consumable)
        {
            if (item.healAmount > 0) return "Item_HealthPotion";
            if (item.attackBuffBonus > 0) return "Item_BladeOil";
            return "Item_StaminaElixir";
        }

        return item.GetEquipmentSlot() switch
        {
            EquipmentSlotType.Sword => item.tier switch
            {
                ItemTier.Legendary => "Item_SovereignSword",
                ItemTier.Epic => "Item_RunedSword",
                ItemTier.Rare => "Item_SteelClaymore",
                _ => "Item_IronSword"
            },
            EquipmentSlotType.Shield => item.tier switch
            {
                ItemTier.Legendary => "Item_DragonShield",
                ItemTier.Epic => "Item_AegisShield",
                ItemTier.Rare => "Item_KiteShield",
                _ => "Item_BucklerShield"
            },
            EquipmentSlotType.Armor => item.tier switch
            {
                ItemTier.Legendary => "Item_DragonArmor",
                ItemTier.Epic => "Item_RoyalArmor",
                ItemTier.Rare => "Item_ChainmailArmor",
                _ => "Item_HunterArmor"
            },
            EquipmentSlotType.Pants => item.tier switch
            {
                ItemTier.Legendary => "Item_SovereignGreaves",
                ItemTier.Epic => "Item_ValkyrieGreaves",
                ItemTier.Rare => "Item_PlatedGreaves",
                _ => "Item_LeatherGreaves"
            },
            _ => "Item_Material"
        };
    }

    /// <summary>
    /// คืนค่าไอคอนประจำช่องอุปกรณ์ทั้ง 8 ช่อง (Sword, Shield, Helmet, Armor, Gloves, Belt, Pants, Boots)
    /// </summary>
    public static Sprite GetForEquipmentSlot(EquipmentSlotType slot)
    {
        return slot switch
        {
            EquipmentSlotType.Sword => GetSprite("sword"),
            EquipmentSlotType.Shield => GetSprite("shield"),
            EquipmentSlotType.Helmet => GetSprite("armor"),
            EquipmentSlotType.Armor => GetSprite("armor"),
            EquipmentSlotType.Gloves => GetSprite("armor"),
            EquipmentSlotType.Belt => GetSprite("armor"),
            EquipmentSlotType.Pants => GetSprite("pants"),
            EquipmentSlotType.Boots => GetSprite("pants"),
            _ => GetSprite("empty")
        };
    }

    /// <summary>
    /// สร้างหรือดึงไอคอนรูปทรงเรขาคณิตที่แคชไว้ตามชื่อชนิด
    /// </summary>
    public static Sprite GetSprite(string kind)
    {
        if (_cache.TryGetValue(kind, out Sprite cached) && cached != null)
            return cached;

        Texture2D tex = BuildTexture(kind, 32);
        Sprite sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f));
        sp.name = "HudIcon_" + kind;
        _cache[kind] = sp;
        return sp;
    }

    private static Texture2D BuildTexture(string kind, int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        Color clear = new Color(0f, 0f, 0f, 0f);
        Color[] pixels = new Color[size * size];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = clear;

        float half = (size - 1) * 0.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float nx = (x - half) / half; // -1..1
                float ny = (y - half) / half; // -1..1
                bool fill = false;

                switch (kind)
                {
                    case "circle":
                        fill = (nx * nx + ny * ny) <= 0.85f;
                        break;

                    case "diamond":
                        fill = (Mathf.Abs(nx) + Mathf.Abs(ny)) <= 0.88f;
                        break;

                    case "player_arrow":
                        fill = (ny >= -0.7f && Mathf.Abs(nx) <= (0.85f - ny) * 0.52f) ||
                               (ny < -0.7f && Mathf.Abs(nx) <= 0.15f);
                        break;

                    case "waypoint":
                        float dy = ny - 0.28f;
                        bool head = (nx * nx + dy * dy) <= 0.24f;
                        bool needle = ny < 0.28f && ny >= -0.85f && Mathf.Abs(nx) <= (ny + 0.85f) * 0.42f;
                        fill = head || needle;
                        break;

                    case "chest":
                        bool boxBody = Mathf.Abs(nx) <= 0.78f && ny >= -0.68f && ny <= 0.48f;
                        bool lidGap = Mathf.Abs(ny - 0.10f) <= 0.06f && Mathf.Abs(nx) > 0.18f;
                        bool lockKnob = Mathf.Abs(nx) <= 0.16f && ny >= -0.05f && ny <= 0.22f;
                        fill = (boxBody && !lidGap) || lockKnob;
                        break;

                    case "boss":
                        bool skull = (nx * nx * 1.1f + (ny + 0.18f) * (ny + 0.18f)) <= 0.36f;
                        bool crownBase = ny >= 0.25f && ny <= 0.46f && Mathf.Abs(nx) <= 0.65f;
                        bool crownSpikes = ny > 0.46f && ny <= 0.82f &&
                            (Mathf.Abs(nx) <= 0.14f || Mathf.Abs(Mathf.Abs(nx) - 0.52f) <= 0.14f);
                        bool eyes = (Mathf.Abs(Mathf.Abs(nx) - 0.20f) <= 0.08f && Mathf.Abs(ny + 0.12f) <= 0.08f);
                        fill = (skull && !eyes) || crownBase || crownSpikes;
                        break;

                    case "camp":
                        float r2 = nx * nx + ny * ny;
                        bool ring = r2 <= 0.86f && r2 >= 0.48f;
                        bool core = r2 <= 0.18f;
                        fill = ring || core;
                        break;

                    case "avatar":
                        bool headCircle = (nx * nx + (ny - 0.30f) * (ny - 0.30f)) <= 0.14f;
                        bool shoulders = ny >= -0.78f && ny <= 0.02f && Mathf.Abs(nx) <= 0.68f * (1f - (ny + 0.78f) * 0.35f);
                        fill = headCircle || shoulders;
                        break;

                    case "sword":
                        float dDiag = Mathf.Abs(nx - ny);
                        bool blade = dDiag <= 0.15f && (nx + ny) >= -0.35f && (nx + ny) <= 1.35f;
                        bool guard = Mathf.Abs(nx + ny + 0.25f) <= 0.12f && Mathf.Abs(nx - ny) <= 0.52f;
                        bool hilt = dDiag <= 0.10f && (nx + ny) < -0.35f && (nx + ny) >= -1.15f;
                        fill = blade || guard || hilt;
                        break;

                    case "shield":
                        float maxW = ny >= 0f ? 0.68f : Mathf.Lerp(0.68f, 0.05f, (-ny) / 0.82f);
                        bool insideShield = ny <= 0.72f && ny >= -0.82f && Mathf.Abs(nx) <= maxW;
                        bool emblemCut = Mathf.Abs(nx) <= 0.08f && Mathf.Abs(ny) <= 0.35f;
                        fill = insideShield && !emblemCut;
                        break;

                    case "armor":
                        bool torso = Mathf.Abs(nx) <= 0.52f && ny >= -0.75f && ny <= 0.55f;
                        bool shoulder = ny >= 0.22f && ny <= 0.68f && Mathf.Abs(nx) <= 0.78f;
                        bool neckCut = ny >= 0.42f && Mathf.Abs(nx) <= 0.24f;
                        fill = (torso || shoulder) && !neckCut;
                        break;

                    case "pants":
                        bool waist = ny >= 0.32f && ny <= 0.70f && Mathf.Abs(nx) <= 0.62f;
                        bool legs = ny >= -0.78f && ny < 0.32f && Mathf.Abs(nx) <= 0.62f && Mathf.Abs(nx) >= 0.14f;
                        fill = waist || legs;
                        break;

                    case "potion":
                        bool flask = (nx * nx + (ny + 0.22f) * (ny + 0.22f)) <= 0.34f;
                        bool neck = ny >= 0.22f && ny <= 0.68f && Mathf.Abs(nx) <= 0.20f;
                        bool cork = ny > 0.68f && ny <= 0.84f && Mathf.Abs(nx) <= 0.26f;
                        fill = flask || neck || cork;
                        break;

                    case "material":
                        fill = Mathf.Abs(nx) <= 0.58f && Mathf.Abs(ny) <= 0.48f && (Mathf.Abs(nx) + Mathf.Abs(ny) <= 0.86f);
                        break;

                    default:
                        bool border = Mathf.Abs(nx) >= 0.75f || Mathf.Abs(ny) >= 0.75f;
                        fill = border;
                        break;
                }

                if (fill)
                    pixels[y * size + x] = Color.white;
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }
}
