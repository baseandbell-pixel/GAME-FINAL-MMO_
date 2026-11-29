#if UNITY_EDITOR
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// เครื่องมือสร้าง GameHUD_Canvas (Minimap ซ้ายบน + Player Status ขวาบน + Hotbar 1-7 ล่างกลาง)
/// ให้เป็น GameObject และ Prefab จริงที่เห็นและแก้ไขหน้าตาได้ทันทีใน Unity Editor
/// </summary>
public static class GameHUDBuilder
{
    private const string PrefabDir = "Assets/_Project/Ui/GameHUD";
    private const string PrefabPath = PrefabDir + "/GameHUD_Canvas.prefab";

    private static readonly Color ColGoldBorder = new Color32(200, 162, 72, 255);
    private static readonly Color ColGoldBright = new Color32(244, 208, 108, 255);
    private static readonly Color ColObsidian = new Color32(16, 20, 28, 240);
    private static readonly Color ColSlotDark = new Color32(22, 26, 36, 245);
    private static readonly Color ColMapPreviewBg = new Color32(26, 34, 44, 255);
    private static readonly Color ColBarTrack = new Color32(10, 13, 18, 255);
    private static readonly Color ColHpGreen = new Color32(52, 184, 106, 255);
    private static readonly Color ColStaCyan = new Color32(42, 168, 216, 255);
    private static readonly Color ColExpGold = new Color32(226, 183, 75, 255);
    private static readonly Color ColStatBanner = new Color32(62, 46, 16, 235);
    private static readonly Color ColSafeBg = new Color32(18, 60, 44, 240);
    private static readonly Color ColSafeText = new Color32(110, 231, 183, 255);

    [MenuItem("Tools/Game UI/Build Editable HUD (Status + Hotbar + Minimap)")]
    public static void BuildHudInSceneAndSavePrefab()
    {
        EnsureFolderExists("Assets/_Project", "Ui");
        EnsureFolderExists("Assets/_Project/Ui", "GameHUD");

        var existing = GameObject.Find("GameHUD_Canvas");
        if (existing != null)
            Undo.DestroyObjectImmediate(existing);

        TMP_FontAsset font = FindBestTmpFont();
        Sprite uiSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");

        var canvasGo = new GameObject("GameHUD_Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Undo.RegisterCreatedObjectUndo(canvasGo, "Build Editable Game HUD");
        canvasGo.layer = LayerMask.NameToLayer("UI");

        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;

        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        var binder = canvasGo.AddComponent<GameHUDBinder>();

        // 1. Minimap มุมซ้ายบน
        BuildMinimapPanel(canvasGo.transform, uiSprite, font,
            out GameObject minimapRoot, out RawImage minimapRaw, out RectTransform markerContainer,
            out Button worldMapBtn, out GameObject wpBanner, out TMP_Text wpTxt);

        // 2. Player Status มุมขวาบน
        BuildPlayerStatusPanel(canvasGo.transform, uiSprite, font,
            out Image portraitImg, out TMP_Text nameTxt, out TMP_Text lvlTxt,
            out Image hpFill, out TMP_Text hpTxt,
            out Image staFill, out TMP_Text staTxt,
            out Image expFill, out TMP_Text expTxt,
            out TMP_Text goldTxt,
            out GameObject statBanner, out TMP_Text statTxt,
            out GameObject safePill, out TMP_Text safePillTxt,
            out GameObject safeBanner, out TMP_Text safeBannerTxt);

        // 3. Hotbar 1-7 ล่างกลาง
        BuildHotbarPanel(canvasGo.transform, uiSprite, font,
            out Image wpnBorder, out Image wpnIcon, out TMP_Text wpnStatus,
            out GameHUDBinder.HotbarSlotView[] slots);

        // ผูก Reference ทั้งหมดลง Inspector อัตโนมัติ (ครบ 26 ค่า รวม Minimap)
        binder.EditorBindReferences(
            portraitImg, nameTxt, lvlTxt,
            hpFill, hpTxt,
            staFill, staTxt,
            expFill, expTxt,
            goldTxt,
            statBanner, statTxt,
            safePill, safePillTxt,
            safeBanner, safeBannerTxt,
            wpnBorder, wpnIcon, wpnStatus,
            slots,
            minimapRoot, minimapRaw, markerContainer,
            worldMapBtn, wpBanner, wpTxt);

        EditorUtility.SetDirty(binder);

        PrefabUtility.SaveAsPrefabAssetAndConnect(canvasGo, PrefabPath, InteractionMode.UserAction);
        Selection.activeGameObject = canvasGo;

        Debug.Log($"[GameHUDBuilder] สร้าง HUD Prefab ครบ 3 ส่วนสำเร็จที่: {PrefabPath}");
        EditorUtility.DisplayDialog("สร้าง HUD Prefab สำเร็จ",
            "สร้าง GameHUD_Canvas ครบทั้ง Minimap (ซ้ายบน), Player Status (ขวาบน) และ Hotbar 1-7 (ล่างกลาง) เรียบร้อยแล้ว\n\n" +
            "ไฟล์ Prefab: " + PrefabPath, "ตกลง");
    }

    private static void BuildMinimapPanel(
        Transform parent, Sprite uiSprite, TMP_FontAsset font,
        out GameObject minimapRoot, out RawImage minimapRaw, out RectTransform markerContainer,
        out Button worldMapBtn, out GameObject wpBannerGo, out TMP_Text wpTxt)
    {
        var outer = MakeImage(parent, "Minimap_Panel", ColGoldBorder, uiSprite, true);
        minimapRoot = outer.gameObject;
        var outerRt = outer.rectTransform;
        outerRt.anchorMin = outerRt.anchorMax = outerRt.pivot = new Vector2(0f, 1f);
        outerRt.anchoredPosition = new Vector2(20f, -20f);
        outerRt.sizeDelta = new Vector2(228f, 260f);

        var inner = MakeImage(outer.transform, "Panel_Background", ColObsidian, uiSprite, true);
        Stretch(inner.rectTransform, 2f);

        var viewportGo = new GameObject("Map_Viewport", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(RectMask2D));
        viewportGo.transform.SetParent(inner.transform, false);
        var vpImg = viewportGo.GetComponent<Image>();
        vpImg.color = ColBarTrack;
        var vpRt = (RectTransform)viewportGo.transform;
        PlaceTopLeft(vpRt, 6f, 6f, 212f, 212f);
        AddOutline(viewportGo, ColGoldBorder);

        var rawGo = new GameObject("RawImage_MapTexture", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
        rawGo.transform.SetParent(vpRt, false);
        minimapRaw = rawGo.GetComponent<RawImage>();
        minimapRaw.color = ColMapPreviewBg;
        minimapRaw.raycastTarget = false;
        Stretch(minimapRaw.rectTransform, 1f);

        var markerGo = new GameObject("Marker_Container", typeof(RectTransform));
        markerGo.transform.SetParent(vpRt, false);
        markerContainer = (RectTransform)markerGo.transform;
        Stretch(markerContainer, 2f);

        var compassBg = MakeImage(vpRt, "Badge_North", new Color32(16, 20, 28, 220), uiSprite, true);
        var cRt = compassBg.rectTransform;
        cRt.anchorMin = cRt.anchorMax = cRt.pivot = new Vector2(0.5f, 1f);
        cRt.anchoredPosition = new Vector2(0f, -4f);
        cRt.sizeDelta = new Vector2(22f, 18f);
        var nTxt = MakeTmp(compassBg.transform, "Text_N", "N", 11f, FontStyles.Bold, TextAlignmentOptions.Center, ColGoldBright, font);
        Stretch(nTxt.rectTransform, 0f);

        var wpImg = MakeImage(vpRt, "Banner_Waypoint", new Color32(12, 46, 36, 225), uiSprite, true);
        wpBannerGo = wpImg.gameObject;
        var wpRt = wpImg.rectTransform;
        wpRt.anchorMin = wpRt.anchorMax = wpRt.pivot = new Vector2(0.5f, 0f);
        wpRt.anchoredPosition = new Vector2(0f, 4f);
        wpRt.sizeDelta = new Vector2(180f, 20f);
        wpTxt = MakeTmp(wpImg.transform, "Text_Waypoint", "Waypoint: 0 m", 10.5f, FontStyles.Bold, TextAlignmentOptions.Center, ColSafeText, font);
        Stretch(wpTxt.rectTransform, 1f);
        wpBannerGo.SetActive(false);

        var btnImg = MakeImage(inner.transform, "Btn_WorldMap", ColSlotDark, uiSprite, true);
        PlaceTopLeft(btnImg.rectTransform, 6f, 224f, 212f, 26f);
        AddOutline(btnImg.gameObject, ColGoldBorder);
        worldMapBtn = btnImg.gameObject.AddComponent<Button>();
        worldMapBtn.targetGraphic = btnImg;

        var btnTxt = MakeTmp(btnImg.transform, "Text_WorldMap", "[M] World Map", 12f, FontStyles.Bold, TextAlignmentOptions.Center, ColGoldBright, font);
        Stretch(btnTxt.rectTransform, 2f);
    }

    private static void BuildPlayerStatusPanel(
        Transform parent, Sprite uiSprite, TMP_FontAsset font,
        out Image portraitImg, out TMP_Text nameTxt, out TMP_Text lvlTxt,
        out Image hpFill, out TMP_Text hpTxt,
        out Image staFill, out TMP_Text staTxt,
        out Image expFill, out TMP_Text expTxt,
        out TMP_Text goldTxt,
        out GameObject statBannerGo, out TMP_Text statTxt,
        out GameObject safePillGo, out TMP_Text safePillTxt,
        out GameObject safeBannerGo, out TMP_Text safeBannerTxt)
    {
        var outer = MakeImage(parent, "PlayerStatus_Panel", ColGoldBorder, uiSprite, true);
        var outerRt = outer.rectTransform;
        outerRt.anchorMin = outerRt.anchorMax = outerRt.pivot = new Vector2(1f, 1f);
        outerRt.anchoredPosition = new Vector2(-20f, -20f);
        outerRt.sizeDelta = new Vector2(430f, 176f);

        var inner = MakeImage(outer.transform, "Panel_Background", ColObsidian, uiSprite, true);
        Stretch(inner.rectTransform, 2f);

        var portraitBorder = MakeImage(inner.transform, "Portrait_Frame", ColGoldBorder, uiSprite, true);
        PlaceTopLeft(portraitBorder.rectTransform, 12f, 12f, 84f, 84f);

        var portraitBg = MakeImage(portraitBorder.transform, "Portrait_Bg", ColSlotDark, null, false);
        Stretch(portraitBg.rectTransform, 2f);

        portraitImg = MakeImage(portraitBg.transform, "Img_Portrait", new Color(0.85f, 0.88f, 0.92f, 1f), null, false);
        portraitImg.preserveAspect = true;
        Stretch(portraitImg.rectTransform, 2f);

        var lvlBadge = MakeImage(portraitBorder.transform, "Badge_Level", new Color32(18, 20, 26, 235), null, false);
        PlaceTopLeft(lvlBadge.rectTransform, 2f, 62f, 80f, 20f);
        lvlTxt = MakeTmp(lvlBadge.transform, "Text_Level", "Lv. 1", 12f, FontStyles.Bold, TextAlignmentOptions.Center, ColGoldBright, font);
        Stretch(lvlTxt.rectTransform, 1f);

        nameTxt = MakeTmp(inner.transform, "Text_PlayerName", "Player", 16f, FontStyles.Bold, TextAlignmentOptions.Left, Color.white, font);
        PlaceTopLeft(nameTxt.rectTransform, 108f, 12f, 186f, 24f);

        var pillImg = MakeImage(inner.transform, "Pill_SafeZone", ColSafeBg, uiSprite, true);
        PlaceTopLeft(pillImg.rectTransform, 300f, 12f, 114f, 22f);
        AddOutline(pillImg.gameObject, ColSafeText);
        safePillGo = pillImg.gameObject;
        safePillTxt = MakeTmp(pillImg.transform, "Text_SafeZonePill", "● SAFE ZONE", 10.5f, FontStyles.Bold, TextAlignmentOptions.Center, ColSafeText, font);
        Stretch(safePillTxt.rectTransform, 2f);

        BuildFilledBar(inner.transform, "Bar_HP", 108f, 41f, 306f, 21f, ColHpGreen, "HP  100 / 100", 12f, uiSprite, font, out hpFill, out hpTxt);
        BuildFilledBar(inner.transform, "Bar_Stamina", 108f, 66f, 306f, 19f, ColStaCyan, "STA  100 / 100", 11.5f, uiSprite, font, out staFill, out staTxt);
        BuildFilledBar(inner.transform, "Bar_EXP", 108f, 90f, 198f, 16f, ColExpGold, "EXP  0 / 100", 10f, uiSprite, font, out expFill, out expTxt);

        goldTxt = MakeTmp(inner.transform, "Text_Gold", "0 G", 14f, FontStyles.Bold, TextAlignmentOptions.Right, ColGoldBright, font);
        PlaceTopLeft(goldTxt.rectTransform, 310f, 87f, 104f, 22f);

        var statImg = MakeImage(inner.transform, "Banner_StatPoints", ColStatBanner, uiSprite, true);
        PlaceTopLeft(statImg.rectTransform, 12f, 114f, 402f, 24f);
        AddOutline(statImg.gameObject, ColGoldBorder);
        statBannerGo = statImg.gameObject;
        statTxt = MakeTmp(statImg.transform, "Text_StatPoints", "+0 Stat Point(s) Available! Press [I] to Upgrade", 11.5f, FontStyles.Bold, TextAlignmentOptions.Left, ColGoldBright, font);
        PlaceTopLeft(statTxt.rectTransform, 10f, 2f, 382f, 20f);

        var safeImg = MakeImage(inner.transform, "Banner_SafeZone", ColSafeBg, uiSprite, true);
        PlaceTopLeft(safeImg.rectTransform, 12f, 142f, 402f, 22f);
        AddOutline(safeImg.gameObject, ColSafeText);
        safeBannerGo = safeImg.gameObject;
        safeBannerTxt = MakeTmp(safeImg.transform, "Text_SafeZoneBanner", "SAFE ZONE  •  Combat Disabled", 11.5f, FontStyles.Bold, TextAlignmentOptions.Left, ColSafeText, font);
        PlaceTopLeft(safeBannerTxt.rectTransform, 10f, 1f, 382f, 20f);
    }

    private static void BuildHotbarPanel(
        Transform parent, Sprite uiSprite, TMP_FontAsset font,
        out Image wpnBorder, out Image wpnIcon, out TMP_Text wpnStatus,
        out GameHUDBinder.HotbarSlotView[] slots)
    {
        var outer = MakeImage(parent, "Hotbar_Panel", ColGoldBorder, uiSprite, true);
        var outerRt = outer.rectTransform;
        outerRt.anchorMin = outerRt.anchorMax = outerRt.pivot = new Vector2(0.5f, 0f);
        outerRt.anchoredPosition = new Vector2(0f, 18f);
        outerRt.sizeDelta = new Vector2(560f, 86f);

        var inner = MakeImage(outer.transform, "Panel_Background", ColObsidian, uiSprite, true);
        Stretch(inner.rectTransform, 2f);

        const float slotSize = 68f;
        const float gap = 10f;
        const float startX = 10f;
        const float startY = 7f;

        wpnBorder = MakeImage(inner.transform, "Slot_Weapon_1", ColGoldBorder, uiSprite, true);
        PlaceTopLeft(wpnBorder.rectTransform, startX, startY, slotSize, slotSize);

        var wpnBg = MakeImage(wpnBorder.transform, "Bg", ColSlotDark, uiSprite, true);
        Stretch(wpnBg.rectTransform, 2f);

        var wpnKey = MakeTmp(wpnBg.transform, "Text_Key", "1", 11f, FontStyles.Bold, TextAlignmentOptions.TopLeft, ColGoldBright, font);
        PlaceTopLeft(wpnKey.rectTransform, 5f, 3f, 20f, 16f);

        wpnIcon = MakeImage(wpnBg.transform, "Img_WeaponIcon", new Color(0.85f, 0.88f, 0.94f, 0.9f), null, false);
        wpnIcon.preserveAspect = true;
        wpnIcon.raycastTarget = false;
        PlaceTopLeft(wpnIcon.rectTransform, 14f, 11f, 36f, 36f);

        wpnStatus = MakeTmp(wpnBg.transform, "Text_Status", "SAFE", 10f, FontStyles.Bold, TextAlignmentOptions.Bottom, ColSafeText, font);
        PlaceTopLeft(wpnStatus.rectTransform, 2f, 46f, 60f, 16f);

        slots = new GameHUDBinder.HotbarSlotView[InventoryManager.HotbarCapacity];
        for (int i = 0; i < InventoryManager.HotbarCapacity; i++)
        {
            float sx = startX + (i + 1) * (slotSize + gap);
            var border = MakeImage(inner.transform, $"Slot_Hotbar_{i + 2}", ColGoldBorder, uiSprite, true);
            PlaceTopLeft(border.rectTransform, sx, startY, slotSize, slotSize);

            var bg = MakeImage(border.transform, "Bg", ColSlotDark, uiSprite, true);
            Stretch(bg.rectTransform, 2f);

            var btn = bg.gameObject.AddComponent<Button>();
            btn.targetGraphic = bg;

            var keyTxt = MakeTmp(bg.transform, "Text_Key", (i + 2).ToString(), 11f, FontStyles.Bold, TextAlignmentOptions.TopLeft, new Color(0.75f, 0.78f, 0.85f), font);
            PlaceTopLeft(keyTxt.rectTransform, 5f, 3f, 20f, 16f);

            var icon = MakeImage(bg.transform, "Img_Icon", Color.white, null, false);
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            PlaceTopLeft(icon.rectTransform, 12f, 12f, 40f, 40f);
            icon.gameObject.SetActive(false);

            var qtyTxt = MakeTmp(bg.transform, "Text_Qty", "", 12f, FontStyles.Bold, TextAlignmentOptions.BottomRight, ColGoldBright, font);
            PlaceTopLeft(qtyTxt.rectTransform, 4f, 44f, 56f, 18f);

            slots[i] = new GameHUDBinder.HotbarSlotView
            {
                button = btn,
                borderImage = border,
                backgroundImage = bg,
                iconImage = icon,
                keyText = keyTxt,
                qtyText = qtyTxt
            };
        }
    }

    private static void BuildFilledBar(
        Transform parent, string name, float x, float y, float w, float h,
        Color fillColor, string defaultLabel, float fontSize, Sprite uiSprite, TMP_FontAsset font,
        out Image fillImg, out TMP_Text valueTxt)
    {
        var track = MakeImage(parent, name, ColBarTrack, uiSprite, true);
        PlaceTopLeft(track.rectTransform, x, y, w, h);
        AddOutline(track.gameObject, new Color32(48, 56, 70, 255));

        fillImg = MakeImage(track.transform, "Fill", fillColor, uiSprite, false);
        fillImg.type = Image.Type.Filled;
        fillImg.fillMethod = Image.FillMethod.Horizontal;
        fillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
        fillImg.fillAmount = 0.75f;
        fillImg.raycastTarget = false;
        Stretch(fillImg.rectTransform, 1.5f);

        valueTxt = MakeTmp(track.transform, "Text_Value", defaultLabel, fontSize, FontStyles.Bold, TextAlignmentOptions.Center, Color.white, font);
        Stretch(valueTxt.rectTransform, 1f);
    }

    private static Image MakeImage(Transform parent, string name, Color color, Sprite sprite, bool sliced)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        if (sprite != null)
        {
            img.sprite = sprite;
            img.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
        }
        return img;
    }

    private static TMP_Text MakeTmp(Transform parent, string name, string text, float size, FontStyles style,
        TextAlignmentOptions align, Color color, TMP_FontAsset font)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.text = text;
        t.fontSize = size;
        t.fontStyle = style;
        t.alignment = align;
        t.color = color;
        t.raycastTarget = false;
        t.overflowMode = TextOverflowModes.Ellipsis;
        return t;
    }

    private static void AddOutline(GameObject go, Color color)
    {
        var ol = go.AddComponent<Outline>();
        ol.effectColor = color;
        ol.effectDistance = new Vector2(1f, -1f);
    }

    private static void PlaceTopLeft(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
    }

    private static void Stretch(RectTransform rt, float pad)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(pad, pad);
        rt.offsetMax = new Vector2(-pad, -pad);
    }

    private static void EnsureFolderExists(string parentPath, string childName)
    {
        string full = parentPath + "/" + childName;
        if (!AssetDatabase.IsValidFolder(full))
            AssetDatabase.CreateFolder(parentPath, childName);
    }

    private static TMP_FontAsset FindBestTmpFont()
    {
        string[] guids = AssetDatabase.FindAssets("t:TMP_FontAsset", new[] { "Assets/Fonts", "Assets/_Project" });
        foreach (string g in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(g);
            var asset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (asset != null) return asset;
        }
        return TMP_Settings.defaultFontAsset;
    }
}
#endif