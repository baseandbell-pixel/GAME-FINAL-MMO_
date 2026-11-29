#if UNITY_EDITOR
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class ExtendedHUDBuilder
{
    private const string RootDir = "Assets/_Project/Ui/ExtendedHUD";
    private const string CanvasPrefabPath = RootDir + "/ExtendedHUD_Canvas.prefab";
    private const string MonsterPrefabPath = RootDir + "/MonsterOverheadHP.prefab";

    private static readonly Color ColGoldBorder = new Color32(200, 162, 72, 255);
    private static readonly Color ColGoldBright = new Color32(244, 208, 108, 255);
    private static readonly Color ColObsidian = new Color32(16, 20, 28, 232);
    private static readonly Color ColHeader = new Color32(24, 29, 40, 248);
    private static readonly Color ColCard = new Color32(22, 26, 36, 240);
    private static readonly Color ColTrack = new Color32(10, 13, 18, 255);
    private static readonly Color ColBossRed = new Color32(214, 48, 52, 255);
    private static readonly Color ColMonsterRed = new Color32(226, 68, 68, 255);
    private static readonly Color ColPartyGreen = new Color32(52, 196, 118, 255);
    private static readonly Color ColJade = new Color32(110, 231, 183, 255);
    private static readonly Color ColTextMuted = new Color32(158, 168, 184, 255);
    private static readonly Color ColOutline = new Color32(52, 60, 76, 255);

    [MenuItem("Tools/Game UI/Build Extended HUD (Boss + Party + Chat + Quest + Controls)")]
    public static void BuildAll()
    {
        EnsureFolderExists("Assets/_Project", "Ui");
        EnsureFolderExists("Assets/_Project/Ui", "ExtendedHUD");

        TMP_FontAsset font = FindBestTmpFont();
        Sprite uiSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        Sprite flatSprite = GetOrCreateFlatWhiteSprite();

        MonsterOverheadHPBar monsterPrefabAsset = BuildMonsterOverheadPrefab(uiSprite, flatSprite, font);
        BuildExtendedCanvas(uiSprite, flatSprite, font, monsterPrefabAsset);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        EditorUtility.DisplayDialog("สร้าง Extended HUD สำเร็จ",
            "อัปเดต Prefab เรียบร้อยแล้ว:\n" +
            "- สร้าง FlatWhite.png ให้หลอดเลือดลดตามค่าจริง + ขอบตรงคมสวย\n" +
            "- ป้าย [E] Interaction Prompt + ป้าย Safe/Boss Zone กลางล่าง\n" +
            "- ผูก Binder ครบทุกตัวอัตโนมัติ", "ตกลง");
    }

    private static void BuildExtendedCanvas(Sprite uiSprite, Sprite flatSprite, TMP_FontAsset font, MonsterOverheadHPBar monsterPrefabAsset)
    {
        var existing = GameObject.Find("ExtendedHUD_Canvas");
        if (existing != null)
            Undo.DestroyObjectImmediate(existing);

        var canvasGo = new GameObject("ExtendedHUD_Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Undo.RegisterCreatedObjectUndo(canvasGo, "Build Extended HUD");
        canvasGo.layer = LayerMask.NameToLayer("UI");

        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 15;

        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        var ctrl = canvasGo.AddComponent<ExtendedHUDController>();

        var bossRefs = BuildBossPanel(canvasGo.transform, uiSprite, flatSprite, font);
        var partyRefs = BuildPartyPanel(canvasGo.transform, uiSprite, flatSprite, font);
        var chatRefs = BuildWorldChatPanel(canvasGo.transform, uiSprite, font);
        var questRefs = BuildQuestPanel(canvasGo.transform, uiSprite, font);
        var controlsRefs = BuildControlsPanels(canvasGo.transform, uiSprite, font);
        var zoneRefs = BuildZoneBanner(canvasGo.transform, uiSprite, font);
        var interactRefs = BuildInteractionPrompt(canvasGo.transform, uiSprite, font);

        ctrl.EditorBindAll(bossRefs, partyRefs, chatRefs, questRefs, controlsRefs, zoneRefs, interactRefs, font);
        EditorUtility.SetDirty(ctrl);

        var monsterBinder = canvasGo.AddComponent<MonsterAndBossHUDBinder>();
        if (monsterPrefabAsset != null)
        {
            var so = new SerializedObject(monsterBinder);
            var prop = so.FindProperty("monsterOverheadPrefab");
            if (prop != null)
            {
                prop.objectReferenceValue = monsterPrefabAsset;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }
        EditorUtility.SetDirty(monsterBinder);

        canvasGo.AddComponent<PartyLiveBinder>();
        canvasGo.AddComponent<WorldChatLiveBinder>();

        PrefabUtility.SaveAsPrefabAssetAndConnect(canvasGo, CanvasPrefabPath, InteractionMode.UserAction);
        Selection.activeGameObject = canvasGo;
    }

    private static ExtendedHUDController.BossPanelRefs BuildBossPanel(Transform parent, Sprite uiSprite, Sprite flatSprite, TMP_FontAsset font)
    {
        var refs = new ExtendedHUDController.BossPanelRefs();

        var rootGo = new GameObject("BossHealth_Panel", typeof(RectTransform));
        rootGo.transform.SetParent(parent, false);
        refs.root = rootGo;
        var rootRt = (RectTransform)rootGo.transform;
        rootRt.anchorMin = rootRt.anchorMax = rootRt.pivot = new Vector2(0.5f, 1f);
        rootRt.anchoredPosition = new Vector2(0f, -14f);
        rootRt.sizeDelta = new Vector2(720f, 98f);

        var titleBorder = MakeImage(rootRt, "BossTitle_Box", ColGoldBorder, uiSprite, true);
        var tbRt = titleBorder.rectTransform;
        tbRt.anchorMin = tbRt.anchorMax = tbRt.pivot = new Vector2(0.5f, 1f);
        tbRt.anchoredPosition = Vector2.zero;
        tbRt.sizeDelta = new Vector2(420f, 48f);

        var titleBg = MakeImage(titleBorder.transform, "Bg", new Color32(42, 26, 16, 245), uiSprite, true);
        Stretch(titleBg.rectTransform, 2f);

        var badge = MakeImage(titleBg.transform, "BossIcon_Badge", ColGoldBorder, uiSprite, true);
        PlaceTopLeft(badge.rectTransform, 10f, 8f, 28f, 28f);
        var badgeTxt = MakeTmp(badge.transform, "IconTxt", "B", 15f, FontStyles.Bold, TextAlignmentOptions.Center, Color.black, font);
        Stretch(badgeTxt.rectTransform, 0f);

        refs.infoTagText = MakeTmp(titleBg.transform, "Text_BossInfo", "Lv.25 World Boss  •  ATK 50  •  DEF 15", 11.5f, FontStyles.Bold, TextAlignmentOptions.Left, ColGoldBright, font);
        PlaceTopLeft(refs.infoTagText.rectTransform, 46f, 4f, 360f, 16f);

        refs.bossNameText = MakeTmp(titleBg.transform, "Text_BossName", "Sovereign Golem", 18f, FontStyles.Bold, TextAlignmentOptions.Left, Color.white, font);
        PlaceTopLeft(refs.bossNameText.rectTransform, 46f, 20f, 360f, 22f);

        var hpTagBg = MakeImage(rootRt, "Tag_BossHP", new Color32(16, 20, 28, 220), uiSprite, true);
        PlaceTopLeft(hpTagBg.rectTransform, 0f, 52f, 200f, 20f);
        refs.hpValueText = MakeTmp(hpTagBg.transform, "Text_HPValue", "2,200 / 2,200", 12.5f, FontStyles.Bold, TextAlignmentOptions.Left, Color.white, font);
        PlaceTopLeft(refs.hpValueText.rectTransform, 8f, 1f, 184f, 18f);

        var rewardBg = MakeImage(rootRt, "Tag_BossReward", new Color32(16, 20, 28, 220), uiSprite, true);
        PlaceTopLeft(rewardBg.rectTransform, 440f, 52f, 280f, 20f);
        refs.rewardTagText = MakeTmp(rewardBg.transform, "Text_RewardInfo", "Co-op 1x  •  Boss Chest", 11.5f, FontStyles.Bold, TextAlignmentOptions.Right, ColGoldBright, font);
        PlaceTopLeft(refs.rewardTagText.rectTransform, 8f, 1f, 264f, 18f);

        var barBorder = MakeImage(rootRt, "BossHP_BarBorder", ColGoldBorder, null, false);
        PlaceTopLeft(barBorder.rectTransform, 0f, 75f, 720f, 20f);

        var track = MakeImage(barBorder.transform, "Track", ColTrack, null, false);
        Stretch(track.rectTransform, 2f);

        refs.hpFillImage = MakeImage(track.transform, "Fill_BossHP", ColBossRed, flatSprite, false);
        refs.hpFillImage.type = Image.Type.Filled;
        refs.hpFillImage.fillMethod = Image.FillMethod.Horizontal;
        refs.hpFillImage.fillOrigin = (int)Image.OriginHorizontal.Left;
        refs.hpFillImage.fillAmount = 0.72f;
        refs.hpFillImage.raycastTarget = false;
        Stretch(refs.hpFillImage.rectTransform, 1f);
        AddBarGloss(track.transform);

        return refs;
    }

    private static ExtendedHUDController.PartyPanelRefs BuildPartyPanel(Transform parent, Sprite uiSprite, Sprite flatSprite, TMP_FontAsset font)
    {
        var refs = new ExtendedHUDController.PartyPanelRefs();

        var outer = MakeImage(parent, "Party_Panel", ColGoldBorder, uiSprite, true);
        refs.root = outer.gameObject;
        var rt = outer.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 0.5f);
        rt.anchoredPosition = new Vector2(20f, 40f);
        rt.sizeDelta = new Vector2(276f, 224f);

        var inner = MakeImage(outer.transform, "Panel_Background", ColObsidian, uiSprite, true);
        Stretch(inner.rectTransform, 2f);

        var header = MakeImage(inner.transform, "Party_Header", ColHeader, uiSprite, true);
        PlaceTopLeft(header.rectTransform, 0f, 0f, 272f, 28f);
        var title = MakeTmp(header.transform, "Text_PartyTitle", "PARTY  [P]", 13f, FontStyles.Bold, TextAlignmentOptions.Left, ColGoldBright, font);
        PlaceTopLeft(title.rectTransform, 10f, 4f, 250f, 20f);

        string[] sampleNames =
        {
            "<color=#F4D06C>[L]</color> Lv.20 Player <color=#9AA4B8>(You)</color>",
            "Lv.23 Teammate_A <color=#9AA4B8>(9m)</color>",
            "Lv.19 Teammate_B <color=#9AA4B8>(14m)</color>",
            "Lv.21 Teammate_C <color=#9AA4B8>(22m)</color>"
        };
        float[] sampleFills = { 1.0f, 0.65f, 0.85f, 0.45f };
        string[] sampleHps = { "450 / 450", "290 / 450", "340 / 400", "180 / 400" };

        refs.members = new ExtendedHUDController.PartyMemberView[4];
        for (int i = 0; i < 4; i++)
        {
            float y = 34f + i * 46f;
            var card = MakeImage(inner.transform, $"PartyMember_{i + 1}", ColCard, uiSprite, true);
            PlaceTopLeft(card.rectTransform, 6f, y, 260f, 42f);
            AddOutline(card.gameObject, ColOutline);

            var nameTxt = MakeTmp(card.transform, "Text_Name", sampleNames[i], 11.5f, FontStyles.Bold, TextAlignmentOptions.Left, Color.white, font);
            PlaceTopLeft(nameTxt.rectTransform, 8f, 3f, 244f, 16f);

            var track = MakeImage(card.transform, "Bar_HP", ColTrack, null, false);
            PlaceTopLeft(track.rectTransform, 8f, 22f, 244f, 15f);
            AddOutline(track.gameObject, ColOutline);

            var fill = MakeImage(track.transform, "Fill", ColPartyGreen, flatSprite, false);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = (int)Image.OriginHorizontal.Left;
            fill.fillAmount = sampleFills[i];
            fill.raycastTarget = false;
            Stretch(fill.rectTransform, 1f);
            AddBarGloss(track.transform);

            var hpTxt = MakeTmp(track.transform, "Text_HP", sampleHps[i], 10f, FontStyles.Bold, TextAlignmentOptions.Center, Color.white, font);
            Stretch(hpTxt.rectTransform, 0f);

            refs.members[i] = new ExtendedHUDController.PartyMemberView
            {
                root = card.gameObject,
                nameText = nameTxt,
                hpFillImage = fill,
                hpValueText = hpTxt
            };
        }

        return refs;
    }

    private static ExtendedHUDController.ChatPanelRefs BuildWorldChatPanel(Transform parent, Sprite uiSprite, TMP_FontAsset font)
    {
        var refs = new ExtendedHUDController.ChatPanelRefs();

        var outer = MakeImage(parent, "WorldChat_Panel", ColGoldBorder, uiSprite, true);
        refs.root = outer.gameObject;
        var rt = outer.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 0f);
        rt.anchoredPosition = new Vector2(20f, 18f);
        rt.sizeDelta = new Vector2(440f, 224f);

        var inner = MakeImage(outer.transform, "Panel_Background", ColObsidian, uiSprite, true);
        Stretch(inner.rectTransform, 2f);

        var header = MakeImage(inner.transform, "Chat_Header", ColHeader, uiSprite, true);
        PlaceTopLeft(header.rectTransform, 0f, 0f, 436f, 28f);

        var title = MakeTmp(header.transform, "Text_ChatTitle", "WORLD CHAT", 12.5f, FontStyles.Bold, TextAlignmentOptions.Left, ColGoldBright, font);
        PlaceTopLeft(title.rectTransform, 10f, 4f, 160f, 20f);

        var hint = MakeTmp(header.transform, "Text_ChatHint", "กด [Enter] เพื่อพิมพ์", 11f, FontStyles.Normal, TextAlignmentOptions.Right, ColTextMuted, font);
        PlaceTopLeft(hint.rectTransform, 220f, 5f, 206f, 18f);

        var scrollGo = new GameObject("Chat_ScrollView", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
        scrollGo.transform.SetParent(inner.transform, false);
        var scrollImg = scrollGo.GetComponent<Image>();
        scrollImg.color = new Color32(12, 15, 22, 190);
        var scrollRt = (RectTransform)scrollGo.transform;
        PlaceTopLeft(scrollRt, 6f, 32f, 424f, 146f);

        var contentGo = new GameObject("Chat_Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        contentGo.transform.SetParent(scrollRt, false);
        var contentRt = (RectTransform)contentGo.transform;
        contentRt.anchorMin = new Vector2(0f, 1f);
        contentRt.anchorMax = new Vector2(1f, 1f);
        contentRt.pivot = new Vector2(0.5f, 1f);
        contentRt.anchoredPosition = Vector2.zero;
        contentRt.sizeDelta = new Vector2(0f, 0f);

        var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(8, 8, 6, 6);
        vlg.spacing = 4f;
        vlg.childAlignment = TextAnchor.UpperLeft;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        var csf = contentGo.GetComponent<ContentSizeFitter>();
        csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var scroll = scrollGo.GetComponent<ScrollRect>();
        scroll.viewport = scrollRt;
        scroll.content = contentRt;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 28f;

        CreateSampleChatLine(contentRt, "<color=#6EE7B7>[System]</color> ยินดีต้อนรับสู่แชทโลก!", font);

        var inputGo = new GameObject("Input_ChatMessage", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(TMP_InputField));
        inputGo.transform.SetParent(inner.transform, false);
        var inputBg = inputGo.GetComponent<Image>();
        inputBg.color = ColTrack;
        if (uiSprite != null) { inputBg.sprite = uiSprite; inputBg.type = Image.Type.Sliced; }
        AddOutline(inputGo, ColOutline);
        PlaceTopLeft((RectTransform)inputGo.transform, 6f, 184f, 348f, 30f);

        var textArea = new GameObject("Text Area", typeof(RectTransform), typeof(RectMask2D));
        textArea.transform.SetParent(inputGo.transform, false);
        var taRt = (RectTransform)textArea.transform;
        taRt.anchorMin = Vector2.zero;
        taRt.anchorMax = Vector2.one;
        taRt.offsetMin = new Vector2(8f, 3f);
        taRt.offsetMax = new Vector2(-8f, -3f);

        var placeholder = MakeTmp(taRt, "Placeholder", "พิมพ์ข้อความแชทโลก...", 12f, FontStyles.Italic, TextAlignmentOptions.Left, ColTextMuted, font);
        Stretch(placeholder.rectTransform, 0f);

        var inputText = MakeTmp(taRt, "Text", "", 12.5f, FontStyles.Normal, TextAlignmentOptions.Left, Color.white, font);
        Stretch(inputText.rectTransform, 0f);

        var inputField = inputGo.GetComponent<TMP_InputField>();
        inputField.textViewport = taRt;
        inputField.textComponent = inputText;
        inputField.placeholder = placeholder;
        if (font != null) inputField.fontAsset = font;
        inputField.characterLimit = 120;

        var sendImg = MakeImage(inner.transform, "Btn_SendChat", ColGoldBorder, uiSprite, true);
        PlaceTopLeft(sendImg.rectTransform, 360f, 184f, 70f, 30f);
        var sendBtn = sendImg.gameObject.AddComponent<Button>();
        sendBtn.targetGraphic = sendImg;
        var sendTxt = MakeTmp(sendImg.transform, "Text_Send", "ส่ง", 13f, FontStyles.Bold, TextAlignmentOptions.Center, Color.black, font);
        Stretch(sendTxt.rectTransform, 0f);

        refs.scrollRect = scroll;
        refs.contentRoot = contentRt;
        refs.inputField = inputField;
        refs.sendButton = sendBtn;
        return refs;
    }

    private static void CreateSampleChatLine(Transform parent, string text, TMP_FontAsset font)
    {
        var go = new GameObject("SampleLine", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var tmp = go.GetComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.text = text;
        tmp.fontSize = 12.5f;
        tmp.color = new Color32(235, 240, 248, 255);
        tmp.raycastTarget = false;
    }

    private static ExtendedHUDController.QuestPanelRefs BuildQuestPanel(Transform parent, Sprite uiSprite, TMP_FontAsset font)
    {
        var refs = new ExtendedHUDController.QuestPanelRefs();

        var outer = MakeImage(parent, "QuestTracker_Panel", ColGoldBorder, uiSprite, true);
        refs.root = outer.gameObject;
        var rt = outer.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0.5f);
        rt.anchoredPosition = new Vector2(-20f, 30f);
        rt.sizeDelta = new Vector2(304f, 260f);

        var inner = MakeImage(outer.transform, "Panel_Background", ColObsidian, uiSprite, true);
        Stretch(inner.rectTransform, 2f);

        var header = MakeImage(inner.transform, "Quest_Header", ColHeader, uiSprite, true);
        PlaceTopLeft(header.rectTransform, 0f, 0f, 300f, 30f);

        var title = MakeTmp(header.transform, "Text_QuestHeader", "ACTIVE QUESTS", 13f, FontStyles.Bold, TextAlignmentOptions.Left, ColGoldBright, font);
        PlaceTopLeft(title.rectTransform, 10f, 5f, 230f, 20f);

        var collapseImg = MakeImage(header.transform, "Btn_ToggleQuest", ColCard, uiSprite, true);
        PlaceTopLeft(collapseImg.rectTransform, 268f, 4f, 24f, 22f);
        AddOutline(collapseImg.gameObject, ColGoldBorder);
        refs.toggleCollapseButton = collapseImg.gameObject.AddComponent<Button>();
        refs.toggleCollapseButton.targetGraphic = collapseImg;
        refs.toggleButtonText = MakeTmp(collapseImg.transform, "Text_Toggle", "−", 14f, FontStyles.Bold, TextAlignmentOptions.Center, ColGoldBright, font);
        Stretch(refs.toggleButtonText.rectTransform, 0f);

        var bodyGo = new GameObject("Quest_ListBody", typeof(RectTransform));
        bodyGo.transform.SetParent(inner.transform, false);
        refs.listBody = bodyGo;
        PlaceTopLeft((RectTransform)bodyGo.transform, 0f, 32f, 300f, 224f);

        refs.rows = new ExtendedHUDController.QuestRowView[3];
        for (int i = 0; i < 3; i++)
        {
            float y = 4f + i * 72f;
            var card = MakeImage(bodyGo.transform, $"QuestItem_{i + 1}", ColCard, uiSprite, true);
            PlaceTopLeft(card.rectTransform, 8f, y, 284f, 66f);
            AddOutline(card.gameObject, ColOutline);

            var stripe = MakeImage(card.transform, "AccentStripe", ColGoldBorder, null, false);
            PlaceTopLeft(stripe.rectTransform, 0f, 0f, 4f, 66f);

            var qTitle = MakeTmp(card.transform, "Text_Title", "", 12.5f, FontStyles.Bold, TextAlignmentOptions.Left, ColGoldBright, font);
            PlaceTopLeft(qTitle.rectTransform, 10f, 5f, 266f, 18f);

            var qProgress = MakeTmp(card.transform, "Text_Progress", "", 11.5f, FontStyles.Normal, TextAlignmentOptions.Left, Color.white, font);
            PlaceTopLeft(qProgress.rectTransform, 10f, 25f, 266f, 18f);

            var qReward = MakeTmp(card.transform, "Text_Reward", "", 10.5f, FontStyles.Bold, TextAlignmentOptions.Left, ColJade, font);
            PlaceTopLeft(qReward.rectTransform, 10f, 44f, 266f, 16f);

            refs.rows[i] = new ExtendedHUDController.QuestRowView
            {
                root = card.gameObject,
                titleText = qTitle,
                progressText = qProgress,
                rewardText = qReward
            };
        }

        return refs;
    }

    private static ExtendedHUDController.ControlsPanelRefs BuildControlsPanels(Transform parent, Sprite uiSprite, TMP_FontAsset font)
    {
        var refs = new ExtendedHUDController.ControlsPanelRefs();

        var barBorder = MakeImage(parent, "ControlsMini_Panel", ColGoldBorder, uiSprite, true);
        refs.miniBarRoot = barBorder.gameObject;
        var barRt = barBorder.rectTransform;
        barRt.anchorMin = barRt.anchorMax = barRt.pivot = new Vector2(1f, 0f);
        barRt.anchoredPosition = new Vector2(-20f, 18f);
        barRt.sizeDelta = new Vector2(416f, 68f);

        var barBg = MakeImage(barBorder.transform, "Panel_Background", ColObsidian, uiSprite, true);
        Stretch(barBg.rectTransform, 2f);

        var quickTxt = MakeTmp(barBg.transform, "Text_QuickKeys",
            "[1] ชัก/เก็บดาบ  |  [LMB/R] โจมตี  |  [F] ป้องกัน/ปัดป้อง\n" +
            "[E] คุยร้าน/เก็บของ  |  [I] กระเป๋า  |  [M] แผนที่  |  [P] ปาร์ตี้",
            11f, FontStyles.Normal, TextAlignmentOptions.Left, new Color32(220, 226, 236, 255), font);
        PlaceTopLeft(quickTxt.rectTransform, 10f, 6f, 304f, 52f);

        var openBtnImg = MakeImage(barBg.transform, "Btn_OpenControlsGuide", ColHeader, uiSprite, true);
        PlaceTopLeft(openBtnImg.rectTransform, 320f, 12f, 86f, 40f);
        AddOutline(openBtnImg.gameObject, ColGoldBorder);
        refs.openGuideButton = openBtnImg.gameObject.AddComponent<Button>();
        refs.openGuideButton.targetGraphic = openBtnImg;
        var openTxt = MakeTmp(openBtnImg.transform, "Text_Btn", "[H]\nวิธีเล่น", 11.5f, FontStyles.Bold, TextAlignmentOptions.Center, ColGoldBright, font);
        Stretch(openTxt.rectTransform, 2f);

        var modalBorder = MakeImage(parent, "ControlsGuide_Modal", ColGoldBorder, uiSprite, true);
        refs.fullGuideModal = modalBorder.gameObject;
        var mRt = modalBorder.rectTransform;
        mRt.anchorMin = mRt.anchorMax = mRt.pivot = new Vector2(0.5f, 0.5f);
        mRt.anchoredPosition = Vector2.zero;
        mRt.sizeDelta = new Vector2(560f, 440f);

        var modalBg = MakeImage(modalBorder.transform, "Panel_Background", new Color32(14, 18, 26, 248), uiSprite, true);
        Stretch(modalBg.rectTransform, 2.5f);

        var modalHeader = MakeImage(modalBg.transform, "Header", ColHeader, uiSprite, true);
        PlaceTopLeft(modalHeader.rectTransform, 0f, 0f, 555f, 42f);

        var mTitle = MakeTmp(modalHeader.transform, "Text_Title", "คู่มือการควบคุมและปุ่มลัด (Controls Guide)", 16f, FontStyles.Bold, TextAlignmentOptions.Left, ColGoldBright, font);
        PlaceTopLeft(mTitle.rectTransform, 16f, 8f, 420f, 26f);

        var closeImg = MakeImage(modalHeader.transform, "Btn_CloseGuide", new Color32(168, 42, 42, 255), uiSprite, true);
        PlaceTopLeft(closeImg.rectTransform, 456f, 7f, 86f, 28f);
        refs.closeGuideButton = closeImg.gameObject.AddComponent<Button>();
        refs.closeGuideButton.targetGraphic = closeImg;
        var closeTxt = MakeTmp(closeImg.transform, "Text_Close", "ปิด [H/Esc]", 12f, FontStyles.Bold, TextAlignmentOptions.Center, Color.white, font);
        Stretch(closeTxt.rectTransform, 2f);

        string guideBody =
            "<color=#F4D06C><b>การเคลื่อนที่ (Movement)</b></color>\n" +
            "  •  <b>[W / A / S / D]</b>  เดินเคลื่อนที่\n" +
            "  •  <b>[Space]</b>  กระโดด   |   <b>[Left Ctrl]</b>  กลิ้งหลบ (Dodge)\n\n" +
            "<color=#F4D06C><b>การต่อสู้ (Combat)</b></color>\n" +
            "  •  <b>[1]</b>  ชัก / เก็บอาวุธ (นอกเขต Safe Zone)\n" +
            "  •  <b>[คลิกซ้าย LMB]</b>  คอมโบโจมตี 3 จังหวะ   |   <b>[R]</b>  ฟันหนัก (Heavy Slash)\n" +
            "  •  <b>[F]</b>  กดค้างเพื่อป้องกัน / กดจังหวะก่อนโดนตีเพื่อ Perfect Parry\n" +
            "  •  <b>[คลิกกลาง Middle Click]</b>  ล็อกเป้าหมาย (Target Lock)\n\n" +
            "<color=#F4D06C><b>ระบบทั่วไปและหน้าต่าง (Systems)</b></color>\n" +
            "  •  <b>[2 - 7]</b>  กดใช้ไอเทมในแถบ Hotbar ด้านล่าง\n" +
            "  •  <b>[E]</b>  คุยกับ NPC ร้านค้า–ตีบวก / เก็บไอเทม / เปิดหีบ\n" +
            "  •  <b>[I / Tab]</b>  เปิดหน้าต่างตัวละครและกระเป๋า   |   <b>[M]</b>  เปิดแผนที่โลก\n" +
            "  •  <b>[P]</b>  จัดการปาร์ตี้   |   <b>[Enter]</b>  พิมพ์แชทโลก   |   <b>[H]</b>  เปิด-ปิดคู่มือนี้";

        var bodyTxt = MakeTmp(modalBg.transform, "Text_GuideContent", guideBody, 13.5f, FontStyles.Normal, TextAlignmentOptions.TopLeft, Color.white, font);
        PlaceTopLeft(bodyTxt.rectTransform, 20f, 54f, 515f, 368f);

        modalBorder.gameObject.SetActive(false);
        return refs;
    }

    private static ExtendedHUDController.ZoneBannerRefs BuildZoneBanner(Transform parent, Sprite uiSprite, TMP_FontAsset font)
    {
        var refs = new ExtendedHUDController.ZoneBannerRefs();

        var border = MakeImage(parent, "ZoneStatus_Banner", new Color32(52, 196, 118, 255), uiSprite, true);
        refs.root = border.gameObject;
        refs.borderImage = border;
        var rt = border.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 112f);
        rt.sizeDelta = new Vector2(320f, 32f);

        var bg = MakeImage(border.transform, "Bg", new Color32(14, 46, 32, 235), uiSprite, true);
        refs.bgImage = bg;
        Stretch(bg.rectTransform, 1.5f);

        refs.statusText = MakeTmp(bg.transform, "Text_ZoneStatus", "SAFE ZONE  •  Combat Disabled", 12.5f, FontStyles.Bold, TextAlignmentOptions.Center, new Color32(154, 255, 196, 255), font);
        Stretch(refs.statusText.rectTransform, 2f);

        return refs;
    }

    private static ExtendedHUDController.InteractionPromptRefs BuildInteractionPrompt(Transform parent, Sprite uiSprite, TMP_FontAsset font)
    {
        var refs = new ExtendedHUDController.InteractionPromptRefs();

        var border = MakeImage(parent, "InteractionPrompt_Banner", ColGoldBorder, uiSprite, true);
        refs.root = border.gameObject;
        refs.borderImage = border;
        var rt = border.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 152f);
        rt.sizeDelta = new Vector2(440f, 38f);

        var bg = MakeImage(border.transform, "Bg", ColObsidian, uiSprite, true);
        refs.bgImage = bg;
        Stretch(bg.rectTransform, 1.5f);

        var badge = MakeImage(bg.transform, "KeyBadge", ColGoldBorder, null, false);
        refs.keyBadgeImage = badge;
        PlaceTopLeft(badge.rectTransform, 8f, 5f, 26f, 25f);

        refs.keyText = MakeTmp(badge.transform, "Text_Key", "E", 14f, FontStyles.Bold, TextAlignmentOptions.Center, Color.black, font);
        Stretch(refs.keyText.rectTransform, 0f);

        refs.messageText = MakeTmp(bg.transform, "Text_Message", "Open Treasure Chest", 13.5f, FontStyles.Bold, TextAlignmentOptions.Left, ColGoldBright, font);
        PlaceTopLeft(refs.messageText.rectTransform, 44f, 4f, 384f, 27f);

        border.gameObject.SetActive(false);
        return refs;
    }

    private static MonsterOverheadHPBar BuildMonsterOverheadPrefab(Sprite uiSprite, Sprite flatSprite, TMP_FontAsset font)
    {
        var rootGo = new GameObject("MonsterOverheadHP", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup), typeof(MonsterOverheadHPBar));
        rootGo.layer = LayerMask.NameToLayer("UI");

        var canvas = rootGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;

        var rootRt = (RectTransform)rootGo.transform;
        rootRt.sizeDelta = new Vector2(230f, 58f);
        rootRt.localScale = new Vector3(0.0085f, 0.0085f, 0.0085f);

        var bg = MakeImage(rootRt, "Background", new Color32(14, 18, 26, 210), uiSprite, true);
        Stretch(bg.rectTransform, 0f);
        AddOutline(bg.gameObject, ColOutline);

        var infoTxt = MakeTmp(bg.transform, "Text_MonsterInfo", "Lv.5  •  ATK 14 • DEF 1", 10.5f, FontStyles.Bold, TextAlignmentOptions.Center, ColGoldBright, font);
        PlaceTopLeft(infoTxt.rectTransform, 4f, 3f, 222f, 15f);

        var nameTxt = MakeTmp(bg.transform, "Text_MonsterName", "Camp Guard", 13f, FontStyles.Bold, TextAlignmentOptions.Center, Color.white, font);
        PlaceTopLeft(nameTxt.rectTransform, 4f, 18f, 222f, 17f);

        var track = MakeImage(bg.transform, "Bar_HP", ColTrack, null, false);
        PlaceTopLeft(track.rectTransform, 8f, 37f, 214f, 15f);
        AddOutline(track.gameObject, ColGoldBorder);

        var fill = MakeImage(track.transform, "Fill_HP", ColMonsterRed, flatSprite, false);
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Horizontal;
        fill.fillOrigin = (int)Image.OriginHorizontal.Left;
        fill.fillAmount = 1f;
        fill.raycastTarget = false;
        Stretch(fill.rectTransform, 1f);
        AddBarGloss(track.transform);

        var hpTxt = MakeTmp(track.transform, "Text_HPValue", "120 / 120", 10f, FontStyles.Bold, TextAlignmentOptions.Center, Color.white, font);
        Stretch(hpTxt.rectTransform, 0f);

        var barScript = rootGo.GetComponent<MonsterOverheadHPBar>();
        barScript.EditorBind(infoTxt, nameTxt, fill, hpTxt, rootGo.GetComponent<CanvasGroup>());
        EditorUtility.SetDirty(barScript);

        GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(rootGo, MonsterPrefabPath);
        Object.DestroyImmediate(rootGo);

        return savedPrefab != null ? savedPrefab.GetComponent<MonsterOverheadHPBar>() : null;
    }

    private static Sprite GetOrCreateFlatWhiteSprite()
    {
        const string texPath = RootDir + "/FlatWhite.png";
        var existing = AssetDatabase.LoadAssetAtPath<Sprite>(texPath);
        if (existing != null) return existing;

        var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
        var pixels = new Color[16];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = Color.white;
        tex.SetPixels(pixels);
        tex.Apply();

        File.WriteAllBytes(texPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);

        AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceUpdate);
        var importer = AssetImporter.GetAtPath(texPath) as TextureImporter;
        if (importer != null)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.filterMode = FilterMode.Point;
            importer.SaveAndReimport();
        }

        return AssetDatabase.LoadAssetAtPath<Sprite>(texPath);
    }

    private static void AddBarGloss(Transform trackParent)
    {
        var gloss = MakeImage(trackParent, "Gloss", new Color(1f, 1f, 1f, 0.16f), null, false);
        gloss.raycastTarget = false;
        gloss.rectTransform.anchorMin = new Vector2(0f, 0.5f);
        gloss.rectTransform.anchorMax = new Vector2(1f, 1f);
        gloss.rectTransform.offsetMin = new Vector2(1f, 0f);
        gloss.rectTransform.offsetMax = new Vector2(-1f, -1f);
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