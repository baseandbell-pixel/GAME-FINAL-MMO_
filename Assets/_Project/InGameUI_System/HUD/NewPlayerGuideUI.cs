using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// ระบบแนะนำผู้เล่นใหม่แบบทีละขั้น (Interactive Step-by-Step New Player Onboarding Guide):
///   - เปิดอัตโนมัติครั้งแรกเมื่อเข้าเกม (หลังผู้เล่นเกิด ~1.2 วินาที) เพื่อให้เข้าใจการเล่นหลักภายใน 30 วินาทีแรก
///   - มีปุ่ม [Next >], [< Back], จุดนำทาง 6 ขั้น, และปุ่ม [Close / ปิด] สำหรับผู้เล่นที่ไม่ต้องการดู (กด [Esc] ปิดได้ทันที)
///   - จดจำสถานะใน PlayerPrefs เพื่อไม่เด้งซ้ำทุกครั้งที่เข้าเกม และสามารถเปิดดูซ้ำได้ทุกเมื่อด้วยปุ่ม [F2]
///   - รองรับ 2 ภาษา (Thai / English) และปรับเนื้อหาตามสายอาชีพจริงของผู้เล่น (Aurelia ดาบใหญ่ / Elara จอมเวท)
/// </summary>
[DisallowMultipleComponent]
public sealed class NewPlayerGuideUI : MonoBehaviour
{
    public static NewPlayerGuideUI Instance { get; private set; }

    private const string PrefCompletedKey = "GameGuide_OnboardingDone_v1";
    private const string BlockerKey = "NewPlayerGuideUI";
    private const int StepCount = 6;

    private struct GuidePage
    {
        public string titleEn;
        public string titleTh;
        public string keysEn;
        public string keysTh;
        public string bodyEn;
        public string bodyTh;
        public string iconResource;
    }

    private GameObject _root;
    private GameObject _backdrop;
    private Text _headerTitle;
    private Text _stepBadge;
    private Image _pageIcon;
    private Text _pageTitle;
    private Text _keysStrip;
    private Text _bodyText;
    private Text _backBtnLabel;
    private Text _closeBtnLabel;
    private Text _nextBtnLabel;
    private Button _backBtn;
    private Image[] _dots;

    private int _currentStep;
    private bool _isOpen;
    private bool _pushedBlocker;
    private bool _autoShowTriggered;
    private float _spawnReadyAt = -1f;

    public bool IsOpen => _isOpen;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatic()
    {
        Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null) return;
        var existing = FindAnyObjectByType<NewPlayerGuideUI>();
        if (existing != null)
        {
            Instance = existing;
            return;
        }
        var go = new GameObject("[NewPlayerGuideUI]");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<NewPlayerGuideUI>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        BuildUi();
        SetVisibleImmediate(false);
        GameLocalization.LanguageChanged += OnLanguageChanged;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDestroy()
    {
        GameLocalization.LanguageChanged -= OnLanguageChanged;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        ReleaseBlocker();
        if (Instance == this) Instance = null;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        _spawnReadyAt = -1f;
        _autoShowTriggered = false;
        if (_isOpen) Close(markCompleted: false);
    }

    private void OnLanguageChanged()
    {
        if (_isOpen) RefreshCurrentStep();
    }

    private void Update()
    {
        string scene = SceneManager.GetActiveScene().name;
        bool inGameplayScene = !string.IsNullOrEmpty(scene) &&
                               !scene.StartsWith("Lobby", StringComparison.OrdinalIgnoreCase);
        if (!inGameplayScene)
        {
            if (_isOpen) Close(markCompleted: false);
            return;
        }

        var local = PlayerCombat.Local;
        bool playerReady = local != null && local.IsSpawned && !local.IsDead && !GrimoireLoadingScreenUI.IsVisible;

        // เปิดอัตโนมัติครั้งแรกเมื่อผู้เล่นเกิดในฉากเรียบร้อย (จำไว้ใน PlayerPrefs ไม่เด้งซ้ำ)
        if (!_autoShowTriggered && playerReady && PlayerPrefs.GetInt(PrefCompletedKey, 0) == 0)
        {
            if (_spawnReadyAt < 0f)
                _spawnReadyAt = Time.unscaledTime + 1.25f;
            else if (Time.unscaledTime >= _spawnReadyAt && !GameplayInput.IsBlocked)
            {
                _autoShowTriggered = true;
                Open(startStep: 0);
            }
        }

        var kb = Keyboard.current;
        if (kb == null) return;

        // กด [F2] เพื่อเปิดหรือปิดคู่มือฝึกสอนได้ตลอดเวลา
        if (kb.f2Key.wasPressedThisFrame)
        {
            if (_isOpen)
                Close(markCompleted: true);
            else if (playerReady && !GameplayInput.IsBlocked)
                Open(startStep: 0);
            return;
        }

        if (!_isOpen) return;

        if (kb.escapeKey.wasPressedThisFrame)
        {
            GameplayInput.MarkEscapeConsumed();
            Close(markCompleted: true);
        }
        else if (kb.rightArrowKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)
        {
            OnClickNext();
        }
        else if (kb.leftArrowKey.wasPressedThisFrame)
        {
            OnClickBack();
        }
    }

    public void Open(int startStep = 0)
    {
        _currentStep = Mathf.Clamp(startStep, 0, StepCount - 1);
        _isOpen = true;
        SetVisibleImmediate(true);
        if (!_pushedBlocker)
        {
            _pushedBlocker = true;
            GameplayInput.PushBlocker(BlockerKey);
        }
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        RefreshCurrentStep();
    }

    public void Close(bool markCompleted = true)
    {
        if (markCompleted)
        {
            PlayerPrefs.SetInt(PrefCompletedKey, 1);
            PlayerPrefs.Save();
        }
        _isOpen = false;
        SetVisibleImmediate(false);
        ReleaseBlocker();
    }

    public static void ResetTutorialCompletion()
    {
        PlayerPrefs.DeleteKey(PrefCompletedKey);
        PlayerPrefs.Save();
    }

    private void ReleaseBlocker()
    {
        if (!_pushedBlocker) return;
        _pushedBlocker = false;
        GameplayInput.PopBlocker(BlockerKey);
    }

    private void SetVisibleImmediate(bool visible)
    {
        if (_backdrop != null) _backdrop.SetActive(visible);
        if (_root != null) _root.SetActive(visible);
    }

    private void OnClickNext()
    {
        if (_currentStep >= StepCount - 1)
            Close(markCompleted: true);
        else
        {
            _currentStep++;
            RefreshCurrentStep();
        }
    }

    private void OnClickBack()
    {
        if (_currentStep > 0)
        {
            _currentStep--;
            RefreshCurrentStep();
        }
    }

    private GuidePage GetPage(int index)
    {
        bool isMage = PlayerCombat.Local != null && PlayerCombat.Local.IsMageCaster;
        switch (index)
        {
            case 0:
                return new GuidePage
                {
                    titleEn = "1. Movement & Comfort Safe Zone",
                    titleTh = "1. การเคลื่อนที่และเขตปลอดภัย (Safe Zone)",
                    keysEn = "[WASD] Move   •   [Shift] Sprint   •   [Space] Jump   •   [Left Ctrl] Dodge Roll",
                    keysTh = "[WASD] เดิน   •   [Shift] วิ่ง   •   [Space] กระโดด   •   [Left Ctrl] กลิ้งหลบ",
                    bodyEn =
                        "• Inside the Safe Zone (Town), Sprint, Jump, and Dodge Roll cost ZERO Stamina and your HP/Guard regenerate automatically.\n" +
                        "• Outside town, manage your Stamina carefully — draining it triggers Exhausted state until it recovers to 30%.\n" +
                        "• Use Mouse Wheel anytime to zoom the Action Camera in or out.",
                    bodyTh =
                        "• ภายในเขตปลอดภัย (Safe Zone) สามารถวิ่ง กระโดด และกลิ้งหลบได้ฟรีไม่เสีย Stamina พร้อมฟื้นเลือดและโล่อัตโนมัติ\n" +
                        "• เมื่อออกนอกเมือง ให้คุม Stamina ให้ดี หากใช้จนหมดจะติดหอบ (Exhausted) จนกว่าจะฟื้นถึง 30%\n" +
                        "• หมุนลูกกลิ้งเมาส์ปรับระยะกล้อง Action Camera เข้า–ออกได้ตามถนัด",
                    iconResource = "UI/Grimoire/Grimoire_IconBoots"
                };

            case 1:
                return isMage
                    ? new GuidePage
                    {
                        titleEn = "2. Elara Arcane Combat & Rhythm Combo",
                        titleTh = "2. การต่อสู้จอมเวท Elara และจังหวะคอมโบ 1–2–3",
                        keysEn = "[LMB] Left -> Right -> Both Hands AoE   •   [R] Heavy Guard-Break   •   [MMB] Target Lock",
                        keysTh = "[คลิกซ้าย] ซ้าย -> ขวา -> สองมือ AoE   •   [R] เวทหนักทลายเกราะ   •   [คลิกกลาง] ล็อกเป้า",
                        bodyEn =
                            "• Click 1 = Left Hand bolt, Click 2 = Right Hand bolt, Click 3 = Both Hands AoE Blast (3.4m) + activates Combo Overcharge!\n" +
                            "• You stand firmly in place while casting — wait for the swing end before moving or dodging.\n" +
                            "• Elara deals huge AoE damage but has lower HP/DEF. Keep your distance and time your rhythm!",
                        bodyTh =
                            "• กดคลิกซ้ายเป็นจังหวะ: ครั้งที่ 1 มือซ้าย → ครั้งที่ 2 มือขวา → ครั้งที่ 3 ปล่อยพลัง 2 มือระเบิด AoE (3.4m) + เปิดบัฟ Combo Overcharge!\n" +
                            "• ขณะโจมตีตัวละครจะตั้งหลักอยู่กับที่จนจบท่า (ไม่เดินสไลด์) ต้องอ่านจังหวะศัตรูก่อนออกท่า\n" +
                            "• จอมเวทตัวบางแต่พลังทำลายหมู่สูงมาก เน้นคุมระยะและปิดคอมโบ 3 เพื่อเสริมพลังให้สกิล [X]",
                        iconResource = "UI/Grimoire/Icons/Icon_Staff"
                    }
                    : new GuidePage
                    {
                        titleEn = "2. Aurelia GreatSword Combat & Rhythm",
                        titleTh = "2. การต่อสู้ดาบใหญ่ Aurelia และจังหวะฟัน",
                        keysEn = "[1] Draw/Sheathe   •   [LMB] 3-Hit Heavy Cleave   •   [R] Heavy Slam   •   [MMB] Target Lock",
                        keysTh = "[1] ชัก/เก็บดาบ   •   [คลิกซ้าย] คอมโบดาบใหญ่ 3 ฮิต   •   [R] ฟันหนัก   •   [คลิกกลาง] ล็อกเป้า",
                        bodyEn =
                            "• Press [1] outside Safe Zone to draw your GreatSword before attacking.\n" +
                            "• Every swing is heavy, wide (2.9m–3.25m cleave), and locks your feet until follow-through — hit 3 is a guaranteed CRIT!\n" +
                            "• Aurelia has +25% Max HP & +4 base DEF: trade hits smartly and crush enemy guards with [R] Heavy Slam.",
                        bodyTh =
                            "• กด [1] นอกเขตปลอดภัยเพื่อชักดาบใหญ่ก่อนเข้าปะทะ\n" +
                            "• ดาบใหญ่แต่ละครั้งหนักแน่น กวาดศัตรูกว้าง (2.9–3.25m) และตั้งหลักเต็มตัวจนจบท่า — ฮิต 3 การันตี CRITICAL!\n" +
                            "• Aurelia อึดและทนทาน (+25% HP / +4 DEF) ใช้ [R] ฟันหนักทลายเกราะมอนและบอสได้รุนแรงมาก",
                        iconResource = "UI/Grimoire/Grimoire_IconSword"
                    };

            case 2:
                return isMage
                    ? new GuidePage
                    {
                        titleEn = "3. Skills [Q] / [X] & Meteor Rain Cataclysm",
                        titleTh = "3. สกิล [Q] / [X] และสายฝนอุกกาบาต (Meteor Rain)",
                        keysEn = "[Q] Astral Nova (360° Push)   •   [X] 4–6 Meteor Rain   •   100 Resonance = Empowered!",
                        keysTh = "[Q] ระเบิดรอบตัวผลักศัตรู   •   [X] สายฝนอุกกาบาต 4–6 ก้อน   •   Resonance เต็ม = เสริมพลัง!",
                        bodyEn =
                            "• [Q] Astral Nova blasts all nearby enemies away (great self-defense when surrounded!).\n" +
                            "• [X] Arcane Comet summons 4 Meteors raining down across the target zone!\n" +
                            "• Finish a 3-Hit Combo (Both Hands) then press [X] within 6.5s to unleash COMBO CATACLYSM: 6 Meteors, +30% Radius, +35% AoE Damage!",
                        bodyTh =
                            "• [Q] Astral Nova ระเบิดพลังรอบตัว 360° ผลักศัตรูถอยหลัง (เหมาะไว้เอาตัวรอดตอนโดนรุม)\n" +
                            "• [X] เรียกสายฝนอุกกาบาตตกลงมาถล่มพื้นที่ 4 ก้อนพร้อมกัน!\n" +
                            "• เคล็ดลับเด็ด: จบคอมโบ 3 (2 มือ) แล้วรีบกด [X] ภายใน 6.5 วิ จะกลายเป็น COMBO CATACLYSM อุกกาบาต 6 ก้อน กว้างขึ้น +30% แรงขึ้น +35%!",
                        iconResource = "UI/Grimoire/Icons/Icon_Fireball"
                    }
                    : new GuidePage
                    {
                        titleEn = "3. Skills [Q] / [X] & Valor Overdrive",
                        titleTh = "3. สกิล [Q] / [X] และเกจ Valor Overdrive",
                        keysEn = "[Q] Crimson Cyclone   •   [X] Sovereign Breaker   •   100 Valor = Empowered CRIT!",
                        keysTh = "[Q] พายุดาบ 360°   •   [X] ทะยานผ่าปฐพี   •   Valor เต็ม 100 = เสริมพลัง CRIT!",
                        bodyEn =
                            "• Landing attacks and Perfect Parries builds your Valor gauge (0–100).\n" +
                            "• [Q] Crimson Cyclone spins your GreatSword through packs of enemies and restores HP when Empowered.\n" +
                            "• [X] Sovereign Breaker leaps onto your target for massive Slam + Sunder (+15% extra damage taken) and Boss Stagger!",
                        bodyTh =
                            "• การฟันโจมตีและ Perfect Parry จะสะสมเกจ Valor (0–100)\n" +
                            "• [Q] Crimson Cyclone หมุนดาบใหญ่กวาดศัตรูรอบตัว และดูดเลือดเพิ่มเมื่อเกจ Valor เต็ม 100\n" +
                            "• [X] Sovereign Breaker พุ่งฟาดลงเป้าอย่างรุนแรง ติด Sunder (+15% ดาเมจ) และสตันบอสได้!",
                        iconResource = "UI/Grimoire/Icons/Icon_Battleaxe"
                    };

            case 3:
                return new GuidePage
                {
                    titleEn = "4. Block [F] & Perfect Parry (Zero Stamina!)",
                    titleTh = "4. ตั้งการ์ด [F] และ Perfect Parry (ไม่เสีย Stamina!)",
                    keysEn = "Hold [F] Shield Guard (0 STA)   •   Tap [F] on Gold-Red Flash = PERFECT PARRY!",
                    keysTh = "กดค้าง [F] บล็อกด้วยความคงทนโล่ (ไม่เสีย STA)   •   กด [F] ตรงประกายแสง = ปัดป้องสมบูรณ์!",
                    bodyEn =
                        "• Blocking with [F] uses your Shield Guard Durability (NOT Stamina!) — higher Tier shields (T1→T4) block up to 90% DMG with massive durability.\n" +
                        "• Watch for the Golden-Red Starburst Flash before an enemy strikes, then tap [F] for a PERFECT PARRY!\n" +
                        "• Perfect Parry takes 0 damage, restores +25% Guard, Staggers the attacker, and empowers your next hit as a CRIT!",
                    bodyTh =
                        "• กด [F] บล็อกใช้ระบบ 'ความคงทนโล่ตาม Tier' (ไม่กิน Stamina!) — ยิ่งใส่โล่ระดับสูง (T1→T4) ยิ่งทนทานและลดดาเมจได้ถึง 90%\n" +
                        "• สังเกตประกายดาวสีทอง–แดงก่อนมอนสเตอร์ฟาด แล้วกด [F] ให้ตรงจังหวะเพื่อทำ PERFECT PARRY!\n" +
                        "• Perfect Parry จะไม่เสียเลือด ไม่เสียโล่ แถมฟื้นความคงทนโล่ +25%, ทำให้ศัตรูชะงัก และฟันสวนติด CRIT ทันที!",
                    iconResource = "UI/Grimoire/Icons/Icon_RoyalShield"
                };

            case 4:
                return new GuidePage
                {
                    titleEn = "5. Quests, Daily Bounties, Shop [CRAFT] & Forge",
                    titleTh = "5. เควสหลัก/รายวัน, ร้านค้า [ปรุงยา/หลอม] และตีบวก",
                    keysEn = "[G] Talk NPC   •   [E] Pickup / Chest / Waystone   •   [I] Bag   •   [M] World Map   •   [B] Bestiary",
                    keysTh = "[G] คุย NPC   •   [E] เก็บของ/เปิดหีบ/หินวาร์ป   •   [I] กระเป๋า   •   [M] แผนที่   •   [B] สารานุกรมบอส",
                    bodyEn =
                        "• Complete 11 Main Quests + 5 Side Quests + 3 Daily Bounties at Village Elder & Frontier Warden to level up all the way to Lv.80!\n" +
                        "• Open Town Merchant [G] -> [CRAFT] tab to turn Monster & Boss drops into Potions, Purify Elixirs & Forge Catalysts (+10%/+15% Enhance!).\n" +
                        "• Upgrade gear (+0 to +10) at Master Blacksmith [G] and attune Waystones [E] for [M] Fast Travel.",
                    bodyTh =
                        "• ทำเควสหลัก 11 ขั้น + เควสย่อย 5 เควส + เควสรายวัน 3 เควสที่ Village Elder & Frontier Warden เพื่อปั้นตัวละครได้ถึง Lv.80!\n" +
                        "• เปิดร้านค้า Town Merchant [G] → แท็บ [ปรุงยา/หลอม] ใช้วัตถุดิบมอนสเตอร์และบอส 10 ชิ้นคราฟต์ยา, Purify Elixir และหินตีบวก (+10%/+15%)!\n" +
                        "• ตีบวกอุปกรณ์ (+0 ถึง +10) ที่ Master Blacksmith [G] และปลดล็อกหินวาร์ป [E] เพื่อวาร์ปไวผ่านแผนที่ [M]",
                    iconResource = "UI/Grimoire/Icons/Icon_TreasureChest"
                };

            default:
                return new GuidePage
                {
                    titleEn = "6. Co-op Party, Mythic+ Boss Altars & Fair PvP",
                    titleTh = "6. ระบบ Co-op ปาร์ตี้, แท่นบอส Mythic+ และ PvP สมดุล",
                    keysEn = "[P] Party   •   Hold [G] Revive Ally   •   [V] PvP Toggle   •   [F2] Re-open Guide",
                    keysTh = "[P] ปาร์ตี้   •   กด [G] ค้างชุบเพื่อน   •   [V] เปิด/ปิด PvP   •   [F2] เปิดคู่มือนี้ใหม่",
                    bodyEn =
                        "• Team up via [P] Party and revive downed allies by holding [G] near them. Carry Purify Elixir against Boss Curses!\n" +
                        "• At Boss Altars, the Host can cycle Normal -> Heroic (+50% Loot) -> Mythic+ Lv.65-80 (2x Drops, +120% Gold) or Instant Summon (150G).\n" +
                        "• PvP [V] has automatic Level Equalizer for fair duels! Press [F2] anytime to review this guide.",
                    bodyTh =
                        "• ชวนเพื่อนลุยบอสผ่าน [P] ปาร์ตี้ และกด [G] ค้างใกล้เพื่อนเพื่อชุบชีวิต — พก Purify Elixir ติดแถบด่วนไว้ล้างคำสาปบอส!\n" +
                        "• ที่แท่นบูชาบอส Host สลับความยากได้ 3 ระดับ: Normal → Heroic (+50% รางวัล) → Mythic+ Lv.65-80 (ดรอป x2, ทอง +120%) หรือเรียกบอสด่วน (150G)\n" +
                        "• ระบบ PvP [V] มีตัวปรับสมดุลข้ามเลเวล (PvP Equalizer) ป้องกันการตีทีเดียวตาย — กด [F2] เปิดคู่มือนี้ซ้ำได้ทุกเมื่อ!",
                    iconResource = "UI/Grimoire/Icons/Icon_Crown"
                };
        }
    }

    private void RefreshCurrentStep()
    {
        GuidePage page = GetPage(_currentStep);

        if (_headerTitle != null)
            _headerTitle.text = GameLocalization.T("ADVENTURER'S GUIDE", "คู่มือเริ่มต้นสำหรับผู้เล่นใหม่");

        if (_stepBadge != null)
            _stepBadge.text = GameLocalization.Tf("STEP {0} / {1}", "ขั้นที่ {0} / {1}", _currentStep + 1, StepCount);

        if (_pageTitle != null)
            _pageTitle.text = GameLocalization.T(page.titleEn, page.titleTh);

        if (_keysStrip != null)
            _keysStrip.text = GameLocalization.T(page.keysEn, page.keysTh);

        if (_bodyText != null)
            _bodyText.text = GameLocalization.T(page.bodyEn, page.bodyTh);

        if (_pageIcon != null)
        {
            Sprite sp = Resources.Load<Sprite>(page.iconResource);
            if (sp == null) sp = GrimoireTheme.GetIconBook();
            _pageIcon.sprite = sp;
            _pageIcon.enabled = sp != null;
        }

        if (_backBtn != null)
            _backBtn.interactable = _currentStep > 0;
        if (_backBtnLabel != null)
            _backBtnLabel.text = GameLocalization.T("< Back", "< ย้อนกลับ");
        if (_closeBtnLabel != null)
            _closeBtnLabel.text = GameLocalization.T("Close", "ปิดคู่มือ");
        if (_nextBtnLabel != null)
        {
            _nextBtnLabel.text = _currentStep >= StepCount - 1
                ? GameLocalization.T("Start Adventure! ✓", "เข้าใจแล้ว เริ่มลุย! ✓")
                : GameLocalization.T("Next >", "ถัดไป >");
        }

        if (_dots != null)
        {
            for (int i = 0; i < _dots.Length; i++)
            {
                if (_dots[i] == null) continue;
                bool active = i == _currentStep;
                _dots[i].color = active ? GrimoireTheme.BrassGoldBright : new Color(0.45f, 0.40f, 0.32f, 0.72f);
                _dots[i].rectTransform.sizeDelta = active ? new Vector2(22f, 8f) : new Vector2(10f, 8f);
            }
        }
    }

    private void BuildUi()
    {
        Font font = UITheme.GetFont();
        var canvasGo = new GameObject("NewPlayerGuideCanvas");
        canvasGo.transform.SetParent(transform, false);
        UITheme.ConfigureCanvas(canvasGo, UISortOrder.ControlsGuideModal + 2, addRaycaster: true);

        // ฉากหลังมืดโปร่งแสงช่วยโฟกัสสายตา (กดนอกกล่องหรือปุ่ม Close เพื่อปิดได้)
        _backdrop = new GameObject("Backdrop", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        _backdrop.transform.SetParent(canvasGo.transform, false);
        var bRt = (RectTransform)_backdrop.transform;
        bRt.anchorMin = Vector2.zero;
        bRt.anchorMax = Vector2.one;
        bRt.offsetMin = Vector2.zero;
        bRt.offsetMax = Vector2.zero;
        var bImg = _backdrop.GetComponent<Image>();
        bImg.color = new Color(0.02f, 0.02f, 0.03f, 0.62f);

        // กล่องคู่มือสไตล์ Grimoire Dark Wood + ขอบทองเหลือง
        _root = new GameObject("GuidePanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        _root.transform.SetParent(canvasGo.transform, false);
        var rt = (RectTransform)_root.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(670f, 456f);

        var bg = _root.GetComponent<Image>();
        Sprite plaque = GrimoireTheme.GetTooltipDarkSprite();
        if (plaque != null)
            GrimoireTheme.ApplySliced(bg, plaque, new Color(0.95f, 0.90f, 0.84f, 0.97f));
        else
            UITheme.ApplySlicedStyle(bg, new Color(0.07f, 0.06f, 0.055f, 0.96f));
        UITheme.AddShadow(_root, 5f);

        // แถบหัวเรื่องด้านบน
        var hdr = new GameObject("HeaderBar", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        hdr.transform.SetParent(rt, false);
        var hrt = (RectTransform)hdr.transform;
        hrt.anchorMin = new Vector2(0f, 1f);
        hrt.anchorMax = new Vector2(1f, 1f);
        hrt.pivot = new Vector2(0.5f, 1f);
        hrt.anchoredPosition = new Vector2(0f, -10f);
        hrt.sizeDelta = new Vector2(-24f, 46f);
        hdr.GetComponent<Image>().color = new Color(0.14f, 0.11f, 0.08f, 0.92f);

        _headerTitle = MakeText(hrt, "Title", "ADVENTURER'S GUIDE", font, 17, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.BrassGoldBright, new Vector2(16f, 0f), new Vector2(360f, 36f), new Vector2(0f, 0.5f));
        UITheme.AddOutline(_headerTitle.gameObject);

        _stepBadge = MakeText(hrt, "StepBadge", "STEP 1 / 6", font, 13, FontStyle.Bold, TextAnchor.MiddleRight,
            new Color(0.86f, 0.92f, 0.96f, 0.95f), new Vector2(-58f, 0f), new Vector2(140f, 30f), new Vector2(1f, 0.5f));

        // ปุ่มกากบาท [✕] มุมขวาบนสำหรับปิดทันที
        var xBtn = MakeButton(hrt, "CloseXBtn", "✕", font, 15, new Color(0.58f, 0.16f, 0.14f, 0.95f), Color.white,
            new Vector2(-10f, 0f), new Vector2(34f, 30f), new Vector2(1f, 0.5f), () => Close(markCompleted: true), out _);

        // ส่วนหัวเนื้อหา (ไอคอน + ชื่อหัวข้อ)
        var iconGo = new GameObject("PageIcon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        iconGo.transform.SetParent(rt, false);
        var irt = (RectTransform)iconGo.transform;
        irt.anchorMin = irt.anchorMax = irt.pivot = new Vector2(0f, 1f);
        irt.anchoredPosition = new Vector2(28f, -72f);
        irt.sizeDelta = new Vector2(54f, 54f);
        _pageIcon = iconGo.GetComponent<Image>();
        _pageIcon.preserveAspect = true;
        _pageIcon.raycastTarget = false;

        _pageTitle = MakeText(rt, "PageTitle", "", font, 19, FontStyle.Bold, TextAnchor.MiddleLeft,
            new Color(1f, 0.92f, 0.68f, 1f), new Vector2(96f, -74f), new Vector2(546f, 48f), new Vector2(0f, 1f));
        UITheme.AddOutline(_pageTitle.gameObject);

        // แถบแสดงปุ่มคีย์ลัดเด่นชัด
        var keyBox = new GameObject("KeysStripBg", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        keyBox.transform.SetParent(rt, false);
        var krt = (RectTransform)keyBox.transform;
        krt.anchorMin = new Vector2(0f, 1f);
        krt.anchorMax = new Vector2(1f, 1f);
        krt.pivot = new Vector2(0.5f, 1f);
        krt.anchoredPosition = new Vector2(0f, -138f);
        krt.sizeDelta = new Vector2(-52f, 38f);
        keyBox.GetComponent<Image>().color = new Color(0.18f, 0.14f, 0.09f, 0.92f);

        _keysStrip = MakeText(krt, "KeysText", "", font, 13, FontStyle.Bold, TextAnchor.MiddleCenter,
            new Color(0.46f, 0.96f, 0.80f, 1f), Vector2.zero, new Vector2(-16f, 32f), new Vector2(0.5f, 0.5f), stretchX: true);
        UITheme.AddOutline(_keysStrip.gameObject);

        // กล่องคำอธิบายหลักอ่านง่าย
        _bodyText = MakeText(rt, "BodyText", "", font, 15, FontStyle.Normal, TextAnchor.UpperLeft,
            new Color(0.95f, 0.93f, 0.88f, 1f), new Vector2(30f, -190f), new Vector2(610f, 174f), new Vector2(0f, 1f));
        _bodyText.lineSpacing = 1.32f;
        _bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
        _bodyText.verticalOverflow = VerticalWrapMode.Overflow;

        // จุดนำทาง 6 ขั้น (กดข้ามไปหน้าไหนก็ได้)
        var dotsGo = new GameObject("StepDots", typeof(RectTransform));
        dotsGo.transform.SetParent(rt, false);
        var drt = (RectTransform)dotsGo.transform;
        drt.anchorMin = drt.anchorMax = drt.pivot = new Vector2(0.5f, 0f);
        drt.anchoredPosition = new Vector2(0f, 70f);
        drt.sizeDelta = new Vector2(180f, 16f);
        var hlg = dotsGo.AddComponent<HorizontalLayoutGroup>();
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.spacing = 8f;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        _dots = new Image[StepCount];
        for (int i = 0; i < StepCount; i++)
        {
            int pageIdx = i;
            var dGo = new GameObject($"Dot_{i}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            dGo.transform.SetParent(drt, false);
            var dImg = dGo.GetComponent<Image>();
            dImg.color = Color.gray;
            dImg.rectTransform.sizeDelta = new Vector2(10f, 8f);
            dGo.GetComponent<Button>().onClick.AddListener(() =>
            {
                _currentStep = pageIdx;
                RefreshCurrentStep();
            });
            _dots[i] = dImg;
        }

        // แถบปุ่มด้านล่าง: [< Back]  |  [Close]  |  [Next >]
        _backBtn = MakeButton(rt, "BackBtn", "< Back", font, 14, new Color(0.20f, 0.17f, 0.14f, 0.95f), new Color(0.90f, 0.86f, 0.78f, 1f),
            new Vector2(28f, 18f), new Vector2(128f, 38f), new Vector2(0f, 0f), OnClickBack, out _backBtnLabel);

        MakeButton(rt, "CloseBtn", "Close", font, 14, new Color(0.32f, 0.16f, 0.15f, 0.95f), new Color(0.98f, 0.88f, 0.84f, 1f),
            new Vector2(-174f, 18f), new Vector2(118f, 38f), new Vector2(1f, 0f), () => Close(markCompleted: true), out _closeBtnLabel);

        MakeButton(rt, "NextBtn", "Next >", font, 15, new Color(0.66f, 0.48f, 0.14f, 0.98f), Color.white,
            new Vector2(-28f, 18f), new Vector2(138f, 38f), new Vector2(1f, 0f), OnClickNext, out _nextBtnLabel);
    }

    private static Text MakeText(Transform parent, string name, string text, Font font, int size, FontStyle style,
        TextAnchor align, Color color, Vector2 pos, Vector2 sizeDelta, Vector2 anchor, bool stretchX = false)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        if (stretchX)
        {
            rt.anchorMin = new Vector2(0f, anchor.y);
            rt.anchorMax = new Vector2(1f, anchor.y);
            rt.pivot = new Vector2(0.5f, anchor.y);
        }
        else
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
        }
        rt.anchoredPosition = pos;
        rt.sizeDelta = sizeDelta;
        var t = go.GetComponent<Text>();
        t.font = font;
        t.text = text;
        t.fontSize = size;
        t.fontStyle = style;
        t.alignment = align;
        t.color = color;
        t.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(t);
        return t;
    }

    private static Button MakeButton(Transform parent, string name, string label, Font font, int size, Color bgColor, Color txtColor,
        Vector2 pos, Vector2 sizeDelta, Vector2 anchor, Action onClick, out Text labelText)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
        rt.anchoredPosition = pos;
        rt.sizeDelta = sizeDelta;

        var img = go.GetComponent<Image>();
        Sprite woodSp = GrimoireTheme.GetBtnWoodNormal();
        if (woodSp != null)
            GrimoireTheme.ApplySliced(img, woodSp, bgColor);
        else
            UITheme.ApplySlicedStyle(img, bgColor);

        var btn = go.GetComponent<Button>();
        btn.onClick.AddListener(() => onClick?.Invoke());

        labelText = MakeText(rt, "Label", label, font, size, FontStyle.Bold, TextAnchor.MiddleCenter,
            txtColor, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f), stretchX: false);
        labelText.rectTransform.anchorMin = Vector2.zero;
        labelText.rectTransform.anchorMax = Vector2.one;
        labelText.rectTransform.offsetMin = Vector2.zero;
        labelText.rectTransform.offsetMax = Vector2.zero;
        UITheme.AddOutline(labelText.gameObject);
        return btn;
    }
}
