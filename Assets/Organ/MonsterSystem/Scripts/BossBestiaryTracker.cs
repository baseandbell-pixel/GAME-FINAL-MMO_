using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Persistent Monster &amp; World Boss Bestiary / Codex + First-Clear Bonus (+500G) + Fastest Kill Timer!
/// Press [B] in-game to open/close the Monster &amp; Boss Codex (shows every monster/boss, location, mechanics,
/// signature drops, kill count, and fastest boss clear time).
/// </summary>
[DisallowMultipleComponent]
public class BossBestiaryTracker : MonoBehaviour
{
    public static BossBestiaryTracker Instance { get; private set; }

    public struct BestiaryEntry
    {
        public string id;
        public string displayName;
        public string levelRange;
        public string location;
        public string mechanicsHint;
        public string signatureDrops;
        public bool isBoss;
        public Color accent;
    }

    private static readonly BestiaryEntry[] Entries =
    {
        new BestiaryEntry { id = "Slime", displayName = "Slime", levelRange = "Lv.1–3", location = "Starter Meadow", mechanicsHint = "Leaves Toxic Acid Pool on death • Mixed Ranged/Shaman", signatureDrops = "Slime Acid Gel, Healing Potion", isBoss = false, accent = new Color(0.35f, 0.92f, 0.45f) },
        new BestiaryEntry { id = "Goblin", displayName = "Goblin", levelRange = "Lv.3–6", location = "North Woods", mechanicsHint = "Rallies nearby Goblins <55% HP • Fast Skirmisher", signatureDrops = "Goblin Lucky Charm, Healing Potion", isBoss = false, accent = new Color(0.65f, 0.88f, 0.32f) },
        new BestiaryEntry { id = "TurtleShell", displayName = "Turtle Shell", levelRange = "Lv.6–9", location = "East Coast", mechanicsHint = "Reflects 25% Thorns when Guarding (Use Heavy Break!)", signatureDrops = "Hardened Turtle Carapace, Stamina Elixir", isBoss = false, accent = new Color(0.28f, 0.80f, 0.72f) },
        new BestiaryEntry { id = "Orc", displayName = "Orc Warrior", levelRange = "Lv.9–12", location = "West Frontier", mechanicsHint = "Guard + Counter-Attack • Camp Shaman Healer", signatureDrops = "Orc War Tusk, Stamina Elixir", isBoss = false, accent = new Color(0.84f, 0.56f, 0.24f) },
        new BestiaryEntry { id = "Troll", displayName = "Cave Troll", levelRange = "Lv.13–16", location = "Troll Ridge", mechanicsHint = "Super Armor Brute • Heavy Ground Smashes", signatureDrops = "Troll Regen Blood, Purify Elixir", isBoss = false, accent = new Color(0.68f, 0.52f, 0.36f) },
        new BestiaryEntry { id = "Golem", displayName = "Stone Golem", levelRange = "Lv.16–19", location = "Highland Ruins", mechanicsHint = "Weak to Heavy / Combo 3+ (+35% Armor Crack DMG)", signatureDrops = "Golem Stone Core, Purify Elixir", isBoss = false, accent = new Color(0.72f, 0.74f, 0.78f) },
        new BestiaryEntry { id = "BossOgre", displayName = "Boss Ogre", levelRange = "Lv.18–20", location = "Corrupted Ruins", mechanicsHint = "Jumpable Ground Slam + 360° Parryable Cleave", signatureDrops = "Sovereign GreatSword, Dragon-Slayer Plate", isBoss = true, accent = new Color(0.92f, 0.36f, 0.22f) },
        new BestiaryEntry { id = "Minotaur", displayName = "Minotaur (Colosseum Warbull)", levelRange = "Lv.21–24", location = "Ancient Colosseum (SE)", mechanicsHint = "Bulldozer Charge (Knockback) • P2: Jumpable 3-Wave Tremor", signatureDrops = "Colosseum Warbull Greataxe, Minotaur Warhorn", isBoss = true, accent = new Color(0.96f, 0.48f, 0.16f) },
        new BestiaryEntry { id = "TheUnknownLarge", displayName = "The Unknown Trio (Small/Med/Large)", levelRange = "Lv.22–26", location = "Snow Boss Arena (SW)", mechanicsHint = "3 Roles (Dash/Rift/Tank) • CHILL • P2: Cross-Rift & Tremor", signatureDrops = "Frost Void Strider Greaves, Frost Void Core", isBoss = true, accent = new Color(0.28f, 0.86f, 1.00f) },
        new BestiaryEntry { id = "PurpleEater", displayName = "Purple Eater (Soul Dragon)", levelRange = "Lv.24–27", location = "Crystal Altar (West)", mechanicsHint = "Soul Drain Lifesteal • P2: Vortex Pull + Parryable Nova", signatureDrops = "Soul-Devourer Aegis, Soul Dragon Elixir", isBoss = true, accent = new Color(0.74f, 0.24f, 1.00f) },
        new BestiaryEntry { id = "DragonFly", displayName = "Dragon Fly (Inferno Sky Dragon)", levelRange = "Lv.25–28", location = "Red Boss Arena (NE)", mechanicsHint = "Flying Hover Dragon • BURN (Roll 2x) • P2: Skyfire Dive", signatureDrops = "Inferno Skyfang GreatSword, Ember Skyfire Tonic", isBoss = true, accent = new Color(1.00f, 0.32f, 0.10f) },
        new BestiaryEntry { id = "LordOfDeath", displayName = "Lord of the Death", levelRange = "Lv.26–30", location = "Boneyard Marsh (East)", mechanicsHint = "CURSE (-50% Heal; use Purify!) • P2: Summons Undead", signatureDrops = "Sovereign Reaper Scythe, Sovereign Boneyard Plate", isBoss = true, accent = new Color(0.24f, 0.96f, 0.56f) }
    };

    private Canvas _canvas;
    private GameObject _panelRoot;
    private GameObject _hudToggleBtn;
    private Text _summaryText;
    private readonly List<Text> _rowStatTexts = new List<Text>();
    private bool _isOpen;

    public static BossBestiaryTracker EnsureExists()
    {
        if (Instance != null) return Instance;
        var go = new GameObject("BossBestiaryTracker");
        DontDestroyOnLoad(go);
        return go.AddComponent<BossBestiaryTracker>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        BuildHudShortcutButton();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private static string NormalizeEntryKey(string speciesId)
    {
        if (string.IsNullOrWhiteSpace(speciesId)) return "";
        if (speciesId.StartsWith("TheUnknown", StringComparison.OrdinalIgnoreCase)) return "TheUnknownLarge";
        return speciesId.Trim();
    }

    public static int GetKillCount(string speciesId) => PlayerPrefs.GetInt($"MMO_Bestiary_Kills_{NormalizeEntryKey(speciesId)}", 0);
    public static float GetBestClearSeconds(string speciesId) => PlayerPrefs.GetFloat($"MMO_Bestiary_BestSec_{NormalizeEntryKey(speciesId)}", 0f);

    /// <summary>Records a local monster/boss kill, awards +500G First-Clear Boss Bonus, and saves fastest Boss clear time!</summary>
    public static void NotifyLocalKill(string speciesId, bool isBoss, float fightDurationSec)
    {
        EnsureExists();
        string key = NormalizeEntryKey(speciesId);
        if (string.IsNullOrEmpty(key)) return;

        int prevKills = GetKillCount(key);
        int newKills = prevKills + 1;
        PlayerPrefs.SetInt($"MMO_Bestiary_Kills_{key}", newKills);

        if (isBoss && fightDurationSec > 1.0f && fightDurationSec < 3600f)
        {
            float prevBest = GetBestClearSeconds(key);
            if (prevBest <= 0.1f || fightDurationSec < prevBest)
                PlayerPrefs.SetFloat($"MMO_Bestiary_BestSec_{key}", fightDurationSec);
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

        if (Instance != null && Instance._isOpen)
            Instance.RefreshRows();
    }

    private void Update()
    {
        bool inWorld = PlayerCombat.Local != null && PlayerCombat.Local.IsSpawned;
        if (_hudToggleBtn != null && _hudToggleBtn.activeSelf != inWorld)
            _hudToggleBtn.SetActive(inWorld);
        if (!inWorld)
        {
            if (_isOpen) SetOpen(false);
            return;
        }

        var kb = Keyboard.current;
        if (kb == null) return;

        if (_isOpen && kb.escapeKey.wasPressedThisFrame)
        {
            SetOpen(false);
            return;
        }

        if (kb.bKey.wasPressedThisFrame)
        {
            if (!_isOpen && GameplayInput.IsBlocked) return;
            SetOpen(!_isOpen);
        }
    }

    public void SetOpen(bool open)
    {
        if (open && _panelRoot == null) BuildUI();
        _isOpen = open;
        if (_panelRoot != null) _panelRoot.SetActive(open);
        if (open) RefreshRows();
    }

    private void RefreshRows()
    {
        int discovered = 0;
        int totalBossDefeated = 0;
        int totalBossCount = 0;

        for (int i = 0; i < Entries.Length && i < _rowStatTexts.Count; i++)
        {
            var e = Entries[i];
            int kills = GetKillCount(e.id);
            float bestSec = GetBestClearSeconds(e.id);
            if (kills > 0) discovered++;
            if (e.isBoss)
            {
                totalBossCount++;
                if (kills > 0) totalBossDefeated++;
            }

            string bestStr = (e.isBoss && bestSec > 0.1f)
                ? $" | Best {Mathf.FloorToInt(bestSec / 60f)}:{Mathf.FloorToInt(bestSec % 60f):00}"
                : "";
            string dropTag = GetDropCollectionBadge(e.id);
            _rowStatTexts[i].text = kills > 0
                ? $"Killed: {kills}{bestStr}{dropTag}"
                : GameLocalization.T("Undiscovered", "ยังไม่เคยพิชิต");
            _rowStatTexts[i].color = kills > 0 ? new Color(0.55f, 1.0f, 0.68f, 1f) : new Color(0.65f, 0.62f, 0.58f, 0.85f);
        }

        if (_summaryText != null)
        {
            _summaryText.text = GameLocalization.Tf(
                "MONSTER & BOSS BESTIARY  •  Discovered {0}/{1}  •  Bosses Cleared {2}/{3}  •  Press [B] / [Esc] to Close",
                "สารานุกรมมอนสเตอร์ & บอส  •  ค้นพบ {0}/{1}  •  พิชิตบอส {2}/{3}  •  กด [B] หรือ [Esc] เพื่อปิด",
                discovered, Entries.Length, totalBossDefeated, totalBossCount);
        }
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
        int owned = 0;
        var inv = InventoryManager.Local;
        for (int i = 0; i < checkIds.Length; i++)
        {
            string id = checkIds[i];
            string prefKey = $"MMO_Bestiary_Drop_{id}";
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
            if (hasNow) PlayerPrefs.SetInt(prefKey, 1);
            if (hasNow || PlayerPrefs.GetInt(prefKey, 0) > 0) owned++;
        }
        return $"  |  Drops {owned}/{checkIds.Length}";
    }

    private void BuildHudShortcutButton()
    {
        if (_hudToggleBtn != null) return;
        Font font = UITheme.GetFont();
        var cGo = new GameObject("BestiaryHudButtonCanvas");
        cGo.transform.SetParent(transform, false);
        var hudCanvas = cGo.AddComponent<Canvas>();
        hudCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        hudCanvas.sortingOrder = UISortOrder.BossHud + 1;
        var scaler = cGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        cGo.AddComponent<GraphicRaycaster>();

        var btnGo = new GameObject("BestiaryShortcutBtn", typeof(RectTransform), typeof(Image), typeof(Button));
        btnGo.transform.SetParent(cGo.transform, false);
        var rt = (RectTransform)btnGo.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(18f, -214f);
        rt.sizeDelta = new Vector2(158f, 30f);
        UITheme.ApplySlicedStyle(btnGo.GetComponent<Image>(), new Color(0.11f, 0.08f, 0.09f, 0.88f));

        var txtGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
        txtGo.transform.SetParent(btnGo.transform, false);
        var trt = (RectTransform)txtGo.transform;
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = Vector2.zero;
        trt.offsetMax = Vector2.zero;
        var txt = txtGo.GetComponent<Text>();
        txt.font = font;
        txt.fontSize = 13;
        txt.fontStyle = FontStyle.Bold;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.color = GrimoireTheme.BrassGoldBright;
        txt.text = GameLocalization.T("[B] Bestiary", "[B] สมุดบอส & มอน");
        UITheme.AddOutline(txtGo);

        btnGo.GetComponent<Button>().onClick.AddListener(() => SetOpen(!_isOpen));
        _hudToggleBtn = btnGo;
    }

    private void BuildUI()
    {
        Font font = UITheme.GetFont();
        var cGo = new GameObject("BestiaryCanvas");
        cGo.transform.SetParent(transform, false);
        _canvas = cGo.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = UISortOrder.BossHud + 10;

        var scaler = cGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        cGo.AddComponent<GraphicRaycaster>();

        var panel = new GameObject("BestiaryPanel", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(cGo.transform, false);
        _panelRoot = panel;
        var prt = (RectTransform)panel.transform;
        prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 0.5f);
        prt.sizeDelta = new Vector2(1180f, 760f);
        var pImg = panel.GetComponent<Image>();
        UITheme.ApplySlicedStyle(pImg, new Color(0.08f, 0.06f, 0.07f, 0.96f));

        // Header bar
        var headerGo = new GameObject("Header", typeof(RectTransform), typeof(Text));
        headerGo.transform.SetParent(panel.transform, false);
        var hrt = (RectTransform)headerGo.transform;
        hrt.anchorMin = new Vector2(0f, 1f);
        hrt.anchorMax = new Vector2(1f, 1f);
        hrt.pivot = new Vector2(0.5f, 1f);
        hrt.anchoredPosition = new Vector2(0f, -12f);
        hrt.sizeDelta = new Vector2(-40f, 36f);
        _summaryText = headerGo.GetComponent<Text>();
        _summaryText.font = font;
        _summaryText.fontSize = 18;
        _summaryText.fontStyle = FontStyle.Bold;
        _summaryText.alignment = TextAnchor.MiddleCenter;
        _summaryText.color = GrimoireTheme.BrassGoldBright;
        UITheme.AddShadow(headerGo, 1.5f);

        // Scrollable/stacked list of all 14 entries
        float startY = -58f;
        float rowH = 47f;
        _rowStatTexts.Clear();
        for (int i = 0; i < Entries.Length; i++)
        {
            var e = Entries[i];
            var rGo = new GameObject($"Row_{e.id}", typeof(RectTransform), typeof(Image));
            rGo.transform.SetParent(panel.transform, false);
            var rrt = (RectTransform)rGo.transform;
            rrt.anchorMin = new Vector2(0f, 1f);
            rrt.anchorMax = new Vector2(1f, 1f);
            rrt.pivot = new Vector2(0.5f, 1f);
            rrt.anchoredPosition = new Vector2(0f, startY - i * (rowH + 3f));
            rrt.sizeDelta = new Vector2(-36f, rowH);
            rGo.GetComponent<Image>().color = e.isBoss
                ? new Color(0.14f, 0.09f, 0.09f, 0.92f)
                : new Color(0.11f, 0.10f, 0.11f, 0.88f);

            // Left accent strip
            var acc = new GameObject("Accent", typeof(RectTransform), typeof(Image));
            acc.transform.SetParent(rGo.transform, false);
            var art = (RectTransform)acc.transform;
            art.anchorMin = new Vector2(0f, 0f);
            art.anchorMax = new Vector2(0f, 1f);
            art.pivot = new Vector2(0f, 0.5f);
            art.sizeDelta = new Vector2(6f, 0f);
            acc.GetComponent<Image>().color = e.accent;

            // Title + Location
            var tGo = new GameObject("Name", typeof(RectTransform), typeof(Text));
            tGo.transform.SetParent(rGo.transform, false);
            var trt = (RectTransform)tGo.transform;
            trt.anchorMin = new Vector2(0f, 0.5f);
            trt.anchorMax = new Vector2(0.36f, 1f);
            trt.offsetMin = new Vector2(14f, 0f);
            trt.offsetMax = Vector2.zero;
            var tTxt = tGo.GetComponent<Text>();
            tTxt.font = font;
            tTxt.fontSize = 14;
            tTxt.fontStyle = FontStyle.Bold;
            tTxt.alignment = TextAnchor.MiddleLeft;
            tTxt.color = e.isBoss ? Color.Lerp(e.accent, Color.white, 0.45f) : UITheme.TextPrimary;
            tTxt.text = $"{(e.isBoss ? "★ " : "")}{e.displayName}  ({e.levelRange})";

            // Location subtitle
            var locGo = new GameObject("Location", typeof(RectTransform), typeof(Text));
            locGo.transform.SetParent(rGo.transform, false);
            var lrt = (RectTransform)locGo.transform;
            lrt.anchorMin = new Vector2(0f, 0f);
            lrt.anchorMax = new Vector2(0.36f, 0.5f);
            lrt.offsetMin = new Vector2(14f, 0f);
            lrt.offsetMax = Vector2.zero;
            var lTxt = locGo.GetComponent<Text>();
            lTxt.font = font;
            lTxt.fontSize = 11;
            lTxt.alignment = TextAnchor.MiddleLeft;
            lTxt.color = new Color(0.80f, 0.78f, 0.72f, 0.90f);
            lTxt.text = $"Zone: {e.location}";

            // Mechanics + Drops
            var mGo = new GameObject("Mech", typeof(RectTransform), typeof(Text));
            mGo.transform.SetParent(rGo.transform, false);
            var mrt = (RectTransform)mGo.transform;
            mrt.anchorMin = new Vector2(0.36f, 0.5f);
            mrt.anchorMax = new Vector2(0.82f, 1f);
            mrt.offsetMin = new Vector2(6f, 0f);
            mrt.offsetMax = Vector2.zero;
            var mTxt = mGo.GetComponent<Text>();
            mTxt.font = font;
            mTxt.fontSize = 12;
            mTxt.alignment = TextAnchor.MiddleLeft;
            mTxt.color = new Color(1.0f, 0.90f, 0.68f, 0.95f);
            mTxt.text = e.mechanicsHint;

            var dGo = new GameObject("Drops", typeof(RectTransform), typeof(Text));
            dGo.transform.SetParent(rGo.transform, false);
            var drt = (RectTransform)dGo.transform;
            drt.anchorMin = new Vector2(0.36f, 0f);
            drt.anchorMax = new Vector2(0.82f, 0.5f);
            drt.offsetMin = new Vector2(6f, 0f);
            drt.offsetMax = Vector2.zero;
            var dTxt = dGo.GetComponent<Text>();
            dTxt.font = font;
            dTxt.fontSize = 11;
            dTxt.alignment = TextAnchor.MiddleLeft;
            dTxt.color = new Color(0.68f, 0.88f, 1.0f, 0.92f);
            dTxt.text = $"Drops: {e.signatureDrops}";

            // Kill Count & Best Clear Time
            var sGo = new GameObject("Stats", typeof(RectTransform), typeof(Text));
            sGo.transform.SetParent(rGo.transform, false);
            var srt = (RectTransform)sGo.transform;
            srt.anchorMin = new Vector2(0.82f, 0f);
            srt.anchorMax = new Vector2(1f, 1f);
            srt.offsetMin = Vector2.zero;
            srt.offsetMax = new Vector2(-12f, 0f);
            var sTxt = sGo.GetComponent<Text>();
            sTxt.font = font;
            sTxt.fontSize = 13;
            sTxt.fontStyle = FontStyle.Bold;
            sTxt.alignment = TextAnchor.MiddleRight;
            _rowStatTexts.Add(sTxt);
        }

        panel.SetActive(false);
    }
}
