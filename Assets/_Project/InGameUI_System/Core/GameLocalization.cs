using System;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

public enum GameLanguage
{
    English = 0,
    Thai = 1
}

/// <summary>
/// ระบบแปลภาษาในเกมแบบเต็มรูปแบบ (อังกฤษ <-> ไทย) เปลี่ยนทันทีทั้งชุดและบันทึกลง PlayerPrefs อัตโนมัติ
/// พร้อมฟอนต์ TMP Dynamic OS Fallback รองรับสระและวรรณยุกต์ภาษาไทยครบถ้วนโดยไม่ขึ้นกรอบสี่เหลี่ยม
/// </summary>
public static class GameLocalization
{
    private const string PrefLanguage = "GameOpt_Language";

    public static GameLanguage Current { get; private set; } = GameLanguage.English;
    public static bool IsThai => Current == GameLanguage.Thai;

    public static event Action LanguageChanged;

    private static bool _loaded;
    private static TMP_FontAsset _thaiTmpFont;
    private static bool _thaiTmpTried;
    private static readonly System.Collections.Generic.HashSet<TMP_FontAsset> _touchedParentFonts =
        new System.Collections.Generic.HashSet<TMP_FontAsset>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatic()
    {
        CleanupRuntimeFallbacks();
        _loaded = false;
        LanguageChanged = null;
        _thaiTmpFont = null;
        _thaiTmpTried = false;
        _touchedParentFonts.Clear();
    }

#if UNITY_EDITOR
    [UnityEditor.InitializeOnLoadMethod]
    private static void RegisterEditorPlayModeCleanup()
    {
        UnityEditor.EditorApplication.playModeStateChanged -= OnEditorPlayModeStateChanged;
        UnityEditor.EditorApplication.playModeStateChanged += OnEditorPlayModeStateChanged;
    }

    private static void OnEditorPlayModeStateChanged(UnityEditor.PlayModeStateChange state)
    {
        if (state == UnityEditor.PlayModeStateChange.ExitingPlayMode ||
            state == UnityEditor.PlayModeStateChange.EnteredEditMode)
        {
            CleanupRuntimeFallbacks();
            _thaiTmpFont = null;
            _thaiTmpTried = false;
            _touchedParentFonts.Clear();
        }
    }
#endif

    private static void CleanupRuntimeFallbacks()
    {
        try
        {
            if (TMP_Settings.fallbackFontAssets != null)
                SanitizeFallbackList(TMP_Settings.fallbackFontAssets, removeRuntimeOnes: true);
        }
        catch { }

        foreach (var parent in _touchedParentFonts)
        {
            if (parent == null) continue;
            try
            {
                if (parent.fallbackFontAssetTable != null)
                    SanitizeFallbackList(parent.fallbackFontAssetTable, removeRuntimeOnes: true);
            }
            catch { }
        }
    }

    private static bool IsFontAssetHealthy(TMP_FontAsset fa)
    {
        if (fa == null) return false;
        try
        {
            if (fa.material == null) return false;
            var textures = fa.atlasTextures;
            if (textures == null || textures.Length == 0 || textures[0] == null) return false;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsRuntimeThaiFont(TMP_FontAsset fa)
    {
        if (fa == null) return false;
        try
        {
            string n = fa.name;
            return !string.IsNullOrEmpty(n) && n.StartsWith("RuntimeThai", StringComparison.Ordinal);
        }
        catch
        {
            return true;
        }
    }

    private static void SanitizeFallbackList(System.Collections.Generic.List<TMP_FontAsset> list, bool removeRuntimeOnes)
    {
        if (list == null) return;
        for (int i = list.Count - 1; i >= 0; i--)
        {
            var f = list[i];
            if (f == null || !IsFontAssetHealthy(f) || (removeRuntimeOnes && IsRuntimeThaiFont(f)))
                list.RemoveAt(i);
        }
    }

    private static void MarkFontAssetDontSave(TMP_FontAsset fa)
    {
        if (fa == null) return;
        fa.hideFlags = HideFlags.DontSave;
        if (fa.material != null) fa.material.hideFlags = HideFlags.DontSave;
        try
        {
            var textures = fa.atlasTextures;
            if (textures != null)
            {
                for (int i = 0; i < textures.Length; i++)
                {
                    if (textures[i] != null)
                        textures[i].hideFlags = HideFlags.DontSave;
                }
            }
        }
        catch { }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        EnsureLoaded();
    }

    public static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        int saved = PlayerPrefs.GetInt(PrefLanguage, (int)GameLanguage.English);
        Current = saved == (int)GameLanguage.Thai ? GameLanguage.Thai : GameLanguage.English;
    }

    public static void SetLanguage(GameLanguage lang)
    {
        EnsureLoaded();
        if (Current == lang) return;
        Current = lang;
        PlayerPrefs.SetInt(PrefLanguage, (int)lang);
        PlayerPrefs.Save();
        LanguageChanged?.Invoke();
    }

    /// <summary>คืนข้อความตามภาษาปัจจุบัน (อังกฤษ / ไทย)</summary>
    public static string T(string en, string th)
    {
        EnsureLoaded();
        return Current == GameLanguage.Thai ? th : en;
    }

    /// <summary>คืนข้อความจัดรูปแบบตามภาษาปัจจุบัน</summary>
    public static string Tf(string enFmt, string thFmt, params object[] args)
    {
        EnsureLoaded();
        string fmt = Current == GameLanguage.Thai ? thFmt : enFmt;
        return string.Format(fmt, args);
    }

    /// <summary>คืนชื่อระดับความหายากของไอเทมตามภาษาปัจจุบัน</summary>
    public static string TierName(ItemTier tier)
    {
        return tier switch
        {
            ItemTier.Legendary => T("Legendary", "ตำนาน"),
            ItemTier.Epic => T("Epic", "มหากาพย์"),
            ItemTier.Rare => T("Rare", "หายาก"),
            _ => T("Normal", "ทั่วไป")
        };
    }

    /// <summary>คืนชื่อช่องอุปกรณ์ตามภาษาปัจจุบัน</summary>
    public static string SlotName(EquipmentSlotType slot)
    {
        return slot switch
        {
            EquipmentSlotType.Sword => T("Weapon", "อาวุธ"),
            EquipmentSlotType.Shield => T("Shield", "โล่"),
            EquipmentSlotType.Helmet => T("Helm", "หมวก"),
            EquipmentSlotType.Armor => T("Chest", "เกราะอก"),
            EquipmentSlotType.Gloves => T("Gloves", "ถุงมือ"),
            EquipmentSlotType.Belt => T("Belt", "เข็มขัด"),
            EquipmentSlotType.Pants => T("Legs", "เกราะขา"),
            EquipmentSlotType.Boots => T("Boots", "รองเท้า"),
            _ => T("Gear", "อุปกรณ์")
        };
    }

    /// <summary>คืนชื่อหมวดไอเทมตามภาษาปัจจุบัน</summary>
    public static string ItemTypeName(ItemType type)
    {
        return type switch
        {
            ItemType.Weapon => T("Weapon", "อาวุธ"),
            ItemType.Shield => T("Shield", "โล่"),
            ItemType.Helmet => T("Helmet", "หมวกเกราะ"),
            ItemType.Armor => T("Chestplate", "เกราะอก"),
            ItemType.Gloves => T("Gloves", "ถุงมือ"),
            ItemType.Belt => T("Belt", "เข็มขัด"),
            ItemType.Pants => T("Legguards", "เกราะขา"),
            ItemType.Boots => T("Boots", "รองเท้าเกราะ"),
            ItemType.Consumable => T("Consumable", "ของกดใช้"),
            ItemType.Equipment => T("Equipment", "อุปกรณ์"),
            _ => T("Material", "วัตถุดิบ")
        };
    }

    /// <summary>
    /// ติดตั้ง Dynamic OS Thai Fallback Font ให้กับ TMP_Text เพื่อให้ข้อความภาษาไทยคมชัดครบทุกสระและวรรณยุกต์
    /// ใช้ TMP_FontAsset.CreateFontAsset(familyName, styleName) และ OS TTF Path เพื่อให้โหลดอักขระไทยได้จริง 100%
    /// </summary>
    public static void EnsureTmpThaiSupport(TMP_Text tmp)
    {
        if (tmp == null) return;
        try
        {
            TMP_FontAsset thaiFallback = GetOrCreateThaiTmpFallback();
            if (!IsFontAssetHealthy(thaiFallback)) return;

            if (tmp.font == null || !IsFontAssetHealthy(tmp.font))
            {
                tmp.font = thaiFallback;
                tmp.SetAllDirty();
                return;
            }

            if (tmp.font == thaiFallback) return;

            var list = tmp.font.fallbackFontAssetTable;
            if (list == null)
            {
                tmp.font.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset> { thaiFallback };
                _touchedParentFonts.Add(tmp.font);
                tmp.SetAllDirty();
            }
            else
            {
                SanitizeFallbackList(list, removeRuntimeOnes: false);
                if (!list.Contains(thaiFallback))
                {
                    list.Add(thaiFallback);
                    _touchedParentFonts.Add(tmp.font);
                    tmp.SetAllDirty();
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[GameLocalization] EnsureTmpThaiSupport skipped safely: " + ex.Message);
        }
    }

    private static TMP_FontAsset GetOrCreateThaiTmpFallback()
    {
        if (_thaiTmpFont != null && !IsFontAssetHealthy(_thaiTmpFont))
        {
            _thaiTmpFont = null;
            _thaiTmpTried = false;
        }
        if (_thaiTmpTried) return _thaiTmpFont;
        _thaiTmpTried = true;

        // กวาดล้าง RuntimeThai* ตัวเก่าที่ atlas ถูกทำลายไปแล้วออกจาก TMP_Settings ก่อนเสมอ
        try
        {
            if (TMP_Settings.fallbackFontAssets != null)
                SanitizeFallbackList(TMP_Settings.fallbackFontAssets, removeRuntimeOnes: true);
        }
        catch { }

        // 1. ลองสร้าง DynamicOS TMP_FontAsset จากชื่อตระกูลฟอนต์ภาษาไทยของระบบปฏิบัติการโดยตรง (Unity 6)
        string[] preferredFamilies =
        {
            "Leelawadee UI",
            "Tahoma",
            "Leelawadee",
            "Cordia New",
            "Angsana New",
            "Noto Sans Thai",
            "Sarabun",
            "TH Sarabun New",
            "Segoe UI",
            "Arial Unicode MS"
        };

        for (int i = 0; i < preferredFamilies.Length; i++)
        {
            if (TryCreateThaiTmpFromFamily(preferredFamilies[i], out TMP_FontAsset fa))
            {
                _thaiTmpFont = fa;
                RegisterGlobalTmpFallback(fa);
                Debug.Log($"[GameLocalization] Loaded TMP Thai DynamicOS fallback font: {preferredFamilies[i]}");
                return _thaiTmpFont;
            }
        }

        // 2. สำรอง: ค้นหาไฟล์ .ttf/.ttc ภาษาไทยจริงจาก Font.GetPathsToOSFonts() แล้วสร้าง SDF Dynamic Atlas
        try
        {
            string[] paths = Font.GetPathsToOSFonts();
            if (paths != null && paths.Length > 0)
            {
                string[] preferredFileHints = { "leelawui", "leelaw", "tahoma", "cordia", "angsana", "sarabun", "notosansthai", "thai" };
                for (int h = 0; h < preferredFileHints.Length; h++)
                {
                    string hint = preferredFileHints[h];
                    for (int p = 0; p < paths.Length; p++)
                    {
                        string path = paths[p];
                        if (string.IsNullOrEmpty(path)) continue;
                        string file = Path.GetFileName(path).ToLowerInvariant();
                        if (!file.Contains(hint)) continue;
                        if (file.Contains("bold") || file.Contains("bd") || file.Contains("italic")) continue;
                        if (TryCreateThaiTmpFromFile(path, out TMP_FontAsset fa))
                        {
                            _thaiTmpFont = fa;
                            RegisterGlobalTmpFallback(fa);
                            Debug.Log($"[GameLocalization] Loaded TMP Thai file fallback font: {file}");
                            return _thaiTmpFont;
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[GameLocalization] OS font path scan failed: " + ex.Message);
        }

        return _thaiTmpFont;
    }

    private static bool TryCreateThaiTmpFromFamily(string familyName, out TMP_FontAsset result)
    {
        result = null;
        try
        {
            var fa = TMP_FontAsset.CreateFontAsset(familyName, "Regular", 48);
            if (fa != null)
            {
                fa.isMultiAtlasTexturesEnabled = true;
                if (fa.HasCharacter('ก', searchFallbacks: false, tryAddCharacter: true)
                    && fa.HasCharacter('เ', searchFallbacks: false, tryAddCharacter: true)
                    && IsFontAssetHealthy(fa))
                {
                    fa.name = "RuntimeThaiOS_" + familyName;
                    MarkFontAssetDontSave(fa);
                    result = fa;
                    return true;
                }
            }
        }
        catch
        {
            // ลองฟอนต์ถัดไป
        }
        return false;
    }

    private static bool TryCreateThaiTmpFromFile(string fontFilePath, out TMP_FontAsset result)
    {
        result = null;
        try
        {
            var fa = TMP_FontAsset.CreateFontAsset(fontFilePath, 0, 48, 5, GlyphRenderMode.SDFAA, 1024, 1024);
            if (fa != null)
            {
                fa.isMultiAtlasTexturesEnabled = true;
                if (fa.HasCharacter('ก', searchFallbacks: false, tryAddCharacter: true)
                    && fa.HasCharacter('เ', searchFallbacks: false, tryAddCharacter: true)
                    && IsFontAssetHealthy(fa))
                {
                    fa.name = "RuntimeThaiFile_" + Path.GetFileNameWithoutExtension(fontFilePath);
                    MarkFontAssetDontSave(fa);
                    result = fa;
                    return true;
                }
            }
        }
        catch
        {
            // ลองไฟล์ถัดไป
        }
        return false;
    }

    private static void RegisterGlobalTmpFallback(TMP_FontAsset fa)
    {
        if (!IsFontAssetHealthy(fa)) return;
        try
        {
            if (TMP_Settings.fallbackFontAssets != null)
            {
                SanitizeFallbackList(TMP_Settings.fallbackFontAssets, removeRuntimeOnes: false);
                if (!TMP_Settings.fallbackFontAssets.Contains(fa))
                    TMP_Settings.fallbackFontAssets.Add(fa);
            }
        }
        catch
        {
            // ไม่ให้ขัดจังหวะหาก TMP_Settings ยังไม่พร้อม
        }
    }

    /// <summary>ปรับแต่งขนาดตัวอักษรเล็กน้อยสำหรับปุ่มที่มีพื้นที่จำกัดเมื่อเป็นภาษาไทย</summary>
    public static int FitSize(int enSize, int thSize)
    {
        EnsureLoaded();
        return Current == GameLanguage.Thai ? thSize : enSize;
    }

    /// <summary>กันสระ/วรรณยุกต์ไทยโดนตัดขอบบน-ล่างบนกล่องข้อความบรรทัดเดียว</summary>
    public static void EnsureThaiVerticalSafe(Text t)
    {
        if (t == null) return;
        t.verticalOverflow = VerticalWrapMode.Overflow;
    }
}
