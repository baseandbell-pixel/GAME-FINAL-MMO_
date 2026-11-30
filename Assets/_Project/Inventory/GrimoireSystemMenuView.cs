using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// หน้าตั้งค่าและระบบเกมแบบสมุดเปิด 2 หน้า (Illuminated Grimoire System & Options Spread) ฝังอยู่ในสมุด [I / Esc]:
///   - หน้าซ้าย (480x602): แผงปรับเสียง 4 แชนเนล (Master/SFX/UI/BGM) แบบ Slider สไตล์พาร์ชเมนต์ระยะห่างโปร่งไม่ชนกัน + ปุ่ม Mute All
///     + การ์ดตั้งค่ากราฟิก [F8] & คู่มือปุ่ม [H] + ตารางคีย์ลัดด่วน
///   - หน้าขวา (480x602): สถานะตัวละคร/โซน/การเซฟ Cloud เรียลไทม์ + ปุ่ม Resume + Save Progress + Unstuck (เช็ค Combat/Cooldown)
///     + ปุ่ม Save & Return to Lobby / Save & Quit Game + แถบแสดงผลลัพธ์ด้านล่าง
/// </summary>
public sealed class GrimoireSystemMenuView : MonoBehaviour
{
    private Font _font;
    private GameObject _leftContent;
    private GameObject _rightContent;
    private System.Action _onCloseGrimoire;

    // หน้าซ้าย: Audio Sliders + Mute All + Display Info
    private Slider _masterSlider;
    private Slider _sfxSlider;
    private Slider _uiSlider;
    private Slider _bgmSlider;
    private Text _masterPct;
    private Text _sfxPct;
    private Text _uiPct;
    private Text _bgmPct;
    private Text _muteBtnText;
    private Text _displaySummaryText;
    private bool _suppressSliderEvents;
    private float _preMuteMasterVolume = 0.85f;

    // หน้าขวา: Session Status + Action Buttons + Feedback
    private Text _sessionHeroText;
    private Text _sessionZoneText;
    private Text _sessionSaveText;
    private Button _unstuckBtn;
    private Text _unstuckBtnText;
    private Text _feedbackText;

    // Zero-GC Dirty Checks สำหรับปุ่ม Unstuck & สถานะสด
    private int _lastUnstuckState = -1;
    private int _lastUnstuckSecs = -1;
    private int _lastZoneState = -1;
    private int _lastLevel = -1;
    private string _lastNick;
    private string _lastSaveLabel = "Ready (Local + Cloud)";
    private Color _lastSaveColor = new Color(0.11f, 0.44f, 0.30f, 1f);

    public static GrimoireSystemMenuView Create(Transform leftPage, Transform rightPage, Font font, System.Action onCloseGrimoire)
    {
        var hostGo = new GameObject("GrimoireSystemMenuHost");
        hostGo.transform.SetParent(leftPage.parent, false);
        var view = hostGo.AddComponent<GrimoireSystemMenuView>();
        view.Build(leftPage, rightPage, font, onCloseGrimoire);
        return view;
    }

    private void Build(Transform leftPage, Transform rightPage, Font font, System.Action onCloseGrimoire)
    {
        _font = font != null ? font : UITheme.GetFont();
        _onCloseGrimoire = onCloseGrimoire;

        BuildLeftOptionsPage(leftPage);
        BuildRightSessionPage(rightPage);

        PlayerSaveManager.SaveStateChanged += OnSaveStateChanged;
        SetVisible(false);
    }

    private void OnDestroy()
    {
        PlayerSaveManager.SaveStateChanged -= OnSaveStateChanged;
    }

    public void SetVisible(bool visible)
    {
        if (_leftContent != null) _leftContent.SetActive(visible);
        if (_rightContent != null) _rightContent.SetActive(visible);
        if (visible)
        {
            RefreshOnOpen();
        }
    }

    public void RefreshOnOpen()
    {
        SyncAudioSliders();
        RefreshDisplaySummary();
        RefreshLiveSessionInfo(force: true);
        RefreshUnstuckButtonState(force: true);
        SetFeedback("All audio changes apply immediately and save automatically.", GrimoireTheme.InkSecondary);
    }

    private void Update()
    {
        if (_rightContent == null || !_rightContent.activeInHierarchy) return;
        RefreshLiveSessionInfo(force: false);
        RefreshUnstuckButtonState(force: false);
    }

    // ------------------------------------------------------------------ LEFT PAGE: OPTIONS & AUDIO (480 x 602)

    private void BuildLeftOptionsPage(Transform leftPage)
    {
        var root = new GameObject("SystemOptionsLeftPage", typeof(RectTransform));
        root.transform.SetParent(leftPage, false);
        FillWithPadding((RectTransform)root.transform, 0f);
        _leftContent = root;

        // 1. ส่วนหัว: ไอคอนเฟือง + ชื่อหน้า + สถานะ Auto-Save
        Sprite gearSp = GrimoireTheme.GetBtnGear();
        if (gearSp != null)
        {
            var gearImg = MakeImage(root.transform, "GearEmblem", Color.white);
            gearImg.sprite = gearSp;
            gearImg.preserveAspect = true;
            gearImg.raycastTarget = false;
            Place(gearImg.rectTransform, 6f, 8f, 26f, 26f);
        }

        MakeLabel(root.transform, "OptTitle", "OPTIONS & AUDIO", 18, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, gearSp != null ? 38f : 6f, 8f, 260f, 26f);
        MakeLabel(root.transform, "OptSub", "Saved Automatically", 11, FontStyle.Italic, TextAnchor.MiddleRight,
            GrimoireTheme.InkSecondary, 300f, 10f, 174f, 22f);

        MakeParchmentDivider(root.transform, 6f, 40f, 468f);

        // 2. การ์ดปรับเสียง 4 แชนเนลแบบโปร่งสะอาด (468 x 244, แถวละ 44px ปุ่มเลื่อนไม่ชนกัน!)
        var audioCard = MakeParchmentCard(root.transform, "AudioMixerCard", 6f, 50f, 468f, 244f, Color.white);

        MakeLabel(audioCard.transform, "AudioHeader", "SOUND CHANNELS", 12, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 14f, 10f, 240f, 22f);

        MakeWoodButton(audioCard.transform, "MuteAllBtn", "Mute All", 356f, 8f, 98f, 26f, OnToggleMuteAll, out _muteBtnText);
        _muteBtnText.fontSize = 11;

        BuildParchmentSliderRow(audioCard.transform, "Master", "All Game Audio", 44f,
            v => { if (!_suppressSliderEvents) { GameAudioManager.SetMasterVolume(v); UpdateVolumeLabels(); } },
            out _masterSlider, out _masterPct);
        BuildParchmentSliderRow(audioCard.transform, "SFX", "Combat & World", 88f,
            v => { if (!_suppressSliderEvents) { GameAudioManager.SetSfxVolume(v); UpdateVolumeLabels(); } },
            out _sfxSlider, out _sfxPct);
        BuildParchmentSliderRow(audioCard.transform, "UI", "Book & Clicks", 132f,
            v => { if (!_suppressSliderEvents) { GameAudioManager.SetUiVolume(v); UpdateVolumeLabels(); } },
            out _uiSlider, out _uiPct);
        BuildParchmentSliderRow(audioCard.transform, "BGM", "Ambient & Music", 176f,
            v => { if (!_suppressSliderEvents) { GameAudioManager.SetBgmVolume(v); UpdateVolumeLabels(); } },
            out _bgmSlider, out _bgmPct);

        MakeLabel(audioCard.transform, "AudioTip", "Tip: Drop custom audio clips into GameAudioLibrary anytime.",
            10, FontStyle.Italic, TextAnchor.MiddleLeft, GrimoireTheme.InkMuted, 14f, 220f, 440f, 18f);

        MakeParchmentDivider(root.transform, 6f, 304f, 468f);

        // 3. การ์ดกราฟิก & คู่มือการควบคุม (468 x 142)
        var displayCard = MakeParchmentCard(root.transform, "DisplayCard", 6f, 314f, 468f, 142f, Color.white);

        MakeLabel(displayCard.transform, "DispHeader", "GRAPHICS & CONTROLS", 12, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 14f, 10f, 300f, 20f);

        _displaySummaryText = MakeLabel(displayCard.transform, "DispSummary", "Resolution • Quality • FPS",
            11, FontStyle.Bold, TextAnchor.MiddleLeft, GrimoireTheme.InkPrimary, 14f, 32f, 440f, 20f);

        MakeWoodButton(displayCard.transform, "GraphicsBtn", "Open Graphics & FPS Settings  [F8]", 14f, 58f, 440f, 36f, () =>
        {
            _onCloseGrimoire?.Invoke();
            PerformanceSettingsUI.Instance?.SetOpen(true);
        }, out Text gTxt);
        gTxt.fontSize = 13;
        gTxt.color = GrimoireTheme.BrassGoldBright;

        MakeWoodButton(displayCard.transform, "ControlsBtn", "View Full Controls Guide  [H]", 14f, 100f, 440f, 32f, () =>
        {
            _onCloseGrimoire?.Invoke();
            ControlsGuideUI.Instance?.SetModalOpen(true);
        }, out Text cTxt);
        cTxt.fontSize = 12;

        // 4. การ์ดสรุปคีย์ลัดด่วน 2 คอลัมน์ (468 x 122 -> จบที่ y=588 เหนือกรอบทองล่าง)
        var keysCard = MakeParchmentCard(root.transform, "QuickKeysCard", 6f, 466f, 468f, 122f, Color.white);
        MakeLabel(keysCard.transform, "KeysHeader", "QUICK KEYBINDS", 12, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 14f, 8f, 440f, 20f);

        MakeLabel(keysCard.transform, "KeysLeft",
            "[I / Tab]  Role & Inventory Bag\n" +
            "[M]  Cartography World Map\n" +
            "[J]  Item Guide Compendium\n" +
            "[P]  Party & Multiplayer",
            11, FontStyle.Bold, TextAnchor.UpperLeft, GrimoireTheme.InkPrimary, 14f, 32f, 218f, 82f);

        MakeLabel(keysCard.transform, "KeysRight",
            "[1]  Draw / Sheathe GreatSword\n" +
            "[2–7]  Hotbar Quick-Slots\n" +
            "[E / G]  Loot / Talk to NPC\n" +
            "[Esc]  Open / Close Grimoire",
            11, FontStyle.Bold, TextAnchor.UpperLeft, GrimoireTheme.InkPrimary, 240f, 32f, 214f, 82f);
    }

    private void BuildParchmentSliderRow(Transform parent, string channel, string subtitle, float y,
        UnityEngine.Events.UnityAction<float> onChanged, out Slider slider, out Text pctLabel)
    {
        MakeLabel(parent, $"Lbl_{channel}", channel, 13, FontStyle.Bold, TextAnchor.UpperLeft,
            GrimoireTheme.InkPrimary, 14f, y, 106f, 18f);
        MakeLabel(parent, $"Sub_{channel}", subtitle, 9, FontStyle.Italic, TextAnchor.UpperLeft,
            GrimoireTheme.InkMuted, 14f, y + 18f, 106f, 14f);

        // ราง Slider โทนไม้น้ำตาลเข้ม + แถบเติมทอง + หัวเลื่อนเพชรทองเหลือง 16x16 (ไม่มีทางชนแถวบน/ล่าง!)
        var sliderGo = new GameObject($"Slider_{channel}", typeof(RectTransform));
        sliderGo.transform.SetParent(parent, false);
        Place((RectTransform)sliderGo.transform, 128f, y + 10f, 258f, 12f);

        var trackBg = MakeImage(sliderGo.transform, "TrackBg", new Color(0.28f, 0.20f, 0.13f, 0.92f));
        UITheme.ApplySlicedStyle(trackBg, new Color(0.28f, 0.20f, 0.13f, 0.92f));
        trackBg.raycastTarget = false;
        FillWithPadding(trackBg.rectTransform, 0f);

        var fillArea = new GameObject("FillArea", typeof(RectTransform));
        fillArea.transform.SetParent(sliderGo.transform, false);
        FillWithPadding((RectTransform)fillArea.transform, 2f);

        var fill = MakeImage(fillArea.transform, "Fill", GrimoireTheme.BrassGold);
        fill.sprite = UITheme.GetFillSprite();
        fill.raycastTarget = false;
        FillWithPadding(fill.rectTransform, 0f);

        var handleArea = new GameObject("HandleArea", typeof(RectTransform));
        handleArea.transform.SetParent(sliderGo.transform, false);
        var haRt = (RectTransform)handleArea.transform;
        haRt.anchorMin = Vector2.zero;
        haRt.anchorMax = Vector2.one;
        haRt.offsetMin = new Vector2(8f, 0f);
        haRt.offsetMax = new Vector2(-8f, 0f);

        var handle = MakeImage(handleArea.transform, "Handle", GrimoireTheme.BrassGoldBright);
        handle.sprite = HudIcons.GetSprite("diamond");
        UITheme.AddShadow(handle.gameObject, 1.5f);
        handle.rectTransform.sizeDelta = new Vector2(18f, 18f);

        slider = sliderGo.AddComponent<Slider>();
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.onValueChanged.AddListener(onChanged);

        pctLabel = MakeLabel(parent, $"Pct_{channel}", "100%", 13, FontStyle.Bold, TextAnchor.MiddleRight,
            GrimoireTheme.InkCrimson, 396f, y + 3f, 58f, 26f);
    }

    // ------------------------------------------------------------------ RIGHT PAGE: SESSION, SAFETY & EXIT (480 x 602)

    private void BuildRightSessionPage(Transform rightPage)
    {
        var root = new GameObject("SystemSessionRightPage", typeof(RectTransform));
        root.transform.SetParent(rightPage, false);
        FillWithPadding((RectTransform)root.transform, 0f);
        _rightContent = root;

        // 1. ส่วนหัว
        MakeLabel(root.transform, "SessTitle", "ADVENTURE SESSION", 18, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 6f, 8f, 286f, 26f);
        MakeLabel(root.transform, "SessBadge", "REAL-TIME CO-OP", 11, FontStyle.Bold, TextAnchor.MiddleRight,
            GrimoireTheme.InkEmerald, 296f, 10f, 178f, 22f);

        MakeParchmentDivider(root.transform, 6f, 40f, 468f);

        // 2. การ์ดสรุปสถานะตัวละคร โซน และ Cloud Save (468 x 118)
        var statusCard = MakeParchmentCard(root.transform, "SessionStatusCard", 6f, 50f, 468f, 118f, Color.white);

        _sessionHeroText = MakeLabel(statusCard.transform, "HeroLine", "Adventurer  •  Lv.1", 14, FontStyle.Bold,
            TextAnchor.MiddleLeft, GrimoireTheme.InkPrimary, 14f, 10f, 440f, 24f);
        _sessionZoneText = MakeLabel(statusCard.transform, "ZoneLine", "Status: Exploring", 12, FontStyle.Bold,
            TextAnchor.MiddleLeft, GrimoireTheme.InkEmerald, 14f, 38f, 440f, 22f);
        _sessionSaveText = MakeLabel(statusCard.transform, "SaveLine", "Cloud Save: Ready (Local + Cloud)", 11, FontStyle.Bold,
            TextAnchor.MiddleLeft, GrimoireTheme.InkSecondary, 14f, 64f, 440f, 22f);
        MakeLabel(statusCard.transform, "CoopNote", "Multiplayer world continues in real time while grimoire is open.",
            10, FontStyle.Italic, TextAnchor.MiddleLeft, GrimoireTheme.InkMuted, 14f, 90f, 440f, 18f);

        // 3. ปุ่มหลัก Resume Adventure เด่นชัด (468 x 46)
        MakeWoodButton(root.transform, "ResumeHeroBtn", "RESUME ADVENTURE  [Esc]", 6f, 178f, 468f, 46f, () =>
        {
            _onCloseGrimoire?.Invoke();
        }, out Text resTxt);
        resTxt.fontSize = 15;
        resTxt.color = GrimoireTheme.BrassGoldBright;

        MakeParchmentDivider(root.transform, 6f, 234f, 468f);

        // 4. การ์ดเซฟ & ความปลอดภัยตัวละคร (468 x 138)
        var safetyCard = MakeParchmentCard(root.transform, "SafetyCard", 6f, 244f, 468f, 138f, Color.white);
        MakeLabel(safetyCard.transform, "SafeHeader", "SAVE & CHARACTER SAFETY", 12, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 14f, 10f, 440f, 20f);

        MakeWoodButton(safetyCard.transform, "SaveNowBtn", "Save Progress Now  (Local + Cloud)", 14f, 36f, 440f, 40f, () =>
        {
            bool ok = PlayerSaveManager.EnsureExists().SaveNow("ManualSystemMenu");
            GameAudioManager.Play(ok ? GameSfxCue.UiClick : GameSfxCue.Warning);
            SetFeedback(ok ? "Progress saved to Local & Cloud successfully!" : "Player is not ready to save yet.",
                ok ? GrimoireTheme.InkEmerald : GrimoireTheme.InkCrimson);
        }, out Text saveTxt);
        saveTxt.fontSize = 13;

        _unstuckBtn = MakeWoodButton(safetyCard.transform, "UnstuckBtn", "Unstuck  •  Return to Safe Zone", 14f, 84f, 440f, 40f, () =>
        {
            if (GameStabilityManager.EnsureExists().TryUnstuckToSafeZone(out string msg))
                _onCloseGrimoire?.Invoke();
            else
                SetFeedback(msg, GrimoireTheme.InkCrimson);
        }, out _unstuckBtnText);
        _unstuckBtnText.fontSize = 13;

        MakeParchmentDivider(root.transform, 6f, 392f, 468f);

        // 5. การ์ดออกจากห้อง / ออกจากเกม (วาง 2 ปุ่มคู่ซ้าย-ขวาสมดุล ไม่กองเป็นแถวยาว!)
        var leaveCard = MakeParchmentCard(root.transform, "LeaveCard", 6f, 402f, 468f, 124f, new Color(1.00f, 0.95f, 0.93f, 1f));
        MakeLabel(leaveCard.transform, "LeaveHeader", "LEAVE WORLD", 12, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 14f, 10f, 440f, 20f);

        MakeWoodButton(leaveCard.transform, "ReturnLobbyBtn", "Save & Return\nto Lobby", 14f, 36f, 214f, 50f, () =>
        {
            _onCloseGrimoire?.Invoke();
            GameStabilityManager.EnsureExists().SaveAndReturnToLobby();
        }, out Text lobTxt);
        lobTxt.fontSize = 12;

        MakeWoodButton(leaveCard.transform, "QuitGameBtn", "Save & Quit\nGame", 240f, 36f, 214f, 50f, () =>
        {
            GameStabilityManager.EnsureExists().SaveAndQuitGame();
        }, out Text quitTxt);
        quitTxt.fontSize = 12;
        quitTxt.color = new Color(1.00f, 0.72f, 0.66f, 1f);

        MakeLabel(leaveCard.transform, "LeaveNote", "Inventory, Gold, quests & gear levels are saved safely before leaving.",
            10, FontStyle.Italic, TextAnchor.MiddleCenter, GrimoireTheme.InkSecondary, 14f, 94f, 440f, 20f);

        // 6. แถบผลลัพธ์ด้านล่าง (จบที่ y=588 เหนือลายกรอบทองล่างอย่างสวยงาม)
        var fbCard = MakeParchmentCard(root.transform, "FeedbackCard", 6f, 536f, 468f, 52f, Color.white);
        _feedbackText = MakeLabel(fbCard.transform, "FeedbackText", "", 12, FontStyle.Bold, TextAnchor.MiddleCenter,
            GrimoireTheme.InkSecondary, 12f, 6f, 444f, 40f);
    }

    // ------------------------------------------------------------------ Live State & Audio Logic

    private void OnToggleMuteAll()
    {
        if (GameAudioManager.MasterVolume > 0.001f)
        {
            _preMuteMasterVolume = GameAudioManager.MasterVolume;
            GameAudioManager.SetMasterVolume(0f);
        }
        else
        {
            GameAudioManager.SetMasterVolume(Mathf.Max(0.25f, _preMuteMasterVolume));
        }
        SyncAudioSliders();
    }

    private void SyncAudioSliders()
    {
        _suppressSliderEvents = true;
        if (_masterSlider != null) _masterSlider.value = GameAudioManager.MasterVolume;
        if (_sfxSlider != null) _sfxSlider.value = GameAudioManager.SfxVolume;
        if (_uiSlider != null) _uiSlider.value = GameAudioManager.UiVolume;
        if (_bgmSlider != null) _bgmSlider.value = GameAudioManager.BgmVolume;
        UpdateVolumeLabels();
        _suppressSliderEvents = false;
    }

    private void UpdateVolumeLabels()
    {
        if (_masterPct != null) _masterPct.text = $"{Mathf.RoundToInt(GameAudioManager.MasterVolume * 100f)}%";
        if (_sfxPct != null) _sfxPct.text = $"{Mathf.RoundToInt(GameAudioManager.SfxVolume * 100f)}%";
        if (_uiPct != null) _uiPct.text = $"{Mathf.RoundToInt(GameAudioManager.UiVolume * 100f)}%";
        if (_bgmPct != null) _bgmPct.text = $"{Mathf.RoundToInt(GameAudioManager.BgmVolume * 100f)}%";
        if (_muteBtnText != null)
            _muteBtnText.text = GameAudioManager.MasterVolume <= 0.001f ? "Unmute All" : "Mute All";
    }

    private void RefreshDisplaySummary()
    {
        if (_displaySummaryText == null) return;
        string[] names = QualitySettings.names;
        int qIdx = Mathf.Clamp(QualitySettings.GetQualityLevel(), 0, names.Length - 1);
        string qName = names.Length > 0 ? names[qIdx] : "Default";
        string fpsStr = Application.targetFrameRate > 0 ? $"{Application.targetFrameRate} FPS" : "Uncapped";
        _displaySummaryText.text = $"{Screen.width}×{Screen.height}   •   Quality: {qName}   •   Cap: {fpsStr}";
    }

    private void RefreshLiveSessionInfo(bool force)
    {
        var combat = PlayerCombat.Local;
        var capsule = PlayerCapsule.Local;

        string nick = capsule != null && !string.IsNullOrEmpty(capsule.Nick.Value) ? capsule.Nick.Value : "Adventurer";
        int lvl = combat != null && combat.IsSpawned ? Mathf.Clamp(combat.NetworkLevel, 1, PlayerCombat.MaxLevel) : 1;
        bool isMax = combat != null && combat.IsSpawned && combat.IsMaxLevel;

        if (force || lvl != _lastLevel || !string.Equals(nick, _lastNick, System.StringComparison.Ordinal))
        {
            _lastLevel = lvl;
            _lastNick = nick;
            if (_sessionHeroText != null)
                _sessionHeroText.text = isMax ? $"{nick}   •   Lv.{PlayerCombat.MaxLevel} MAX" : $"{nick}   •   Lv.{lvl}";
        }

        int zoneState = 0;
        if (combat != null && combat.IsSpawned)
        {
            if (combat.IsDead) zoneState = 3;
            else if (combat.IsInSafeZone || SafeZone.IsPlayerInAnySafeZone(combat)) zoneState = 1;
            else if (combat.IsInCombat) zoneState = 2;
        }
        if (force || zoneState != _lastZoneState)
        {
            _lastZoneState = zoneState;
            if (_sessionZoneText != null)
            {
                switch (zoneState)
                {
                    case 1:
                        _sessionZoneText.text = "Location: Safe Zone (Sanctuary • Combat Locked)";
                        _sessionZoneText.color = GrimoireTheme.InkEmerald;
                        break;
                    case 2:
                        _sessionZoneText.text = "Location: Wilderness (In Combat — Unstuck Locked)";
                        _sessionZoneText.color = GrimoireTheme.InkCrimson;
                        break;
                    case 3:
                        _sessionZoneText.text = "Status: Defeated (Respawning...)";
                        _sessionZoneText.color = GrimoireTheme.InkCrimson;
                        break;
                    default:
                        _sessionZoneText.text = "Location: Open World (Exploration)";
                        _sessionZoneText.color = GrimoireTheme.InkGoldAccent;
                        break;
                }
            }
        }

        if (force && _sessionSaveText != null)
        {
            _sessionSaveText.text = $"Cloud Save: {_lastSaveLabel}";
            _sessionSaveText.color = _lastSaveColor;
        }
    }

    private void RefreshUnstuckButtonState(bool force)
    {
        if (_unstuckBtn == null || _unstuckBtnText == null) return;
        var player = PlayerCombat.Local;
        var mgr = GameStabilityManager.EnsureExists();
        float cd = mgr.UnstuckCooldownRemaining;

        int state = (player != null && player.IsInCombat) ? 1 : (cd > 0.1f ? 2 : 0);
        int secs = state == 2 ? Mathf.CeilToInt(cd) : 0;
        if (!force && state == _lastUnstuckState && secs == _lastUnstuckSecs) return;

        _lastUnstuckState = state;
        _lastUnstuckSecs = secs;

        if (state == 1)
        {
            _unstuckBtn.interactable = false;
            _unstuckBtnText.text = "Unstuck to Safe Zone  (Disabled in Combat)";
            _unstuckBtnText.color = new Color(0.84f, 0.80f, 0.74f, 0.72f);
        }
        else if (state == 2)
        {
            _unstuckBtn.interactable = false;
            _unstuckBtnText.text = $"Unstuck to Safe Zone  (Cooldown {secs}s)";
            _unstuckBtnText.color = new Color(0.84f, 0.80f, 0.74f, 0.72f);
        }
        else
        {
            _unstuckBtn.interactable = true;
            _unstuckBtnText.text = "Unstuck  •  Return to Safe Zone";
            _unstuckBtnText.color = GrimoireTheme.WaxSealText;
        }
    }

    private void OnSaveStateChanged(CloudSaveState state, string text)
    {
        _lastSaveLabel = string.IsNullOrEmpty(text) ? state.ToString() : text;
        _lastSaveColor = state switch
        {
            CloudSaveState.CloudSaved => GrimoireTheme.InkEmerald,
            CloudSaveState.Saving => GrimoireTheme.InkGoldAccent,
            CloudSaveState.LocalBackupOnly => GrimoireTheme.InkGoldAccent,
            _ => GrimoireTheme.InkSecondary
        };
        if (_sessionSaveText != null)
        {
            _sessionSaveText.text = $"Cloud Save: {_lastSaveLabel}";
            _sessionSaveText.color = _lastSaveColor;
        }
    }

    private void SetFeedback(string msg, Color color)
    {
        if (_feedbackText != null)
        {
            _feedbackText.text = msg;
            _feedbackText.color = color;
        }
    }

    // ------------------------------------------------------------------ Helpers

    private static Image MakeParchmentCard(Transform parent, string name, float x, float y, float w, float h, Color tint)
    {
        var img = MakeImage(parent, name, tint);
        GrimoireTheme.ApplySliced(img, GrimoireTheme.GetParchmentInsetSprite(), tint);
        img.raycastTarget = false;
        Place(img.rectTransform, x, y, w, h);
        return img;
    }

    private static void FillWithPadding(RectTransform rt, float pad)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(pad, pad);
        rt.offsetMax = new Vector2(-pad, -pad);
    }

    private static void Place(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
    }

    private static Image MakeImage(Transform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        return img;
    }

    private static void MakeParchmentDivider(Transform parent, float x, float y, float w)
    {
        var div = MakeImage(parent, "Divider", Color.white);
        Sprite goldDiv = GrimoireTheme.GetDividerGoldSprite();
        div.sprite = goldDiv != null ? goldDiv : GrimoireTheme.GetParchmentDividerSprite();
        div.raycastTarget = false;
        Place(div.rectTransform, x, goldDiv != null ? y - 6f : y, w, goldDiv != null ? 16f : 3f);
    }

    private Text MakeLabel(Transform parent, string name, string text, int size, FontStyle style, TextAnchor anchor,
        Color color, float x, float y, float w, float h)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        Place((RectTransform)go.transform, x, y, w, h);
        var t = go.GetComponent<Text>();
        t.font = _font;
        t.fontSize = size;
        t.fontStyle = style;
        t.alignment = anchor;
        t.color = color;
        t.text = text;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Truncate;
        return t;
    }

    private Button MakeWoodButton(Transform parent, string name, string label, float x, float y, float w, float h,
        UnityEngine.Events.UnityAction onClick, out Text labelOut)
    {
        var img = MakeImage(parent, name, Color.white);
        Place(img.rectTransform, x, y, w, h);

        var btn = img.gameObject.AddComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(btn, img);
        btn.onClick.AddListener(() =>
        {
            GameAudioManager.Play(GameSfxCue.UiClick);
            onClick?.Invoke();
        });

        labelOut = MakeLabel(img.transform, "Text", label, 13, FontStyle.Bold, TextAnchor.MiddleCenter,
            GrimoireTheme.WaxSealText, 6f, 2f, w - 12f, h - 4f);
        UITheme.AddShadow(labelOut.gameObject, 1f);
        return btn;
    }
}
