using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// ข้อมูล 1 ช่อง Profile ของผู้เล่น — ผูกขาดกับตัวละคร 1 ตัวถาวรเมื่อสร้าง (ไม่สามารถสลับตัวใน Profile เดิมได้)
/// </summary>
[Serializable]
public class CharacterProfileSlotData
{
    public int slotIndex;
    public bool isCreated;
    public string profileName = "";
    public int characterId = (int)CharacterIdentityId.Aurelia;
    public int appearanceCode;
    public long createdUtcTicks;
    public long lastPlayedUtcTicks;
    public long deletedUtcTicks;

    public CharacterIdentityId CharacterIdentity =>
        Enum.IsDefined(typeof(CharacterIdentityId), (byte)characterId)
            ? (CharacterIdentityId)(byte)characterId
            : CharacterIdentityId.Aurelia;
}

/// <summary>
/// ข้อมูลสรุปสำหรับแสดงบนการ์ด Profile ในหน้า Popup ก่อนเกิด
/// </summary>
public struct CharacterProfileSummary
{
    public int SlotIndex;
    public bool IsCreated;
    public string ProfileName;
    public CharacterIdentityId CharacterId;
    public int Level;
    public int Experience;
    public int Gold;
    public int StatSTR;
    public int StatVIT;
    public int StatEND;
    public int StatAGI;
    public bool HasSaveFile;
    public string EquippedWeaponId;
    public string EquippedShieldId;
    public string EquippedArmorId;
    public string EquippedPantsId;
    public int EquippedWeaponEnhancement;
    public int AppearanceCode;
}

[Serializable]
public class CharacterProfileManifest
{
    public int schemaVersion = 1;
    public string accountKey = "";
    public int lastSelectedSlot = -1;
    public List<CharacterProfileSlotData> slots = new List<CharacterProfileSlotData>();
}

/// <summary>
/// ศูนย์กลางจัดการ Profile ตัวละครแบบแยกเซฟ 100% (Anti-Counter-Pick / Multi-Profile System):
///   - ผู้เล่น 1 บัญชีมีช่อง Profile ได้สูงสุด 3 ช่อง (Slot 0, 1, 2)
///   - แต่ละ Profile ผูกติดกับตัวละคร 1 ตัวถาวรตั้งแต่ตอนสร้าง (Aurelia หรือ Elara) ห้ามเปลี่ยนตัวใน Profile เดิม
///   - หากต้องการเล่นอีกตัวละคร ต้องสร้าง Profile ใหม่ซึ่งจะแยกไฟล์เซฟ (และเอกสาร Cloud) เริ่มต้นใหม่ทั้งหมดตั้งแต่ Lv.1 / 0 Gold
///   - เมื่อกดเข้าสู่โลกแล้ว จะล็อกตัวละครตลอดรอบการเล่นนี้ (IsLockedInWorld = true) ป้องกันการสลับตัวแก้ทางกลางเกม
/// </summary>
public static class CharacterProfileManager
{
    public const int MaxProfileSlots = 3;

    public static int ActiveProfileSlot { get; private set; } = -1;
    public static CharacterIdentityId ActiveCharacterId { get; private set; } = CharacterIdentityId.Aurelia;
    public static long ActiveProfileCreatedUtcTicks { get; private set; }
    public static long ActiveProfileDeletedUtcTicks { get; private set; }
    public static bool HasSelectedProfileForSession { get; private set; }
    public static bool IsLockedInWorld { get; private set; }
    public static int PendingLobbyProfileSlot { get; private set; } = -1;

    public static event Action<int, CharacterIdentityId> ProfileConfirmedForSession;
    public static event Action ActiveProfileVisualsChanged;

    public static void NotifyProfileVisualsChanged()
    {
        ActiveProfileVisualsChanged?.Invoke();
    }

    private static bool _sceneHooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        ActiveProfileSlot = -1;
        ActiveCharacterId = CharacterIdentityId.Aurelia;
        ActiveProfileCreatedUtcTicks = 0L;
        ActiveProfileDeletedUtcTicks = 0L;
        HasSelectedProfileForSession = false;
        IsLockedInWorld = false;
        PendingLobbyProfileSlot = -1;
        ProfileConfirmedForSession = null;
        ActiveProfileVisualsChanged = null;
        _sceneHooked = false;
    }

    /// <summary>บันทึกช่องโปรไฟล์ที่ผู้เล่นเลือกไว้จากหน้า Lobby เพื่อใช้เข้าเกมทันทีเมื่อกด PLAY</summary>
    public static void SetPendingLobbyProfileSlot(int slotIndex)
    {
        EnsureSceneHook();
        PendingLobbyProfileSlot = Mathf.Clamp(slotIndex, 0, MaxProfileSlots - 1);
        ActiveProfileVisualsChanged?.Invoke();
    }

    public static bool HasAnyCreatedProfile(string baseAccountKey = null)
    {
        var manifest = LoadOrCreateManifest(baseAccountKey);
        for (int i = 0; i < manifest.slots.Count; i++)
        {
            if (manifest.slots[i].isCreated) return true;
        }
        return false;
    }

    /// <summary>คืนช่องโปรไฟล์ที่ใช้งานอยู่ หรือสร้างโปรไฟล์เริ่มต้นให้โดยอัตโนมัติเพื่อให้กด PLAY จาก Lobby เข้าเล่นได้ทันที</summary>
    public static int EnsureActiveOrDefaultProfileSlot(string baseAccountKey = null)
    {
        string accountKey = string.IsNullOrEmpty(baseAccountKey)
            ? PlayerSaveManager.ResolveBaseAccountKey()
            : baseAccountKey;
        var manifest = LoadOrCreateManifest(accountKey);

        if (PendingLobbyProfileSlot >= 0 && PendingLobbyProfileSlot < manifest.slots.Count && manifest.slots[PendingLobbyProfileSlot].isCreated)
            return PendingLobbyProfileSlot;

        if (manifest.lastSelectedSlot >= 0 && manifest.lastSelectedSlot < manifest.slots.Count && manifest.slots[manifest.lastSelectedSlot].isCreated)
            return manifest.lastSelectedSlot;

        for (int i = 0; i < manifest.slots.Count; i++)
        {
            if (manifest.slots[i].isCreated)
            {
                manifest.lastSelectedSlot = i;
                SaveManifest(manifest, accountKey);
                return i;
            }
        }

        string defaultName = GoogleAPI.instance != null && !string.IsNullOrWhiteSpace(GoogleAPI.instance.username)
            ? GoogleAPI.instance.username
            : "Adventurer";
        TryCreateProfile(0, CharacterIdentityId.Aurelia, defaultName, out _, accountKey);
        return 0;
    }

    /// <summary>บันทึกตัวละครที่เลือกใน Lobby โดยยังไม่ล็อก IsLockedInWorld จนกว่าจะเข้าฉากเกมจริง</summary>
    public static bool SelectLobbySlotWithoutWorldLock(int slotIndex, string baseAccountKey = null)
    {
        EnsureSceneHook();
        if (slotIndex < 0 || slotIndex >= MaxProfileSlots) return false;
        string accountKey = string.IsNullOrEmpty(baseAccountKey)
            ? PlayerSaveManager.ResolveBaseAccountKey()
            : baseAccountKey;
        var manifest = LoadOrCreateManifest(accountKey);
        if (!manifest.slots[slotIndex].isCreated) return false;

        manifest.lastSelectedSlot = slotIndex;
        SaveManifest(manifest, accountKey);
        PendingLobbyProfileSlot = slotIndex;
        return true;
    }

    private static void EnsureSceneHook()
    {
        if (_sceneHooked) return;
        _sceneHooked = true;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        bool isLobby = !string.IsNullOrEmpty(scene.name) &&
                       scene.name.StartsWith("Lobby", StringComparison.OrdinalIgnoreCase);

        if (isLobby)
        {
            if (mode == LoadSceneMode.Single)
            {
                ResetSessionSelection();
                PendingLobbyProfileSlot = -1;
            }
            return;
        }

        bool isGameplayScene = mode == LoadSceneMode.Single ||
                               (!string.IsNullOrEmpty(scene.name) &&
                                (scene.name.Equals("MMORPG_WorldMap", StringComparison.OrdinalIgnoreCase) ||
                                 scene.name.Equals("Dev_Kulpat", StringComparison.OrdinalIgnoreCase)));
        if (!isGameplayScene && PendingLobbyProfileSlot < 0) return;

        ResetSessionSelection();
        if (PendingLobbyProfileSlot >= 0)
        {
            int slotToUse = PendingLobbyProfileSlot;
            PendingLobbyProfileSlot = -1;
            TryConfirmProfileForSession(slotToUse, out _);
        }
    }

    /// <summary>รีเซ็ตสถานะการเลือก Profile สำหรับรอบการเล่นใหม่ (ใช้ตอนเปลี่ยนฉากหรือใน Unit Test)</summary>
    public static void ResetSessionSelection()
    {
        ActiveProfileSlot = -1;
        ActiveCharacterId = CharacterIdentityId.Aurelia;
        ActiveProfileCreatedUtcTicks = 0L;
        ActiveProfileDeletedUtcTicks = 0L;
        HasSelectedProfileForSession = false;
        IsLockedInWorld = false;
    }

    /// <summary>
    /// อัปเดตข้อมูลเมตาของช่องโปรไฟล์ให้ตรงกับไฟล์เซฟจริงที่กู้คืนมาจากเครื่องหรือ Firestore Cloud
    /// ป้องกันไม่ให้ _profiles.json ที่เพิ่งสร้างใหม่ไปปฏิเสธหรือรีเซ็ตเซฟที่ผู้เล่นฟาร์มไว้แล้ว
    /// </summary>
    public static void AdoptRecoveredSaveMetadata(int slotIndex, PlayerSaveData data, string baseAccountKey = null)
    {
        if (data == null || slotIndex < 0 || slotIndex >= MaxProfileSlots) return;

        string accountKey = string.IsNullOrEmpty(baseAccountKey)
            ? PlayerSaveManager.ResolveBaseAccountKey()
            : baseAccountKey;
        var manifest = LoadOrCreateManifest(accountKey);
        var slot = manifest.slots[slotIndex];

        CharacterIdentityId recoveredId = Enum.IsDefined(typeof(CharacterIdentityId), (byte)data.characterIdentityId)
            ? (CharacterIdentityId)(byte)data.characterIdentityId
            : slot.CharacterIdentity;

        slot.isCreated = true;
        slot.characterId = (int)recoveredId;
        if (!string.IsNullOrWhiteSpace(data.playerName) &&
            (string.IsNullOrWhiteSpace(slot.profileName) || slot.profileName == "Adventurer"))
        {
            slot.profileName = data.playerName;
        }
        if (data.profileCreatedUtcTicks > 0L)
            slot.createdUtcTicks = data.profileCreatedUtcTicks;
        slot.deletedUtcTicks = 0L;
        slot.lastPlayedUtcTicks = DateTime.UtcNow.Ticks;
        manifest.lastSelectedSlot = slotIndex;
        SaveManifest(manifest, accountKey);

        if (ActiveProfileSlot == slotIndex)
        {
            ActiveCharacterId = recoveredId;
            if (slot.createdUtcTicks > 0L)
                ActiveProfileCreatedUtcTicks = slot.createdUtcTicks;
            ActiveProfileDeletedUtcTicks = 0L;
        }
    }

    public static void ClearPendingLobbyProfileSlot()
    {
        PendingLobbyProfileSlot = -1;
    }

    /// <summary>สร้างชื่อคีย์เซฟที่แยกเฉพาะแต่ละ Profile (Slot 0 คงคีย์เดิมเพื่อไม่ให้เซฟเก่าหาย, Slot 1+ แยกไฟล์ใหม่หมด)</summary>
    public static string ResolveSaveKeyForSlot(string baseAccountKey, int slotIndex)
    {
        string safeBase = string.IsNullOrEmpty(baseAccountKey) ? "LocalSandboxPlayer" : baseAccountKey;
        int clamped = Mathf.Clamp(slotIndex, 0, MaxProfileSlots - 1);
        return clamped == 0 ? safeBase : $"{safeBase}_p{clamped + 1}";
    }

    /// <summary>ชื่อเอกสาร Firestore แยกต่อ Profile ("save" สำหรับ Profile 1, "save_p2" / "save_p3" สำหรับ Profile 2-3)</summary>
    public static string ResolveFirestoreDocNameForSlot(int slotIndex)
    {
        return slotIndex <= 0 ? "save" : $"save_p{slotIndex + 1}";
    }

    public static string ResolveFirestoreDocNameForActiveSlot()
    {
        return ResolveFirestoreDocNameForSlot(ActiveProfileSlot);
    }

    public static string GetManifestPath(string baseAccountKey)
    {
        string safeBase = string.IsNullOrEmpty(baseAccountKey) ? "LocalSandboxPlayer" : baseAccountKey;
        foreach (char c in Path.GetInvalidFileNameChars())
            safeBase = safeBase.Replace(c, '_');
        string dir = PlayerSaveManager.GetSaveDirectory();
        return Path.Combine(dir, safeBase + "_profiles.json");
    }

    /// <summary>โหลดรายการ Profile ทั้ง 3 ช่องของบัญชีปัจจุบัน (รวมถึง Auto-Migrate เซฟเก่าเข้า Profile 1 อัตโนมัติ)</summary>
    public static CharacterProfileManifest LoadOrCreateManifest(string baseAccountKey = null)
    {
        EnsureSceneHook();
        string accountKey = string.IsNullOrEmpty(baseAccountKey)
            ? PlayerSaveManager.ResolveBaseAccountKey()
            : baseAccountKey;

        string path = GetManifestPath(accountKey);
        CharacterProfileManifest manifest = null;

        if (File.Exists(path))
        {
            try
            {
                string raw = File.ReadAllText(path);
                if (!string.IsNullOrWhiteSpace(raw))
                    manifest = JsonUtility.FromJson<CharacterProfileManifest>(raw);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[CharacterProfileManager] Failed reading profile manifest '{path}': {ex.Message}");
            }
        }

        bool dirty = false;
        if (manifest == null)
        {
            manifest = new CharacterProfileManifest
            {
                schemaVersion = 1,
                accountKey = accountKey,
                lastSelectedSlot = -1,
                slots = new List<CharacterProfileSlotData>()
            };
            dirty = true;
        }

        if (manifest.slots == null) manifest.slots = new List<CharacterProfileSlotData>();
        while (manifest.slots.Count < MaxProfileSlots)
        {
            manifest.slots.Add(new CharacterProfileSlotData
            {
                slotIndex = manifest.slots.Count,
                isCreated = false,
                profileName = "",
                characterId = (int)CharacterIdentityId.Aurelia
            });
            dirty = true;
        }

        // Auto-Migrate / Auto-Recover เซฟเดิมครบทั้ง 3 ช่อง (Slot 0, 1, 2) หากไฟล์เซฟมีอยู่บนเครื่องแล้วแต่ _profiles.json หายหรือถูกรีเซ็ต
        for (int s = 0; s < MaxProfileSlots; s++)
        {
            if (manifest.slots[s].isCreated) continue;

            string slotSaveKey = ResolveSaveKeyForSlot(accountKey, s);
            PlayerSaveData existing = LoadSavePreviewSafe(slotSaveKey);
            if (existing != null && existing.hasInitializedOnce)
            {
                CharacterIdentityId migratedId = Enum.IsDefined(typeof(CharacterIdentityId), (byte)existing.characterIdentityId)
                    ? (CharacterIdentityId)(byte)existing.characterIdentityId
                    : CharacterIdentityId.Aurelia;

                manifest.slots[s].isCreated = true;
                manifest.slots[s].characterId = (int)migratedId;
                manifest.slots[s].profileName = !string.IsNullOrWhiteSpace(existing.playerName)
                    ? existing.playerName
                    : CharacterRosterCatalog.Get(migratedId).DisplayName;
                manifest.slots[s].createdUtcTicks = existing.profileCreatedUtcTicks > 0
                    ? existing.profileCreatedUtcTicks
                    : (existing.lastSavedUtcTicks > 0 ? existing.lastSavedUtcTicks : DateTime.UtcNow.Ticks);
                manifest.slots[s].lastPlayedUtcTicks = existing.lastSavedUtcTicks > 0 ? existing.lastSavedUtcTicks : DateTime.UtcNow.Ticks;
                if (manifest.lastSelectedSlot < 0) manifest.lastSelectedSlot = s;
                dirty = true;
                Debug.Log($"[CharacterProfileManager] Auto-recovered existing save '{slotSaveKey}' (Lv.{existing.level}) -> Profile Slot {s + 1} ({migratedId}).");
            }
        }

        if (dirty) SaveManifest(manifest, accountKey);
        return manifest;
    }

    public static void SaveManifest(CharacterProfileManifest manifest, string baseAccountKey = null)
    {
        if (manifest == null) return;
        string accountKey = string.IsNullOrEmpty(baseAccountKey)
            ? PlayerSaveManager.ResolveBaseAccountKey()
            : baseAccountKey;
        manifest.accountKey = accountKey;

        try
        {
            string dir = PlayerSaveManager.GetSaveDirectory();
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            string path = GetManifestPath(accountKey);
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonUtility.ToJson(manifest, true));
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[CharacterProfileManager] SaveManifest failed: {ex.Message}");
        }
    }

    public static CharacterProfileSummary GetSlotSummary(int slotIndex, string baseAccountKey = null)
    {
        string accountKey = string.IsNullOrEmpty(baseAccountKey)
            ? PlayerSaveManager.ResolveBaseAccountKey()
            : baseAccountKey;
        var manifest = LoadOrCreateManifest(accountKey);
        int clamped = Mathf.Clamp(slotIndex, 0, MaxProfileSlots - 1);
        var slot = manifest.slots[clamped];

        var summary = new CharacterProfileSummary
        {
            SlotIndex = clamped,
            IsCreated = slot.isCreated,
            ProfileName = slot.profileName,
            CharacterId = slot.CharacterIdentity,
            Level = 1,
            Gold = 0,
            HasSaveFile = false,
            AppearanceCode = slot.appearanceCode
        };

        if (slot.isCreated)
        {
            string saveKey = ResolveSaveKeyForSlot(accountKey, clamped);
            PlayerSaveData save = LoadSavePreviewSafe(saveKey);
            if (save != null && save.hasInitializedOnce)
            {
                summary.Level = Mathf.Max(1, save.level);
                summary.Experience = Mathf.Max(0, save.experience);
                summary.Gold = Mathf.Max(0, save.gold);
                summary.StatSTR = Mathf.Max(0, save.statSTR);
                summary.StatVIT = Mathf.Max(0, save.statVIT);
                summary.StatEND = Mathf.Max(0, save.statEND);
                summary.StatAGI = Mathf.Max(0, save.statAGI);
                summary.HasSaveFile = true;
                ExtractEquippedLoadout(save, out summary.EquippedWeaponId, out summary.EquippedShieldId, out summary.EquippedArmorId, out summary.EquippedPantsId, out summary.EquippedWeaponEnhancement);
            }
        }

        return summary;
    }

    public static void ExtractEquippedLoadout(PlayerSaveData save, out string weaponId, out string shieldId, out string armorId, out string pantsId, out int weaponEnhancement)
    {
        weaponId = string.Empty;
        shieldId = string.Empty;
        armorId = string.Empty;
        pantsId = string.Empty;
        weaponEnhancement = 0;

        if (save == null || save.equippedSlots == null) return;
        for (int i = 0; i < save.equippedSlots.Count; i++)
        {
            var eq = save.equippedSlots[i];
            if (eq == null || string.IsNullOrEmpty(eq.itemId)) continue;
            switch ((EquipmentSlotType)eq.slotType)
            {
                case EquipmentSlotType.Sword:
                    weaponId = eq.itemId;
                    weaponEnhancement = Mathf.Clamp(eq.enhancementLevel, 0, EnhancementSystem.MaxEnhancementLevel);
                    break;
                case EquipmentSlotType.Shield:
                    shieldId = eq.itemId;
                    break;
                case EquipmentSlotType.Armor:
                    armorId = eq.itemId;
                    break;
                case EquipmentSlotType.Pants:
                    pantsId = eq.itemId;
                    break;
            }
        }
    }

    /// <summary>บันทึกการแต่งตัวละคร (เพศ/ทรงผม/หนวด/สีผม/สีผิว/สีตา) ลงช่องโปรไฟล์และแจ้งซิงก์ทุกหน้าจอทันที</summary>
    public static bool TrySaveProfileAppearance(int slotIndex, CharacterAppearanceConfig appearance, string baseAccountKey = null)
    {
        if (slotIndex < 0 || slotIndex >= MaxProfileSlots) return false;
        string accountKey = string.IsNullOrEmpty(baseAccountKey)
            ? PlayerSaveManager.ResolveBaseAccountKey()
            : baseAccountKey;
        var manifest = LoadOrCreateManifest(accountKey);
        if (manifest == null || manifest.slots == null || slotIndex >= manifest.slots.Count) return false;
        var slot = manifest.slots[slotIndex];
        if (!slot.isCreated) return false;

        slot.appearanceCode = appearance.PackToInt();
        SaveManifest(manifest, accountKey);
        ActiveProfileVisualsChanged?.Invoke();
        return true;
    }

    /// <summary>ดึงรหัสแต่งตัวละครของโปรไฟล์ที่เลือกอยู่ (หรือโปรไฟล์ล่าสุดของฮีโร่นั้น)</summary>
    public static int GetActiveHeroAppearanceCode(CharacterIdentityId heroId, string baseAccountKey = null)
    {
        string accountKey = string.IsNullOrEmpty(baseAccountKey)
            ? PlayerSaveManager.ResolveBaseAccountKey()
            : baseAccountKey;
        var manifest = LoadOrCreateManifest(accountKey);
        if (manifest == null || manifest.slots == null) return 0;

        int preferredSlot = HasSelectedProfileForSession
            ? ActiveProfileSlot
            : (PendingLobbyProfileSlot >= 0 ? PendingLobbyProfileSlot : manifest.lastSelectedSlot);
        if (preferredSlot >= 0 && preferredSlot < manifest.slots.Count)
        {
            var s = manifest.slots[preferredSlot];
            if (s != null && s.isCreated && s.CharacterIdentity == heroId)
                return s.appearanceCode;
        }

        int bestSlot = -1;
        long bestTicks = -1;
        for (int i = 0; i < manifest.slots.Count; i++)
        {
            var slot = manifest.slots[i];
            if (slot == null || !slot.isCreated || slot.CharacterIdentity != heroId) continue;
            if (slot.lastPlayedUtcTicks >= bestTicks)
            {
                bestTicks = slot.lastPlayedUtcTicks;
                bestSlot = i;
            }
        }
        return bestSlot >= 0 ? manifest.slots[bestSlot].appearanceCode : 0;
    }

    /// <summary>
    /// ดึงชุดเกราะ/กางเกง/อาวุธ/โล่ที่สวมอยู่จริงของโปรไฟล์ที่เลือกอยู่ (หรือโปรไฟล์ล่าสุดของฮีโร่นั้น) เพื่อลิงก์ให้ตรงกันทุกหน้าจอ (หน้าแรก / เลือกตัวละคร / Lobby / ในเกม)
    /// </summary>
    public static bool TryGetActiveHeroEquippedLoadout(CharacterIdentityId heroId, out string weaponId, out string shieldId, out string armorId, out string pantsId, out int weaponEnhancement, string baseAccountKey = null)
    {
        weaponId = string.Empty;
        shieldId = string.Empty;
        armorId = string.Empty;
        pantsId = string.Empty;
        weaponEnhancement = 0;

        string accountKey = string.IsNullOrEmpty(baseAccountKey)
            ? PlayerSaveManager.ResolveBaseAccountKey()
            : baseAccountKey;
        var manifest = LoadOrCreateManifest(accountKey);
        if (manifest == null || manifest.slots == null) return false;

        int preferredSlot = HasSelectedProfileForSession
            ? ActiveProfileSlot
            : (PendingLobbyProfileSlot >= 0 ? PendingLobbyProfileSlot : manifest.lastSelectedSlot);
        if (preferredSlot >= 0 && preferredSlot < manifest.slots.Count)
        {
            var s = GetSlotSummary(preferredSlot, accountKey);
            if (s.IsCreated && s.CharacterId == heroId)
            {
                weaponId = s.EquippedWeaponId ?? string.Empty;
                shieldId = s.EquippedShieldId ?? string.Empty;
                armorId = s.EquippedArmorId ?? string.Empty;
                pantsId = s.EquippedPantsId ?? string.Empty;
                weaponEnhancement = s.EquippedWeaponEnhancement;
                return true;
            }
        }

        // หากช่องที่เลือกอยู่เป็นอีกตัวละคร (เช่น Elara) ให้ค้นหาโปรไฟล์ของฮีโร่ที่ระบุซึ่งเล่นล่าสุดแทน
        int bestSlot = -1;
        long bestTicks = -1;
        for (int i = 0; i < manifest.slots.Count; i++)
        {
            var slot = manifest.slots[i];
            if (slot == null || !slot.isCreated || slot.CharacterIdentity != heroId) continue;
            if (slot.lastPlayedUtcTicks >= bestTicks)
            {
                bestTicks = slot.lastPlayedUtcTicks;
                bestSlot = i;
            }
        }
        if (bestSlot >= 0)
        {
            var s = GetSlotSummary(bestSlot, accountKey);
            weaponId = s.EquippedWeaponId ?? string.Empty;
            shieldId = s.EquippedShieldId ?? string.Empty;
            armorId = s.EquippedArmorId ?? string.Empty;
            pantsId = s.EquippedPantsId ?? string.Empty;
            weaponEnhancement = s.EquippedWeaponEnhancement;
            return true;
        }

        return false;
    }

    /// <summary>
    /// สร้าง Profile ใหม่ในช่องที่ว่างอยู่ พร้อมล็อกตัวละครประจำ Profile ถาวรและล้างไฟล์เซฟค้างเก่า (ถ้ามี) เพื่อให้เริ่มใหม่ Lv.1 100%
    /// </summary>
    public static bool TryCreateProfile(int slotIndex, CharacterIdentityId characterId, string customName, out string error, string baseAccountKey = null, int initialAppearanceCode = 0)
    {
        error = string.Empty;
        if (IsLockedInWorld)
        {
            error = "Cannot create or switch profiles while already inside the world.";
            return false;
        }
        if (slotIndex < 0 || slotIndex >= MaxProfileSlots)
        {
            error = "Invalid profile slot.";
            return false;
        }

        string accountKey = string.IsNullOrEmpty(baseAccountKey)
            ? PlayerSaveManager.ResolveBaseAccountKey()
            : baseAccountKey;
        var manifest = LoadOrCreateManifest(accountKey);
        var slot = manifest.slots[slotIndex];

        if (slot.isCreated)
        {
            error = "This profile slot is already locked to a character. Create a new profile in another slot to play a different character.";
            return false;
        }

        var roster = CharacterRosterCatalog.Get(characterId);
        string cleanName = string.IsNullOrWhiteSpace(customName) ? $"{roster.DisplayName} #{slotIndex + 1}" : customName.Trim();
        if (cleanName.Length > 18) cleanName = cleanName.Substring(0, 18);

        // ป้องกันการเผลอลบไฟล์เซฟเก่าที่ผู้เล่นฟาร์มไว้แล้วหากช่องนี้ไม่ได้ถูกกดลบโดยตั้งใจ (deletedUtcTicks == 0)
        string existingKey = ResolveSaveKeyForSlot(accountKey, slotIndex);
        PlayerSaveData existingProgressed = slot.deletedUtcTicks == 0L ? LoadSavePreviewSafe(existingKey) : null;
        bool preserveExistingSave = existingProgressed != null &&
                                    existingProgressed.hasInitializedOnce &&
                                    (existingProgressed.level > 1 || existingProgressed.saveRevision > 1 || existingProgressed.gold > 0);
        if (!preserveExistingSave)
        {
            // ล้างไฟล์เซฟของช่องนี้ให้สะอาดเอี่ยมเฉพาะกรณีสร้างใหม่จริงหลังลบหรือยังไม่มีเซฟเดิม
            DeleteSlotSaveFiles(accountKey, slotIndex);
        }

        long nowTicks = DateTime.UtcNow.Ticks;
        slot.isCreated = true;
        slot.characterId = preserveExistingSave && Enum.IsDefined(typeof(CharacterIdentityId), (byte)existingProgressed.characterIdentityId)
            ? existingProgressed.characterIdentityId
            : (int)characterId;
        slot.profileName = preserveExistingSave && !string.IsNullOrWhiteSpace(existingProgressed.playerName)
            ? existingProgressed.playerName
            : cleanName;
        slot.createdUtcTicks = preserveExistingSave && existingProgressed.profileCreatedUtcTicks > 0L
            ? existingProgressed.profileCreatedUtcTicks
            : nowTicks;
        slot.appearanceCode = initialAppearanceCode;
        slot.lastPlayedUtcTicks = nowTicks;
        manifest.lastSelectedSlot = slotIndex;

        SaveManifest(manifest, accountKey);
        Debug.Log(preserveExistingSave
            ? $"[CharacterProfileManager] Preserved existing progressed save '{existingKey}' (Lv.{existingProgressed.level}) in Profile Slot {slotIndex + 1}."
            : $"[CharacterProfileManager] Created NEW Profile Slot {slotIndex + 1}: '{cleanName}' locked to {characterId} (Fresh Lv.1 start).");
        return true;
    }

    /// <summary>
    /// ยืนยันเลือก Profile เพื่อเข้าสู่โลกและล็อกตัวละครตลอดเซสชันนี้ (กันเปลี่ยนตัวแก้ทางไปๆมาๆในเกม)
    /// </summary>
    public static bool TryConfirmProfileForSession(int slotIndex, out string error, string baseAccountKey = null)
    {
        EnsureSceneHook();
        error = string.Empty;

        if (IsLockedInWorld)
        {
            error = "Character is already locked for this session. Return to menu to choose another profile.";
            return false;
        }
        if (slotIndex < 0 || slotIndex >= MaxProfileSlots)
        {
            error = "Invalid profile slot.";
            return false;
        }

        string accountKey = string.IsNullOrEmpty(baseAccountKey)
            ? PlayerSaveManager.ResolveBaseAccountKey()
            : baseAccountKey;
        var manifest = LoadOrCreateManifest(accountKey);
        var slot = manifest.slots[slotIndex];

        if (!slot.isCreated)
        {
            error = "Selected profile slot is empty.";
            return false;
        }

        slot.lastPlayedUtcTicks = DateTime.UtcNow.Ticks;
        manifest.lastSelectedSlot = slotIndex;
        SaveManifest(manifest, accountKey);

        ActiveProfileSlot = slotIndex;
        ActiveCharacterId = slot.CharacterIdentity;
        ActiveProfileCreatedUtcTicks = slot.createdUtcTicks;
        ActiveProfileDeletedUtcTicks = slot.deletedUtcTicks;
        HasSelectedProfileForSession = true;
        IsLockedInWorld = true;

        Debug.Log($"[CharacterProfileManager] LOCKED Session Profile Slot {slotIndex + 1} ('{slot.profileName}') -> Character={ActiveCharacterId}, SaveKey='{ResolveSaveKeyForSlot(accountKey, slotIndex)}'.");
        ProfileConfirmedForSession?.Invoke(ActiveProfileSlot, ActiveCharacterId);
        ActiveProfileVisualsChanged?.Invoke();
        return true;
    }

    /// <summary>ลบ Profile ในช่องที่เลือกพร้อมไฟล์เซฟของช่องนั้น (ทำได้เฉพาะก่อนเข้าโลกเท่านั้น)</summary>
    public static bool TryDeleteProfile(int slotIndex, out string error, string baseAccountKey = null)
    {
        error = string.Empty;
        if (IsLockedInWorld)
        {
            error = "Cannot delete profile while in the world.";
            return false;
        }
        if (slotIndex < 0 || slotIndex >= MaxProfileSlots)
        {
            error = "Invalid profile slot.";
            return false;
        }

        string accountKey = string.IsNullOrEmpty(baseAccountKey)
            ? PlayerSaveManager.ResolveBaseAccountKey()
            : baseAccountKey;
        var manifest = LoadOrCreateManifest(accountKey);
        var slot = manifest.slots[slotIndex];
        if (!slot.isCreated) return true;

        DeleteSlotSaveFiles(accountKey, slotIndex);
        PlayerSaveManager.RequestDeleteCloudSlot(slotIndex);
        QuestSystemManager.RequestDeleteCloudQuestsForSlot(slotIndex);
        slot.isCreated = false;
        slot.profileName = "";
        slot.characterId = (int)CharacterIdentityId.Aurelia;
        slot.appearanceCode = 0;
        slot.createdUtcTicks = 0;
        slot.lastPlayedUtcTicks = 0;
        slot.deletedUtcTicks = DateTime.UtcNow.Ticks;
        if (manifest.lastSelectedSlot == slotIndex) manifest.lastSelectedSlot = -1;

        SaveManifest(manifest, accountKey);
        Debug.Log($"[CharacterProfileManager] Deleted Profile Slot {slotIndex + 1} and its local save files.");
        return true;
    }

    private static void DeleteSlotSaveFiles(string accountKey, int slotIndex)
    {
        try
        {
            string saveKey = ResolveSaveKeyForSlot(accountKey, slotIndex);
            string path = PlayerSaveManager.GetSavePath(saveKey);
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
            if (File.Exists(path + ".tmp")) File.Delete(path + ".tmp");
            string scopedQuestPath = QuestSystemManager.GetLocalQuestSavePath(slotIndex, accountKey);
            if (File.Exists(scopedQuestPath)) File.Delete(scopedQuestPath);
            string legacyQuestPath = Path.Combine(Application.persistentDataPath, $"LocalQuestProgress_p{slotIndex + 1}.json");
            if (File.Exists(legacyQuestPath)) File.Delete(legacyQuestPath);
            DailyCheckInManager.ClearPrefsForSaveKey(saveKey);
            FishingEnvironment.ClearMysticConsumedForSaveKey(saveKey);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[CharacterProfileManager] Failed deleting slot {slotIndex} save files: {ex.Message}");
        }
    }

    private static PlayerSaveData LoadSavePreviewSafe(string saveKey)
    {
        try
        {
            string path = PlayerSaveManager.GetSavePath(saveKey);
            if (!File.Exists(path)) return null;
            string raw = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(raw)) return null;
            return JsonUtility.FromJson<PlayerSaveData>(raw);
        }
        catch
        {
            return null;
        }
    }
}
