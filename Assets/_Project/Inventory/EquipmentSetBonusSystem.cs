using System.Collections.Generic;
using System.Text;

/// <summary>
/// ระบบโบนัสเซ็ตอุปกรณ์ 2 ชิ้น / 4 ชิ้น สำหรับคอนเทนต์ Endgame (ต่อยอด 3):
/// - เซ็ตอัศวินสุริยัน (Solar Sovereign — Mythic Knight): 2 ชิ้น +18 ATK/+160 HP | 4 ชิ้น +40 ATK/+360 HP/+18 DEF/+0.45 SPD
/// - เซ็ตจอมเวทดารา (Astral Sovereign — Mythic Mage): 2 ชิ้น +22 ATK/+20 STA | 4 ชิ้น +52 ATK/+180 HP/+40 STA/+0.55 SPD
/// - เซ็ตตำนาน (Legendary Vanguard — ใส่ของ Legendary ครบ 2/4 ชิ้น): 2 ชิ้น +10 ATK/+90 HP | 4 ชิ้น +24 ATK/+220 HP/+10 DEF
/// - เซ็ตมหากาพย์ (Epic Warlord — ใส่ของ Epic ครบ 2/4 ชิ้น): 2 ชิ้น +5 ATK/+45 HP | 4 ชิ้น +12 ATK/+110 HP/+5 DEF
/// </summary>
public static class EquipmentSetBonusSystem
{
    public struct SetBonusResult
    {
        public int damageBonus;
        public int maxHealthBonus;
        public int maxStaminaBonus;
        public int defenseBonus;
        public float moveSpeedBonus;
        public string summaryText;
    }

    public static SetBonusResult Compute(IReadOnlyList<ItemData> equippedItems)
    {
        var result = new SetBonusResult { summaryText = string.Empty };
        if (equippedItems == null || equippedItems.Count == 0) return result;

        int mysticLightCount = 0;
        int mysticDarkCount = 0;
        int solarCount = 0;
        int astralCount = 0;
        int legendaryCount = 0;
        int epicCount = 0;

        for (int i = 0; i < equippedItems.Count; i++)
        {
            var item = equippedItems[i];
            if (item == null || string.IsNullOrEmpty(item.itemId)) continue;

            if (item.itemId.StartsWith("mystic_light_")) mysticLightCount++;
            else if (item.itemId.StartsWith("mystic_dark_")) mysticDarkCount++;
            else if (item.itemId.StartsWith("mythic_solar_")) solarCount++;
            else if (item.itemId.StartsWith("mythic_astral_")) astralCount++;

            if (item.tier == ItemTier.Legendary) legendaryCount++;
            else if (item.tier == ItemTier.Epic) epicCount++;
        }

        var sb = new StringBuilder();

        if (mysticLightCount >= 4)
        {
            result.damageBonus += 65;
            result.maxHealthBonus += 580;
            result.maxStaminaBonus += 25;
            result.defenseBonus += 32;
            result.moveSpeedBonus += 0.55f;
            sb.AppendLine(GameLocalization.T(
                "✦ Radiant Light Mystic (4/4): +65 ATK, +580 HP, +32 DEF, +25 STA, +0.55 SPD",
                "✦ เซตแสงลึกลับ (4/4): +65 ATK, +580 HP, +32 DEF, +25 STA, +0.55 ความเร็ว"));
        }
        else if (mysticLightCount >= 2)
        {
            result.damageBonus += 28;
            result.maxHealthBonus += 260;
            result.defenseBonus += 12;
            sb.AppendLine(GameLocalization.Tf(
                "✦ Radiant Light Mystic ({0}/4): +28 ATK, +260 HP, +12 DEF",
                "✦ เซตแสงลึกลับ ({0}/4): +28 ATK, +260 HP, +12 DEF", mysticLightCount));
        }

        if (mysticDarkCount >= 4)
        {
            result.damageBonus += 88;
            result.maxHealthBonus += 340;
            result.maxStaminaBonus += 55;
            result.defenseBonus += 16;
            result.moveSpeedBonus += 0.75f;
            sb.AppendLine(GameLocalization.T(
                "✦ Abyssal Dark Mystic (4/4): +88 ATK, +340 HP, +55 STA, +16 DEF, +0.75 SPD",
                "✦ เซตมืดลึกลับ (4/4): +88 ATK, +340 HP, +55 STA, +16 DEF, +0.75 ความเร็ว"));
        }
        else if (mysticDarkCount >= 2)
        {
            result.damageBonus += 38;
            result.maxStaminaBonus += 28;
            result.moveSpeedBonus += 0.25f;
            sb.AppendLine(GameLocalization.Tf(
                "✦ Abyssal Dark Mystic ({0}/4): +38 ATK, +28 STA, +0.25 SPD",
                "✦ เซตมืดลึกลับ ({0}/4): +38 ATK, +28 STA, +0.25 ความเร็ว", mysticDarkCount));
        }

        if (solarCount >= 4)
        {
            result.damageBonus += 40;
            result.maxHealthBonus += 360;
            result.defenseBonus += 18;
            result.moveSpeedBonus += 0.45f;
            sb.AppendLine(GameLocalization.T(
                "★ Solar Sovereign (4/4): +40 ATK, +360 HP, +18 DEF, +0.45 SPD",
                "★ เซ็ตอัศวินสุริยัน (4/4): +40 ATK, +360 HP, +18 DEF, +0.45 ความเร็ว"));
        }
        else if (solarCount >= 2)
        {
            result.damageBonus += 18;
            result.maxHealthBonus += 160;
            sb.AppendLine(GameLocalization.Tf(
                "★ Solar Sovereign ({0}/4): +18 ATK, +160 HP",
                "★ เซ็ตอัศวินสุริยัน ({0}/4): +18 ATK, +160 HP", solarCount));
        }

        if (astralCount >= 4)
        {
            result.damageBonus += 52;
            result.maxHealthBonus += 180;
            result.maxStaminaBonus += 40;
            result.moveSpeedBonus += 0.55f;
            sb.AppendLine(GameLocalization.T(
                "★ Astral Sovereign (4/4): +52 ATK, +180 HP, +40 STA, +0.55 SPD",
                "★ เซ็ตจอมเวทดารา (4/4): +52 ATK, +180 HP, +40 STA, +0.55 ความเร็ว"));
        }
        else if (astralCount >= 2)
        {
            result.damageBonus += 22;
            result.maxStaminaBonus += 20;
            sb.AppendLine(GameLocalization.Tf(
                "★ Astral Sovereign ({0}/4): +22 ATK, +20 STA",
                "★ เซ็ตจอมเวทดารา ({0}/4): +22 ATK, +20 STA", astralCount));
        }

        if (legendaryCount >= 4)
        {
            result.damageBonus += 24;
            result.maxHealthBonus += 220;
            result.defenseBonus += 10;
            sb.AppendLine(GameLocalization.T(
                "◆ Legendary Vanguard (4/4): +24 ATK, +220 HP, +10 DEF",
                "◆ เซ็ตผู้พิชิตตำนาน (4/4): +24 ATK, +220 HP, +10 DEF"));
        }
        else if (legendaryCount >= 2)
        {
            result.damageBonus += 10;
            result.maxHealthBonus += 90;
            sb.AppendLine(GameLocalization.Tf(
                "◆ Legendary Vanguard ({0}/4): +10 ATK, +90 HP",
                "◆ เซ็ตผู้พิชิตตำนาน ({0}/4): +10 ATK, +90 HP", legendaryCount));
        }

        if (epicCount >= 4)
        {
            result.damageBonus += 12;
            result.maxHealthBonus += 110;
            result.defenseBonus += 5;
            sb.AppendLine(GameLocalization.T(
                "● Epic Warlord (4/4): +12 ATK, +110 HP, +5 DEF",
                "● เซ็ตขุนศึกมหากาพย์ (4/4): +12 ATK, +110 HP, +5 DEF"));
        }
        else if (epicCount >= 2)
        {
            result.damageBonus += 5;
            result.maxHealthBonus += 45;
            sb.AppendLine(GameLocalization.Tf(
                "● Epic Warlord ({0}/4): +5 ATK, +45 HP",
                "● เซ็ตขุนศึกมหากาพย์ ({0}/4): +5 ATK, +45 HP", epicCount));
        }

        result.summaryText = sb.ToString().TrimEnd();
        return result;
    }
}
