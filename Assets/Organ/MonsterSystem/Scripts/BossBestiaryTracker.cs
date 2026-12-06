using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// สารานุกรมมอนสเตอร์และบอสโลก (Persistent Monster &amp; World Boss Bestiary / Codex [B]):
///   - บันทึกจำนวนการพิชิต, สถิติเวลาที่เร็วที่สุด, โบนัสพิชิตบอสครั้งแรก (+500G) และเช็กลิสต์ของดรอปประจำบอส
///   - ออกแบบธีมสมุด Grimoire หนัง+พาร์ชเมนต์ พร้อม ScrollRect + แถบสไลด์ Scrollbar เลื่อนได้ไม่ล้นจอ
///   - แท็บกรอง (ทั้งหมด / บอสโลก / มอนสเตอร์), ปุ่มปิด [×], แปล 2 ภาษา ไทย/อังกฤษ เต็มรูปแบบ
///   - ล็อก GameplayInput เมื่อเปิดหน้าต่าง และซ่อน/หรี่ปุ่มลัดมุมจออัตโนมัติระหว่างสู้บอสไม่ให้ทับมินิแมป
/// </summary>
[DisallowMultipleComponent]
public class BossBestiaryTracker : MonoBehaviour
{
    public static BossBestiaryTracker Instance { get; private set; }

    public struct BestiaryEntry
    {
        public string id;
        public string displayNameEn;
        public string displayNameTh;
        public string levelRange;
        public string locationEn;
        public string locationTh;
        public string mechanicsHintEn;
        public string mechanicsHintTh;
        public string signatureDropsEn;
        public string signatureDropsTh;
        public bool isBoss;
        public Color accent;
    }

    private enum FilterMode
    {
        All = 0,
        Bosses = 1,
        Monsters = 2
    }

    private static readonly BestiaryEntry[] Entries =
    {
        new BestiaryEntry
        {
            id = "Slime",
            displayNameEn = "Slime",
            displayNameTh = "สไลม์พิษ",
            levelRange = "Lv.1–3",
            locationEn = "Starter Meadow",
            locationTh = "ทุ่งหญ้าเริ่มต้น",
            mechanicsHintEn = "Leaves Toxic Acid Pool on death • Mixed Ranged/Shaman",
            mechanicsHintTh = "ทิ้งบ่อกรดพิษเมื่อตาย • มีตัวร่ายเวท/หมอผีปะปนในฝูง",
            signatureDropsEn = "Slime Acid Gel, Healing Potion",
            signatureDropsTh = "เจลกรดสไลม์, ยาฟื้นเลือด",
            isBoss = false,
            accent = new Color(0.24f, 0.72f, 0.34f)
        },
        new BestiaryEntry
        {
            id = "Goblin",
            displayNameEn = "Goblin",
            displayNameTh = "ก็อบลิน",
            levelRange = "Lv.3–6",
            locationEn = "North Woods",
            locationTh = "ป่าทางเหนือ",
            mechanicsHintEn = "Rallies nearby Goblins <55% HP • Fast Skirmisher",
            mechanicsHintTh = "เรียกพวกใกล้เคียงเมื่อเลือดต่ำกว่า 55% • เคลื่อนไหวเร็ว",
            signatureDropsEn = "Goblin Lucky Charm, Healing Potion",
            signatureDropsTh = "เครื่องรางก็อบลิน, ยาฟื้นเลือด",
            isBoss = false,
            accent = new Color(0.45f, 0.68f, 0.20f)
        },
        new BestiaryEntry
        {
            id = "TurtleShell",
            displayNameEn = "Turtle Shell",
            displayNameTh = "เต่ากระดองหนาม",
            levelRange = "Lv.6–9",
            locationEn = "East Coast",
            locationTh = "ชายฝั่งตะวันออก",
            mechanicsHintEn = "Reflects 25% Thorns when Guarding (Use Heavy Break!)",
            mechanicsHintTh = "สะท้อนดาเมจหนาม 25% ขณะหดกระดอง (ใช้ท่าหนักทลายเกราะ!)",
            signatureDropsEn = "Hardened Turtle Carapace, Stamina Elixir",
            signatureDropsTh = "กระดองเต่าแกร่ง, ยาฟื้นสตามิน่า",
            isBoss = false,
            accent = new Color(0.16f, 0.58f, 0.54f)
        },
        new BestiaryEntry
        {
            id = "Orc",
            displayNameEn = "Orc Warrior",
            displayNameTh = "นักรบออร์ค",
            levelRange = "Lv.9–12",
            locationEn = "West Frontier",
            locationTh = "ชายแดนตะวันตก",
            mechanicsHintEn = "Guard + Counter-Attack • Camp Shaman Healer",
            mechanicsHintTh = "ตั้งการ์ดและฟันสวนกลับ • ระวังหมอผีออร์คคอยฮีลในแคมป์",
            signatureDropsEn = "Orc War Tusk, Stamina Elixir",
            signatureDropsTh = "เขี้ยวสงครามออร์ค, ยาฟื้นสตามิน่า",
            isBoss = false,
            accent = new Color(0.72f, 0.42f, 0.14f)
        },
        new BestiaryEntry
        {
            id = "Troll",
            displayNameEn = "Cave Troll",
            displayNameTh = "โทรลล์ถ้ำยักษ์",
            levelRange = "Lv.13–16",
            locationEn = "Troll Ridge",
            locationTh = "สันเขาโทรลล์",
            mechanicsHintEn = "Super Armor Brute • Heavy Ground Smashes",
            mechanicsHintTh = "เกราะเหล็กไม่ชะงักง่าย • ทุบพื้นแรงมากควรหลบข้าง",
            signatureDropsEn = "Troll Regen Blood, Purify Elixir",
            signatureDropsTh = "โลหิตฟื้นฟูโทรลล์, ยาล้างคำสาป",
            isBoss = false,
            accent = new Color(0.55f, 0.40f, 0.26f)
        },
        new BestiaryEntry
        {
            id = "Golem",
            displayNameEn = "Stone Golem",
            displayNameTh = "โกเลมศิลา",
            levelRange = "Lv.16–19",
            locationEn = "Highland Ruins",
            locationTh = "ซากโบราณที่ราบสูง",
            mechanicsHintEn = "Weak to Heavy / Combo 3+ (+35% Armor Crack DMG)",
            mechanicsHintTh = "แพ้ท่าหนักและคอมโบขั้น 3+ (เกราะร้าวรับดาเมจ +35%)",
            signatureDropsEn = "Golem Stone Core, Purify Elixir",
            signatureDropsTh = "แก่นศิลาโกเลม, ยาล้างคำสาป",
            isBoss = false,
            accent = new Color(0.46f, 0.48f, 0.52f)
        },
        new BestiaryEntry
        {
            id = "BossOgre",
            displayNameEn = "Boss Ogre",
            displayNameTh = "บอสออร์กยักษ์ (Boss Ogre)",
            levelRange = "Lv.18–20",
            locationEn = "Corrupted Ruins",
            locationTh = "ซากปรักหักพังต้องสาป",
            mechanicsHintEn = "Jumpable Ground Slam + 360° Parryable Cleave",
            mechanicsHintTh = "กระโดดหลบคลื่นทุบพื้นได้ • ฟันกวาด 360° สามารถปัดป้อง [F] ได้",
            signatureDropsEn = "Sovereign GreatSword, Dragon-Slayer Plate",
            signatureDropsTh = "ดาบใหญ่จักรพรรดิ, เกราะผู้พิชิตมังกร",
            isBoss = true,
            accent = new Color(0.84f, 0.24f, 0.16f)
        },
        new BestiaryEntry
        {
            id = "Minotaur",
            displayNameEn = "Minotaur (Colosseum Warbull)",
            displayNameTh = "มิโนทอร์ (กระทิงยักษ์โคลอสเซียม)",
            levelRange = "Lv.21–24",
            locationEn = "Ancient Colosseum (SE)",
            locationTh = "โคลอสเซียมโบราณ (ตะวันออกเฉียงใต้)",
            mechanicsHintEn = "Bulldozer Charge (Lure into Pillars to Stun!) • P2: Jumpable 3-Wave Tremor",
            mechanicsHintTh = "ท่าพุ่งชน (ล่อชนเสาโคลอสเซียมเพื่อสตั๊น 3.2 วิ!) • เฟส 2 คลื่นแผ่นดินไหว 3 ระลอก",
            signatureDropsEn = "Colosseum Warbull Greataxe, Minotaur Warhorn",
            signatureDropsTh = "ขวานยักษ์โคลอสเซียม, แตรศึกมิโนทอร์",
            isBoss = true,
            accent = new Color(0.88f, 0.36f, 0.10f)
        },
        new BestiaryEntry
        {
            id = "TheUnknownLarge",
            displayNameEn = "The Unknown Trio (Small/Med/Large)",
            displayNameTh = "ดิอันโนว์น 3 ร่าง (เล็ก/กลาง/ใหญ่)",
            levelRange = "Lv.22–26",
            locationEn = "Snow Boss Arena (SW)",
            locationTh = "ลานบอสหิมะ (ตะวันตกเฉียงใต้)",
            mechanicsHintEn = "3 Roles (Dash/Void/Tank) • CHILL (-28% SPD) • Sibling Enrage Link",
            mechanicsHintTh = "3 บทบาท (ลอบสังหาร/จอมเวท/แทงก์) • สถานะหนาวสั่น -28% • พี่น้องคลั่งเมื่อฆ่าตัวหนึ่ง",
            signatureDropsEn = "Frost Void Strider Greaves, Frost Void Core",
            signatureDropsTh = "กางเกงเกราะเหมันต์มิติ, แก่นเหมันต์มิติ",
            isBoss = true,
            accent = new Color(0.14f, 0.56f, 0.78f)
        },
        new BestiaryEntry
        {
            id = "PurpleEater",
            displayNameEn = "Purple Eater (Soul Dragon)",
            displayNameTh = "เพอร์เพิลอีตเตอร์ (มังกรกินวิญญาณ)",
            levelRange = "Lv.24–27",
            locationEn = "Crystal Altar (West)",
            locationTh = "แท่นบูชาคริสตัล (ตะวันตก)",
            mechanicsHintEn = "Soul Drain Lifesteal • Step on Purple Crystals to stop heal • P2: Vortex Pull",
            mechanicsHintTh = "ดูดเลือด • เหยียบวงคริสตัลม่วงเพื่อทำลายเสาฮีล • เฟส 2 หลุมดำดูดรวบ + โนวาปัดป้องได้",
            signatureDropsEn = "Soul-Devourer Aegis, Soul Dragon Elixir",
            signatureDropsTh = "โล่กลืนวิญญาณ, น้ำยามังกรวิญญาณ",
            isBoss = true,
            accent = new Color(0.56f, 0.16f, 0.80f)
        },
        new BestiaryEntry
        {
            id = "DragonFly",
            displayNameEn = "Dragon Fly (Inferno Sky Dragon)",
            displayNameTh = "ดราก้อนฟลาย (มังกรเพลิงเวหา)",
            levelRange = "Lv.25–28",
            locationEn = "Red Boss Arena (NE)",
            locationTh = "ลานบอสเพลิง (ตะวันออกเฉียงเหนือ)",
            mechanicsHintEn = "Flying Hover Dragon • BURN (Roll 2x to Extinguish!) • P2: Skyfire Dive + Lava",
            mechanicsHintTh = "ลอยบินตลอดไฟต์ • ไฟไหม้ (กลิ้ง 2 ครั้งดับไฟได้!) • เฟส 2 พุ่งดิ่งทิ้งบ่อลาวา",
            signatureDropsEn = "Inferno Skyfang GreatSword, Ember Skyfire Tonic",
            signatureDropsTh = "ดาบใหญ่เขี้ยวเพลิงเวหา, โอสถเถ้าเพลิง",
            isBoss = true,
            accent = new Color(0.90f, 0.24f, 0.08f)
        },
        new BestiaryEntry
        {
            id = "LordOfDeath",
            displayNameEn = "Lord of the Death",
            displayNameTh = "จ้าวแห่งความตาย (Lord of the Death)",
            levelRange = "Lv.26–30",
            locationEn = "Boneyard Marsh (East)",
            locationTh = "บึงสุสานกระดูก (ตะวันออก)",
            mechanicsHintEn = "CURSE (-50% Heal; use Purify!) • P2: Step on Green Pillars to clear Undead",
            mechanicsHintTh = "คำสาปลดฮีล -50% (ใช้ยาล้างคำสาป!) • เฟส 2 เหยียบวงเสาเขียวทำลายเสาเรียกโครงกระดูก",
            signatureDropsEn = "Sovereign Reaper Scythe, Sovereign Boneyard Plate",
            signatureDropsTh = "เคียวจ้าวแห่งความตาย, เกราะสุสานจักรพรรดิ",
            isBoss = true,
            accent = new Color(0.14f, 0.64f, 0.38f)
        }
    };

    private const string BlockerKey = "BossBestiaryTracker";

    private struct BestiaryRowUI
    {
        public GameObject root;
        public Text nameText;
        public Text locText;
        public Text mechText;
        public Text dropsText;
        public Text statText;
    }

    private Canvas _canvas;
    private GameObject _modalBackdrop;
    private GameObject _panelRoot;
    private RectTransform _listContent;
    private ScrollRect _scrollRect;
    private GameObject _hudToggleBtn;
    private CanvasGroup _hudToggleGroup;
    private Text _hudToggleLabel;
    private bool _hudToggleHovered;

    private Text _titleText;
    private Text _summaryText;
    private Text _footerHintText;
    private readonly Button[] _filterButtons = new Button[3];
    private readonly Text[] _filterLabels = new Text[3];
    private readonly List<BestiaryRowUI> _rowUis = new List<BestiaryRowUI>();

    private FilterMode _activeFilter = FilterMode.All;
    private bool _isOpen;
    private bool _pushedBlocker;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatic()
    {
        Instance = null;
    }

    public static BossBestiaryTracker EnsureExists()
    {
        if (Instance != null) return Instance;
        var existing = FindAnyObjectByType<BossBestiaryTracker>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }
        var go = new GameObject("BossBestiaryTracker");
        DontDestroyOnLoad(go);
        return go.AddComponent<BossBestiaryTracker>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        BuildHudShortcutButton();
        GameLocalization.LanguageChanged += OnLanguageChanged;
        RefreshHudButtonLabel();
    }

    private void OnDisable()
    {
        if (_isOpen) SetOpen(false);
    }

    private void OnDestroy()
    {
        GameLocalization.LanguageChanged -= OnLanguageChanged;
        if (_pushedBlocker)
        {
            _pushedBlocker = false;
            GameplayInput.PopBlocker(BlockerKey);
        }
        if (Instance == this) Instance = null;
    }

    private void OnLanguageChanged()
    {
        RefreshHudButtonLabel();
        if (_panelRoot != null)
            RefreshRows();
    }

    // แคชสถิติในหน่วยความจำระดับโปรไฟล์ (ซิงก์ตรงกับ PlayerSaveManager / Firebase Firestore ไม่ปนกันข้ามบัญชีหรือข้ามเครื่อง!)
    private static readonly Dictionary<string, int> s_killCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, float> s_bestClearSeconds = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> s_discoveredDrops = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private static string s_loadedProfileKey = string.Empty;
    private static bool s_hasCloudRestored;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticBestiaryState()
    {
        s_killCounts.Clear();
        s_bestClearSeconds.Clear();
        s_discoveredDrops.Clear();
        s_loadedProfileKey = string.Empty;
        s_hasCloudRestored = false;
    }

    private static string ResolveScopedPrefix()
    {
        string key = PlayerSaveManager.ResolveActivePlayerKey();
        return string.IsNullOrEmpty(key) ? "MMO_Bestiary_" : $"MMO_Bestiary_{key}_";
    }

    private static void EnsureLoadedForActiveProfile()
    {
        string activeKey = PlayerSaveManager.ResolveActivePlayerKey();
        if (string.Equals(s_loadedProfileKey, activeKey, StringComparison.Ordinal))
            return;

        s_loadedProfileKey = activeKey;
        s_killCounts.Clear();
        s_bestClearSeconds.Clear();
        s_discoveredDrops.Clear();
        s_hasCloudRestored = false;

        string prefix = ResolveScopedPrefix();
        for (int i = 0; i < Entries.Length; i++)
        {
            string id = Entries[i].id;
            int k = PlayerPrefs.GetInt($"{prefix}Kills_{id}", 0);
            float b = PlayerPrefs.GetFloat($"{prefix}BestSec_{id}", 0f);
            if (k > 0) s_killCounts[id] = k;
            if (b > 0.1f) s_bestClearSeconds[id] = b;
        }
    }

    /// <summary>ล้างข้อมูล Bestiary ชั่วคราวเมื่อเริ่มสร้างตัวละครใหม่ (ป้องกันสถิติจากสล็อตเก่าติดมา)</summary>
    public static void ResetSessionCacheForNewProfile()
    {
        s_loadedProfileKey = PlayerSaveManager.ResolveActivePlayerKey();
        s_killCounts.Clear();
        s_bestClearSeconds.Clear();
        s_discoveredDrops.Clear();
        s_hasCloudRestored = true;
        if (Instance != null && Instance._isOpen)
            Instance.RefreshRows();
    }

    /// <summary>ส่งออกข้อมูล Bestiary (จำนวนสังหาร, เวลาเร็วสุด, ของดรอปบอส) ลง PlayerSaveData เพื่ออัปโหลดขึ้น Firebase Firestore</summary>
    public static void ExportSaveData(PlayerSaveData data)
    {
        if (data == null) return;
        EnsureLoadedForActiveProfile();

        if (data.bestiaryEntries == null) data.bestiaryEntries = new List<SavedBestiaryEntryData>();
        else data.bestiaryEntries.Clear();

        for (int i = 0; i < Entries.Length; i++)
        {
            string id = Entries[i].id;
            int kills = s_killCounts.TryGetValue(id, out int k) ? k : 0;
            float best = s_bestClearSeconds.TryGetValue(id, out float b) ? b : 0f;
            if (kills > 0 || best > 0.1f)
            {
                data.bestiaryEntries.Add(new SavedBestiaryEntryData
                {
                    speciesId = id,
                    killCount = kills,
                    bestClearSeconds = best
                });
            }
        }

        if (data.discoveredBossDrops == null) data.discoveredBossDrops = new List<string>();
        else data.discoveredBossDrops.Clear();

        foreach (string dropId in s_discoveredDrops)
        {
            if (!string.IsNullOrEmpty(dropId))
                data.discoveredBossDrops.Add(dropId);
        }
    }

    /// <summary>กู้คืนข้อมูล Bestiary จากเซฟ Local JSON / Firebase Firestore (ผสานค่าสูงสุดอัตโนมัติป้องกันข้อมูลหาย)</summary>
    public static void RestoreSaveData(PlayerSaveData data)
    {
        if (data == null) return;
        s_loadedProfileKey = PlayerSaveManager.ResolveActivePlayerKey();
        s_killCounts.Clear();
        s_bestClearSeconds.Clear();
        s_discoveredDrops.Clear();
        s_hasCloudRestored = true;

        string prefix = ResolveScopedPrefix();
        if (data.bestiaryEntries != null)
        {
            for (int i = 0; i < data.bestiaryEntries.Count; i++)
            {
                var entry = data.bestiaryEntries[i];
                if (entry == null || string.IsNullOrEmpty(entry.speciesId)) continue;
                string key = NormalizeEntryKey(entry.speciesId);
                if (entry.killCount > 0)
                {
                    s_killCounts[key] = entry.killCount;
                    PlayerPrefs.SetInt($"{prefix}Kills_{key}", entry.killCount);
                }
                if (entry.bestClearSeconds > 0.1f)
                {
                    s_bestClearSeconds[key] = entry.bestClearSeconds;
                    PlayerPrefs.SetFloat($"{prefix}BestSec_{key}", entry.bestClearSeconds);
                }
            }
        }

        if (data.discoveredBossDrops != null)
        {
            for (int i = 0; i < data.discoveredBossDrops.Count; i++)
            {
                string dropId = data.discoveredBossDrops[i];
                if (string.IsNullOrEmpty(dropId)) continue;
                s_discoveredDrops.Add(dropId);
                PlayerPrefs.SetInt($"{prefix}Drop_{dropId}", 1);
            }
        }

        PlayerPrefs.Save();
        if (Instance != null && Instance._isOpen)
            Instance.RefreshRows();
    }

    private static string NormalizeEntryKey(string speciesId)
    {
        if (string.IsNullOrWhiteSpace(speciesId)) return "";
        if (speciesId.StartsWith("TheUnknown", StringComparison.OrdinalIgnoreCase)) return "TheUnknownLarge";
        return speciesId.Trim();
    }

    public static int GetKillCount(string speciesId)
    {
        EnsureLoadedForActiveProfile();
        string key = NormalizeEntryKey(speciesId);
        if (string.IsNullOrEmpty(key)) return 0;
        if (s_killCounts.TryGetValue(key, out int cached)) return cached;
        if (s_hasCloudRestored) return 0;
        return PlayerPrefs.GetInt($"{ResolveScopedPrefix()}Kills_{key}", 0);
    }

    public static float GetBestClearSeconds(string speciesId)
    {
        EnsureLoadedForActiveProfile();
        string key = NormalizeEntryKey(speciesId);
        if (string.IsNullOrEmpty(key)) return 0f;
        if (s_bestClearSeconds.TryGetValue(key, out float cached)) return cached;
        if (s_hasCloudRestored) return 0f;
        return PlayerPrefs.GetFloat($"{ResolveScopedPrefix()}BestSec_{key}", 0f);
    }

    /// <summary>Records a local monster/boss kill, awards +500G First-Clear Boss Bonus, saves fastest Boss clear time, and syncs to Firestore!</summary>
    public static void NotifyLocalKill(string speciesId, bool isBoss, float fightDurationSec)
    {
        EnsureExists();
        EnsureLoadedForActiveProfile();
        string key = NormalizeEntryKey(speciesId);
        if (string.IsNullOrEmpty(key)) return;

        string prefix = ResolveScopedPrefix();
        int prevKills = GetKillCount(key);
        int newKills = prevKills + 1;
        s_killCounts[key] = newKills;
        PlayerPrefs.SetInt($"{prefix}Kills_{key}", newKills);

        if (isBoss && fightDurationSec > 1.0f && fightDurationSec < 3600f)
        {
            float prevBest = GetBestClearSeconds(key);
            if (prevBest <= 0.1f || fightDurationSec < prevBest)
            {
                s_bestClearSeconds[key] = fightDurationSec;
                PlayerPrefs.SetFloat($"{prefix}BestSec_{key}", fightDurationSec);
            }
        }
        PlayerPrefs.Save();

        if (isBoss && prevKills == 0)
        {
            var local = PlayerCombat.Local;
            if (local != null && local.IsSpawned)
            {
                local.AddGold(500, $"First Clear: {speciesId}");
                FloatingDamagePopup.SpawnWarning(
                    local.transform.position + Vector3.up * 2.5f,
                    GameLocalization.T("FIRST CLEAR BONUS +500G!", "โบนัสพิชิตครั้งแรก +500G!"),
                    new Color(1.0f, 0.86f, 0.25f, 1f), isBoss: true);
            }
        }

        // บันทึกขึ้น Local JSON + Firebase Firestore ทันที (โดยเฉพาะการฆ่าบอสหรือเปิดสมุดครั้งแรก)
        PlayerSaveManager.RequestAutoSave(isBoss ? $"BestiaryBossKill:{key}" : "BestiaryKill");

        if (Instance != null && Instance._isOpen)
            Instance.RefreshRows();
    }

    private void Update()
    {
        var local = PlayerCombat.Local;
        bool inWorld = local != null && local.IsSpawned;
        bool localDead = inWorld && local.IsDead;

        if (!inWorld || localDead)
        {
            if (_isOpen) SetOpen(false);
        }

        // ปุ่มลัด [B] วางข้างขอบขวาบนของมินิแมป ไม่ทับมินิแมป และซ่อนเมื่อเปิด Modal หรือจางลงเมื่อสู้บอส
        if (_hudToggleBtn != null)
        {
            bool showBtn = inWorld && !localDead && !_isOpen && !GameplayInput.IsBlocked;
            if (_hudToggleBtn.activeSelf != showBtn)
            {
                _hudToggleBtn.SetActive(showBtn);
                if (!showBtn) _hudToggleHovered = false;
            }
            if (showBtn && _hudToggleGroup != null)
            {
                bool inBoss = BossHudUI.Instance != null && BossHudUI.Instance.IsVisible;
                float wantAlpha = _hudToggleHovered ? 1f : (inBoss ? 0.22f : 0.74f);
                _hudToggleGroup.alpha = Mathf.MoveTowards(_hudToggleGroup.alpha, wantAlpha, Time.unscaledDeltaTime * 5f);
            }
        }

        if (!inWorld) return;

        var kb = Keyboard.current;
        if (kb == null) return;

        if (_isOpen && kb.escapeKey.wasPressedThisFrame)
        {
            GameplayInput.MarkEscapeConsumed();
            SetOpen(false);
            return;
        }

        if (kb.bKey.wasPressedThisFrame)
        {
            if (!_isOpen && (GameplayInput.IsBlocked || localDead)) return;
            SetOpen(!_isOpen);
        }
    }

    public void SetOpen(bool open)
    {
        if (open == _isOpen) return;
        if (open && GameplayInput.IsBlocked) return;
        if (open && _modalBackdrop == null) BuildUI();

        _isOpen = open;
        if (_modalBackdrop != null) _modalBackdrop.SetActive(open);

        if (open)
        {
            if (!_pushedBlocker)
            {
                _pushedBlocker = true;
                GameplayInput.PushBlocker(BlockerKey);
            }
            GameAudioManager.Play(GameSfxCue.UiOpen);
            RefreshRows();
            if (_panelRoot != null) UIModalAnimator.PlayOpen(_panelRoot);
            if (_scrollRect != null) _scrollRect.verticalNormalizedPosition = 1f;
        }
        else
        {
            if (_pushedBlocker)
            {
                _pushedBlocker = false;
                GameplayInput.PopBlocker(BlockerKey);
            }
            GameAudioManager.Play(GameSfxCue.UiClose);
        }
    }

    private void SetFilter(FilterMode mode)
    {
        if (_activeFilter == mode) return;
        _activeFilter = mode;
        GameAudioManager.Play(GameSfxCue.UiClick);
        RefreshRows();
        if (_scrollRect != null) _scrollRect.verticalNormalizedPosition = 1f;
    }

    private void RefreshHudButtonLabel()
    {
        if (_hudToggleLabel != null)
            _hudToggleLabel.text = GameLocalization.T("[B] Bestiary", "[B] สมุดบอส");
    }

    private void RefreshRows()
    {
        int discovered = 0;
        int totalBossDefeated = 0;
        int totalBossCount = 0;
        int totalMonCount = 0;

        for (int i = 0; i < Entries.Length; i++)
        {
            var e = Entries[i];
            int kills = GetKillCount(e.id);
            if (kills > 0) discovered++;
            if (e.isBoss)
            {
                totalBossCount++;
                if (kills > 0) totalBossDefeated++;
            }
            else
            {
                totalMonCount++;
            }
        }

        if (_titleText != null)
            _titleText.text = GameLocalization.T("ADVENTURER'S BESTIARY & WORLD BOSS CODEX", "สารานุกรมมอนสเตอร์และบอสโลก");

        if (_summaryText != null)
        {
            _summaryText.text = GameLocalization.Tf(
                "Discovered: {0} / {1}   •   World Bosses Cleared: {2} / {3}   •   First Boss Clear Bonus: +500 Gold",
                "ค้นพบแล้ว: {0} / {1}   •   พิชิตบอสโลก: {2} / {3}   •   โบนัสพิชิตบอสครั้งแรก: +500 ทอง",
                discovered, Entries.Length, totalBossDefeated, totalBossCount);
        }

        if (_footerHintText != null)
            _footerHintText.text = GameLocalization.T(
                "Scroll Mouse Wheel or Drag Bar to Browse   •   Press [B] or [Esc] to Close",
                "เลื่อนลูกกลิ้งเมาส์หรือลากแถบสไลด์ด้านขวาเพื่อดูทั้งหมด   •   กด [B] หรือ [Esc] เพื่อปิด");

        if (_filterLabels[0] != null)
            _filterLabels[0].text = GameLocalization.Tf("All ({0})", "ทั้งหมด ({0})", Entries.Length);
        if (_filterLabels[1] != null)
            _filterLabels[1].text = GameLocalization.Tf("World Bosses ({0})", "บอสโลก ({0})", totalBossCount);
        if (_filterLabels[2] != null)
            _filterLabels[2].text = GameLocalization.Tf("Open World ({0})", "มอนสเตอร์ ({0})", totalMonCount);

        for (int f = 0; f < _filterButtons.Length; f++)
        {
            bool active = (int)_activeFilter == f;
            if (_filterLabels[f] != null)
                _filterLabels[f].color = active ? GrimoireTheme.BrassGoldBright : GrimoireTheme.WaxSealText;
            if (_filterButtons[f] != null)
            {
                var img = _filterButtons[f].GetComponent<Image>();
                if (img != null) img.color = active ? Color.white : new Color(0.80f, 0.76f, 0.70f, 0.90f);
            }
        }

        for (int i = 0; i < Entries.Length && i < _rowUis.Count; i++)
        {
            var e = Entries[i];
            var ui = _rowUis[i];
            bool visible = _activeFilter == FilterMode.All
                || (_activeFilter == FilterMode.Bosses && e.isBoss)
                || (_activeFilter == FilterMode.Monsters && !e.isBoss);

            if (ui.root != null && ui.root.activeSelf != visible)
                ui.root.SetActive(visible);
            if (!visible) continue;

            int kills = GetKillCount(e.id);
            float bestSec = GetBestClearSeconds(e.id);

            string name = GameLocalization.T(e.displayNameEn, e.displayNameTh);
            string loc = GameLocalization.T(e.locationEn, e.locationTh);
            string mech = GameLocalization.T(e.mechanicsHintEn, e.mechanicsHintTh);
            string drops = GameLocalization.T(e.signatureDropsEn, e.signatureDropsTh);

            ui.nameText.text = $"{(e.isBoss ? "★ " : "• ")}{name}  ({e.levelRange})";
            ui.locText.text = GameLocalization.Tf("Zone: {0}", "พื้นที่: {0}", loc);
            ui.mechText.text = mech;
            ui.dropsText.text = GameLocalization.Tf("Drops: {0}", "ของดรอป: {0}", drops);

            string bestStr = string.Empty;
            if (e.isBoss && bestSec > 0.1f)
            {
                string medal = bestSec <= 45f
                    ? GameLocalization.T(" [GOLD]", " [เหรียญทอง]")
                    : (bestSec <= 90f
                        ? GameLocalization.T(" [SILVER]", " [เหรียญเงิน]")
                        : (bestSec <= 180f ? GameLocalization.T(" [BRONZE]", " [เหรียญทองแดง]") : string.Empty));
                bestStr = GameLocalization.Tf("  •  Best {0}:{1:00}{2}", "  •  เร็วสุด {0}:{1:00}{2}", Mathf.FloorToInt(bestSec / 60f), Mathf.FloorToInt(bestSec % 60f), medal);
            }
            string liveTimerTag = e.isBoss ? GetLiveBossZoneTimerBadge(e.id) : string.Empty;
            string dropTag = GetDropCollectionBadge(e.id);

            ui.statText.text = kills > 0
                ? GameLocalization.Tf("Cleared: {0}{1}{2}{3}", "พิชิต: {0}{1}{2}{3}", kills, bestStr, liveTimerTag, dropTag)
                : GameLocalization.Tf("Undiscovered{0}", "ยังไม่เคยพิชิต{0}", liveTimerTag);
            ui.statText.color = kills > 0 ? GrimoireTheme.InkEmerald : GrimoireTheme.InkMuted;
        }
    }

    /// <summary>ดึงสถานะเกิดใหม่ของบอสแบบเรียลไทม์จาก MonsterSpawnZone (พร้อมสู้ / นับถอยหลัง)</summary>
    private static string GetLiveBossZoneTimerBadge(string speciesId)
    {
        for (int i = 0; i < MonsterSpawnZone.All.Count; i++)
        {
            var z = MonsterSpawnZone.All[i];
            if (z == null || !z.IsBossZone || z.MonsterPrefab == null) continue;
            string pName = z.MonsterPrefab.name;
            if (pName.IndexOf(speciesId, System.StringComparison.OrdinalIgnoreCase) < 0 &&
                z.name.IndexOf(speciesId, System.StringComparison.OrdinalIgnoreCase) < 0)
                continue;

            float rem = z.GetRespawnRemainingSeconds();
            if (rem > 0.5f)
                return GameLocalization.Tf("  •  Respawn {0}", "  •  เกิดใหม่ {0}", z.GetFormattedRespawnTime());
            return GameLocalization.T("  •  ALIVE", "  •  พร้อมสู้");
        }
        return string.Empty;
    }

    private static string GetDropCollectionBadge(string entryId)
    {
        string[] checkIds = entryId switch
        {
            "Minotaur" => new[] { "boss_minotaur_greataxe", "boss_minotaur_horn" },
            "TheUnknownLarge" => new[] { "boss_unknown_frost_greaves", "boss_void_core" },
            "PurpleEater" => new[] { "boss_soul_eater_bulwark", "boss_soul_essence" },
            "DragonFly" => new[] { "boss_inferno_fang_blade", "boss_ember_scale" },
            "LordOfDeath" => new[] { "boss_death_sovereign_plate", "boss_death_scythe" },
            _ => null
        };
        if (checkIds == null) return "";
        EnsureLoadedForActiveProfile();
        string prefix = ResolveScopedPrefix();
        int owned = 0;
        bool newlyDiscovered = false;
        var inv = InventoryManager.Local;
        for (int i = 0; i < checkIds.Length; i++)
        {
            string id = checkIds[i];
            string prefKey = $"{prefix}Drop_{id}";
            bool hasNow = false;
            if (inv != null)
            {
                if (id == inv.EquippedWeaponId || id == inv.EquippedShieldId || id == inv.EquippedArmorId || id == inv.EquippedPantsId)
                {
                    hasNow = true;
                }
                else if (inv.Slots != null)
                {
                    for (int s = 0; s < inv.Slots.Count; s++)
                    {
                        if (!inv.Slots[s].IsEmpty && inv.Slots[s].item != null && inv.Slots[s].item.itemId == id) { hasNow = true; break; }
                    }
                }
            }
            if (hasNow)
            {
                if (s_discoveredDrops.Add(id))
                    newlyDiscovered = true;
                PlayerPrefs.SetInt(prefKey, 1);
            }
            bool unlocked = hasNow || s_discoveredDrops.Contains(id) || (!s_hasCloudRestored && PlayerPrefs.GetInt(prefKey, 0) > 0);
            if (unlocked) owned++;
        }
        if (newlyDiscovered)
        {
            PlayerPrefs.Save();
            PlayerSaveManager.RequestAutoSave("BestiaryBossDropDiscovered");
        }
        return GameLocalization.Tf("\nDrops {0}/{1}", "\nดรอป {0}/{1}", owned, checkIds.Length);
    }

    private void BuildHudShortcutButton()
    {
        if (_hudToggleBtn != null) return;
        Font font = UITheme.GetFont();
        var cGo = new GameObject("BestiaryHudButtonCanvas");
        cGo.transform.SetParent(transform, false);
        UITheme.ConfigureCanvas(cGo, UISortOrder.Minimap + 2, addRaycaster: true);

        // วางข้างขอบขวาบนของมินิแมป (Minimap x=18..222 -> วางที่ x=232, y=-20) ไม่ทับมินิแมปและห่างจาก BossHudUI (x>=540) เกิน 140px!
        var btnGo = new GameObject("BestiaryShortcutBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        btnGo.transform.SetParent(cGo.transform, false);
        var rt = (RectTransform)btnGo.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(232f, -20f);
        rt.sizeDelta = new Vector2(132f, 30f);

        var img = btnGo.GetComponent<Image>();
        var btn = btnGo.GetComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(btn, img);
        UITheme.AddShadow(btnGo, 2f);

        _hudToggleGroup = btnGo.AddComponent<CanvasGroup>();
        _hudToggleGroup.alpha = 0.74f;

        var trigger = btnGo.AddComponent<EventTrigger>();
        var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
        enter.callback.AddListener(_ => _hudToggleHovered = true);
        trigger.triggers.Add(enter);
        var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
        exit.callback.AddListener(_ => _hudToggleHovered = false);
        trigger.triggers.Add(exit);

        var txtGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        txtGo.transform.SetParent(btnGo.transform, false);
        var trt = (RectTransform)txtGo.transform;
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(6f, 2f);
        trt.offsetMax = new Vector2(-6f, -2f);
        _hudToggleLabel = txtGo.GetComponent<Text>();
        _hudToggleLabel.font = font;
        _hudToggleLabel.fontSize = 12;
        _hudToggleLabel.fontStyle = FontStyle.Bold;
        _hudToggleLabel.alignment = TextAnchor.MiddleCenter;
        _hudToggleLabel.color = GrimoireTheme.BrassGoldBright;
        _hudToggleLabel.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(_hudToggleLabel);
        UITheme.AddOutline(txtGo);

        btn.onClick.AddListener(() => SetOpen(!_isOpen));
        btnGo.SetActive(false);
        _hudToggleBtn = btnGo;
    }

    private void BuildUI()
    {
        Font font = UITheme.GetFont();
        var cGo = new GameObject("BestiaryCanvas");
        cGo.transform.SetParent(transform, false);
        UITheme.ConfigureCanvas(cGo, UISortOrder.NpcModal + 6, addRaycaster: true);
        _canvas = cGo.GetComponent<Canvas>();

        // พื้นหลังมืด DeskScrim เต็มจอ (คลิกนอกกรอบเพื่อปิดได้)
        var scrimGo = new GameObject("BestiaryBackdrop", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        scrimGo.transform.SetParent(cGo.transform, false);
        _modalBackdrop = scrimGo;
        var srt = (RectTransform)scrimGo.transform;
        srt.anchorMin = Vector2.zero;
        srt.anchorMax = Vector2.one;
        srt.offsetMin = Vector2.zero;
        srt.offsetMax = Vector2.zero;
        scrimGo.GetComponent<Image>().color = GrimoireTheme.DeskScrim;
        var scrimBtn = scrimGo.GetComponent<Button>();
        scrimBtn.transition = Selectable.Transition.None;
        scrimBtn.onClick.AddListener(() => SetOpen(false));

        // กรอบปกหนัง Grimoire (1140x730 ปลอดภัยทุกจอ 1920x1080 / 16:9 / 16:10)
        var panel = new GameObject("BestiaryPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        panel.transform.SetParent(scrimGo.transform, false);
        _panelRoot = panel;
        var prt = (RectTransform)panel.transform;
        prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 0.5f);
        prt.sizeDelta = new Vector2(1140f, 730f);
        var pImg = panel.GetComponent<Image>();
        Sprite leather = GrimoireTheme.GetLeatherCoverSprite();
        if (leather != null)
            GrimoireTheme.ApplySliced(pImg, leather, Color.white);
        else
            UITheme.ApplySlicedStyle(pImg, new Color(0.16f, 0.11f, 0.08f, 0.98f));
        UITheme.AddShadow(panel, 5f);

        // หน้ากระดาษพาร์ชเมนต์ด้านใน
        var pageGo = new GameObject("ParchmentInner", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        pageGo.transform.SetParent(panel.transform, false);
        var pageRt = (RectTransform)pageGo.transform;
        pageRt.anchorMin = Vector2.zero;
        pageRt.anchorMax = Vector2.one;
        pageRt.offsetMin = new Vector2(20f, 20f);
        pageRt.offsetMax = new Vector2(-20f, -20f);
        var pageImg = pageGo.GetComponent<Image>();
        Sprite parchment = GrimoireTheme.GetParchmentPageSprite();
        if (parchment != null)
            GrimoireTheme.ApplySliced(pageImg, parchment, Color.white);
        else
            UITheme.ApplySlicedStyle(pageImg, GrimoireTheme.ParchmentLight);

        // หัวข้อใหญ่ด้านบน
        var titleGo = new GameObject("Title", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        titleGo.transform.SetParent(pageRt, false);
        var trt = (RectTransform)titleGo.transform;
        trt.anchorMin = new Vector2(0f, 1f);
        trt.anchorMax = new Vector2(1f, 1f);
        trt.pivot = new Vector2(0.5f, 1f);
        trt.anchoredPosition = new Vector2(0f, -14f);
        trt.sizeDelta = new Vector2(-120f, 32f);
        _titleText = titleGo.GetComponent<Text>();
        _titleText.font = font;
        _titleText.fontSize = 21;
        _titleText.fontStyle = FontStyle.Bold;
        _titleText.alignment = TextAnchor.MiddleCenter;
        _titleText.color = GrimoireTheme.InkCrimson;
        _titleText.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(_titleText);

        // ปุ่มปิด [×] มุมขวาบน
        var closeGo = new GameObject("CloseBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        closeGo.transform.SetParent(pageRt, false);
        var clRt = (RectTransform)closeGo.transform;
        clRt.anchorMin = clRt.anchorMax = clRt.pivot = new Vector2(1f, 1f);
        clRt.anchoredPosition = new Vector2(-14f, -12f);
        clRt.sizeDelta = new Vector2(36f, 36f);
        var clImg = closeGo.GetComponent<Image>();
        var clBtn = closeGo.GetComponent<Button>();
        GrimoireTheme.ApplyCloseIconButton(clBtn, clImg);
        clBtn.onClick.AddListener(() => SetOpen(false));

        // สรุปสถิติการค้นพบและพิชิตบอส
        var sumGo = new GameObject("Summary", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        sumGo.transform.SetParent(pageRt, false);
        var sumRt = (RectTransform)sumGo.transform;
        sumRt.anchorMin = new Vector2(0f, 1f);
        sumRt.anchorMax = new Vector2(1f, 1f);
        sumRt.pivot = new Vector2(0.5f, 1f);
        sumRt.anchoredPosition = new Vector2(0f, -48f);
        sumRt.sizeDelta = new Vector2(-48f, 24f);
        _summaryText = sumGo.GetComponent<Text>();
        _summaryText.font = font;
        _summaryText.fontSize = 13;
        _summaryText.fontStyle = FontStyle.Bold;
        _summaryText.alignment = TextAnchor.MiddleCenter;
        _summaryText.color = GrimoireTheme.InkSecondary;
        _summaryText.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(_summaryText);

        // เส้นประดับทอง
        var divGo = new GameObject("GoldDivider", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        divGo.transform.SetParent(pageRt, false);
        var divImg = divGo.GetComponent<Image>();
        Sprite divSp = GrimoireTheme.GetDividerGoldSprite();
        divImg.sprite = divSp != null ? divSp : UITheme.GetFillSprite();
        divImg.color = divSp != null ? Color.white : GrimoireTheme.BrassGold;
        divImg.raycastTarget = false;
        var drt = divImg.rectTransform;
        drt.anchorMin = new Vector2(0f, 1f);
        drt.anchorMax = new Vector2(1f, 1f);
        drt.pivot = new Vector2(0.5f, 1f);
        drt.anchoredPosition = new Vector2(0f, -74f);
        drt.sizeDelta = new Vector2(-48f, divSp != null ? 10f : 2f);

        // แถบปุ่มกรอง 3 หมวด (ทั้งหมด / บอสโลก / มอนสเตอร์)
        float tabW = 200f;
        float tabGap = 12f;
        float totalTabsW = tabW * 3f + tabGap * 2f;
        float startX = -totalTabsW * 0.5f + tabW * 0.5f;
        for (int f = 0; f < 3; f++)
        {
            int captured = f;
            var fGo = new GameObject($"FilterTab_{f}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            fGo.transform.SetParent(pageRt, false);
            var frt = (RectTransform)fGo.transform;
            frt.anchorMin = frt.anchorMax = frt.pivot = new Vector2(0.5f, 1f);
            frt.anchoredPosition = new Vector2(startX + f * (tabW + tabGap), -90f);
            frt.sizeDelta = new Vector2(tabW, 34f);

            var fImg = fGo.GetComponent<Image>();
            var fBtn = fGo.GetComponent<Button>();
            GrimoireTheme.ApplySpriteSwapWoodButton(fBtn, fImg);
            fBtn.onClick.AddListener(() => SetFilter((FilterMode)captured));
            _filterButtons[f] = fBtn;

            var lblGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            lblGo.transform.SetParent(frt, false);
            var lrt = (RectTransform)lblGo.transform;
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = new Vector2(6f, 2f);
            lrt.offsetMax = new Vector2(-6f, -2f);
            var lbl = lblGo.GetComponent<Text>();
            lbl.font = font;
            lbl.fontSize = 13;
            lbl.fontStyle = FontStyle.Bold;
            lbl.alignment = TextAnchor.MiddleCenter;
            lbl.raycastTarget = false;
            GameLocalization.EnsureThaiVerticalSafe(lbl);
            _filterLabels[f] = lbl;
        }

        // กล่องรายการพร้อม ScrollRect + Mask + Scrollbar ทองเหลือง (ไม่ล้นจอไม่ว่าจะมีกี่ตัว!)
        var scrollHost = new GameObject("BestiaryScrollHost", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        scrollHost.transform.SetParent(pageRt, false);
        var hostRt = (RectTransform)scrollHost.transform;
        hostRt.anchorMin = Vector2.zero;
        hostRt.anchorMax = Vector2.one;
        hostRt.offsetMin = new Vector2(22f, 44f);
        hostRt.offsetMax = new Vector2(-22f, -134f);
        var hostImg = scrollHost.GetComponent<Image>();
        Sprite insetSp = GrimoireTheme.GetParchmentInsetSprite();
        if (insetSp != null)
            GrimoireTheme.ApplySliced(hostImg, insetSp, new Color(0.96f, 0.92f, 0.84f, 0.92f));
        else
            hostImg.color = new Color(0.86f, 0.80f, 0.70f, 0.55f);

        var viewportGo = new GameObject("Viewport", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Mask));
        viewportGo.transform.SetParent(hostRt, false);
        var vpRt = (RectTransform)viewportGo.transform;
        vpRt.anchorMin = Vector2.zero;
        vpRt.anchorMax = Vector2.one;
        vpRt.offsetMin = new Vector2(8f, 8f);
        vpRt.offsetMax = new Vector2(-24f, -8f);
        viewportGo.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.01f);
        viewportGo.GetComponent<Mask>().showMaskGraphic = false;

        var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        contentGo.transform.SetParent(vpRt, false);
        _listContent = (RectTransform)contentGo.transform;
        _listContent.anchorMin = new Vector2(0f, 1f);
        _listContent.anchorMax = new Vector2(1f, 1f);
        _listContent.pivot = new Vector2(0.5f, 1f);
        _listContent.anchoredPosition = Vector2.zero;
        _listContent.sizeDelta = Vector2.zero;

        var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
        vlg.spacing = 8f;
        vlg.padding = new RectOffset(4, 4, 4, 4);
        vlg.childControlWidth = true;
        vlg.childControlHeight = false;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        var csf = contentGo.GetComponent<ContentSizeFitter>();
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // แถบสไลด์ Scrollbar ด้านขวา (ลากเลื่อนได้ + กดลูกกลิ้งเมาส์ได้)
        var sbGo = new GameObject("VerticalScrollbar", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Scrollbar));
        sbGo.transform.SetParent(hostRt, false);
        var sbRt = (RectTransform)sbGo.transform;
        sbRt.anchorMin = new Vector2(1f, 0f);
        sbRt.anchorMax = new Vector2(1f, 1f);
        sbRt.pivot = new Vector2(1f, 0.5f);
        sbRt.offsetMin = new Vector2(-18f, 10f);
        sbRt.offsetMax = new Vector2(-6f, -10f);
        var sbTrackImg = sbGo.GetComponent<Image>();
        UITheme.ApplySlicedStyle(sbTrackImg, new Color(0.24f, 0.17f, 0.11f, 0.55f));

        var slidingArea = new GameObject("SlidingArea", typeof(RectTransform));
        slidingArea.transform.SetParent(sbRt, false);
        var saRt = (RectTransform)slidingArea.transform;
        saRt.anchorMin = Vector2.zero;
        saRt.anchorMax = Vector2.one;
        saRt.offsetMin = new Vector2(1f, 2f);
        saRt.offsetMax = new Vector2(-1f, -2f);

        var handleGo = new GameObject("Handle", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        handleGo.transform.SetParent(saRt, false);
        var hdlRt = (RectTransform)handleGo.transform;
        hdlRt.anchorMin = Vector2.zero;
        hdlRt.anchorMax = Vector2.one;
        hdlRt.offsetMin = Vector2.zero;
        hdlRt.offsetMax = Vector2.zero;
        var handleImg = handleGo.GetComponent<Image>();
        UITheme.ApplySlicedStyle(handleImg, GrimoireTheme.BrassGold);

        var scrollbar = sbGo.GetComponent<Scrollbar>();
        scrollbar.direction = Scrollbar.Direction.BottomToTop;
        scrollbar.handleRect = hdlRt;
        scrollbar.targetGraphic = handleImg;

        _scrollRect = scrollHost.AddComponent<ScrollRect>();
        _scrollRect.viewport = vpRt;
        _scrollRect.content = _listContent;
        _scrollRect.horizontal = false;
        _scrollRect.vertical = true;
        _scrollRect.movementType = ScrollRect.MovementType.Clamped;
        _scrollRect.scrollSensitivity = 36f;
        _scrollRect.verticalScrollbar = scrollbar;
        _scrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;

        // สร้างการ์ดรายการมอนสเตอร์ & บอสทั้งหมดใน Content (มี ScrollRect เลื่อนได้อิสระ)
        _rowUis.Clear();
        for (int i = 0; i < Entries.Length; i++)
        {
            var e = Entries[i];
            var rGo = new GameObject($"Row_{e.id}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(LayoutElement));
            rGo.transform.SetParent(_listContent, false);
            rGo.GetComponent<LayoutElement>().preferredHeight = e.isBoss ? 72f : 62f;

            var rowBg = rGo.GetComponent<Image>();
            Color rowTint = e.isBoss
                ? new Color(1.00f, 0.94f, 0.84f, 0.98f)
                : new Color(0.97f, 0.94f, 0.87f, 0.94f);
            if (insetSp != null)
                GrimoireTheme.ApplySliced(rowBg, insetSp, rowTint);
            else
                rowBg.color = rowTint;
            rowBg.raycastTarget = false;

            // แถบสีซ้ายบ่งบอกธาตุ/บอส
            var acc = new GameObject("Accent", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            acc.transform.SetParent(rGo.transform, false);
            var art = (RectTransform)acc.transform;
            art.anchorMin = new Vector2(0f, 0f);
            art.anchorMax = new Vector2(0f, 1f);
            art.pivot = new Vector2(0f, 0.5f);
            art.offsetMin = new Vector2(4f, 4f);
            art.offsetMax = new Vector2(10f, -4f);
            var accImg = acc.GetComponent<Image>();
            accImg.color = e.accent;
            accImg.raycastTarget = false;

            // คอลัมน์ซ้าย: ชื่อ + โซนที่พบ
            var nameTxt = MakeRowText(rGo.transform, "Name", font, 14, FontStyle.Bold, TextAnchor.MiddleLeft,
                e.isBoss ? GrimoireTheme.InkCrimson : GrimoireTheme.InkPrimary,
                new Vector2(0f, 0.48f), new Vector2(0.34f, 1f), new Vector2(18f, 0f), new Vector2(-4f, -4f));

            var locTxt = MakeRowText(rGo.transform, "Location", font, 11, FontStyle.Bold, TextAnchor.MiddleLeft,
                GrimoireTheme.InkSecondary,
                new Vector2(0f, 0f), new Vector2(0.34f, 0.48f), new Vector2(18f, 4f), new Vector2(-4f, 0f));

            // คอลัมน์กลาง: เมคานิกสู้ + ของดรอปประจำตัว
            var mechTxt = MakeRowText(rGo.transform, "Mech", font, 12, FontStyle.Bold, TextAnchor.MiddleLeft,
                GrimoireTheme.InkPrimary,
                new Vector2(0.34f, 0.48f), new Vector2(0.81f, 1f), new Vector2(6f, 0f), new Vector2(-6f, -4f));
            mechTxt.horizontalOverflow = HorizontalWrapMode.Wrap;

            var dropsTxt = MakeRowText(rGo.transform, "Drops", font, 11, FontStyle.Italic, TextAnchor.MiddleLeft,
                new Color(0.14f, 0.36f, 0.54f, 1f),
                new Vector2(0.34f, 0f), new Vector2(0.81f, 0.48f), new Vector2(6f, 4f), new Vector2(-6f, 0f));
            dropsTxt.horizontalOverflow = HorizontalWrapMode.Wrap;

            // คอลัมน์ขวา: สถิติการพิชิต + เวลาเร็วสุด + เช็กลิสต์ดรอป
            var statTxt = MakeRowText(rGo.transform, "Stats", font, 12, FontStyle.Bold, TextAnchor.MiddleRight,
                GrimoireTheme.InkEmerald,
                new Vector2(0.81f, 0f), new Vector2(1f, 1f), new Vector2(4f, 4f), new Vector2(-14f, -4f));

            _rowUis.Add(new BestiaryRowUI
            {
                root = rGo,
                nameText = nameTxt,
                locText = locTxt,
                mechText = mechTxt,
                dropsText = dropsTxt,
                statText = statTxt
            });
        }

        // ข้อความแนะนำด้านล่าง
        var footGo = new GameObject("FooterHint", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        footGo.transform.SetParent(pageRt, false);
        var footRt = (RectTransform)footGo.transform;
        footRt.anchorMin = new Vector2(0f, 0f);
        footRt.anchorMax = new Vector2(1f, 0f);
        footRt.pivot = new Vector2(0.5f, 0f);
        footRt.anchoredPosition = new Vector2(0f, 12f);
        footRt.sizeDelta = new Vector2(-48f, 24f);
        _footerHintText = footGo.GetComponent<Text>();
        _footerHintText.font = font;
        _footerHintText.fontSize = 12;
        _footerHintText.fontStyle = FontStyle.Italic;
        _footerHintText.alignment = TextAnchor.MiddleCenter;
        _footerHintText.color = GrimoireTheme.InkMuted;
        _footerHintText.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(_footerHintText);

        scrimGo.SetActive(false);
    }

    private static Text MakeRowText(Transform parent, string name, Font font, int size, FontStyle style,
        TextAnchor align, Color col, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;
        var t = go.GetComponent<Text>();
        t.font = font;
        t.fontSize = size;
        t.fontStyle = style;
        t.alignment = align;
        t.color = col;
        t.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(t);
        return t;
    }
}
