using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// ตัวสร้างไอคอน Sprite 3D ของจริงสำหรับชิ้นส่วนชุดเกราะ GanzSe Modular ทั้ง 6 ช่อง
/// (Helmet, Chestplate, Gloves, Belt, Legguards, Boots x 6 Type x 3 Color)
/// ถ่ายภาพ 3D แบบพื้นหลังโปร่งใส 128x128 อัตโนมัติและแคชไว้ใช้งานทันที (0 Overhead เมื่อถ่ายเสร็จ)
/// เพื่อแทนที่ไอคอนวาดแบบเดิมให้ตรงกับโมเดลเกราะจริงที่สวมใส่บนตัวละคร 100%
/// </summary>
public static class ModularArmorIconGenerator
{
    private const int IconSize = 128;
    private const int IconLayer = 29;
    private static readonly Vector3 StudioOrigin = new Vector3(-240f, -680f, -240f);

    private static readonly Dictionary<int, Sprite> s_cache = new Dictionary<int, Sprite>(64);
    private static GameObject s_studioRoot;
    private static Camera s_camera;
    private static Light s_keyLight;
    private static Light s_rimLight;
    private static GameObject s_heroModel;
    private static Transform s_armorRoot;
    private static RenderTexture s_rt;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_cache.Clear();
        s_studioRoot = null;
        s_camera = null;
        s_keyLight = null;
        s_rimLight = null;
        s_heroModel = null;
        s_armorRoot = null;
        s_rt = null;
    }

    public static Sprite GetOrRenderIcon(ItemData item)
    {
        if (item == null) return null;

        if (item.modularArmorType >= 1 && item.modularArmorType <= 6)
            return GetOrRenderIcon(item.GetEquipmentSlot(), item.modularArmorType, item.modularArmorColor);

        if (item.GetEquipmentSlot() == EquipmentSlotType.Sword)
        {
            bool isMage = item.requiredClass == CombatClassType.Magic || item.weaponArchetype == WeaponArchetype.MagicStaff;
            byte wid = ModularArmorVisualController.ResolveWeaponVisualId(item, isMage);
            return GetOrRenderWeaponIcon(wid);
        }

        return null;
    }

    public static Sprite GetOrRenderWeaponIcon(byte weaponVisualId)
    {
        int key = (0x77 << 16) | weaponVisualId;
        if (s_cache.TryGetValue(key, out Sprite cached) && cached != null)
            return cached;

        if (!EnsureStudio()) return null;

        GameObject holder = null;
        var tempMats = new List<Material>();
        try
        {
            s_studioRoot.SetActive(true);
            DeactivateAllArmorGroups();

            holder = new GameObject("TempWeaponIconModel");
            holder.transform.SetParent(s_studioRoot.transform, false);
            holder.transform.localPosition = Vector3.zero;
            // เอียงทแยง 42° ให้อาวุธใหญ่เต็มกรอบจัตุรัส 128x128 ชัดเจน!
            holder.transform.localRotation = Quaternion.Euler(0f, 18f, -42f);

            ModularArmorVisualController.BuildWeaponModelGeometry(holder.transform, weaponVisualId, (col, met, smo, em) =>
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                var m = new Material(sh);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
                else if (m.HasProperty("_Color")) m.SetColor("_Color", col);
                if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", met);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smo);
                if (em.maxColorComponent > 0.01f)
                {
                    m.EnableKeyword("_EMISSION");
                    if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", em);
                }
                tempMats.Add(m);
                return m;
            }, out _, out _);

            SetLayerRecursive(holder, IconLayer);

            var rends = holder.GetComponentsInChildren<Renderer>(true);
            Bounds b = default;
            bool hasBounds = false;
            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] == null) continue;
                if (!hasBounds) { b = rends[i].bounds; hasBounds = true; }
                else b.Encapsulate(rends[i].bounds);
            }
            if (!hasBounds) return null;

            float maxExtent = Mathf.Max(0.12f, Mathf.Max(b.extents.x, b.extents.y));
            float fovRad = s_camera.fieldOfView * 0.5f * Mathf.Deg2Rad;
            float dist = (maxExtent / Mathf.Tan(fovRad)) * 1.12f;

            s_camera.transform.position = b.center + new Vector3(0f, 0f, -dist);
            s_camera.transform.LookAt(b.center, Vector3.up);
            if (s_keyLight != null) s_keyLight.transform.position = b.center + new Vector3(dist * 0.6f, dist * 0.5f, -dist * 0.9f);
            if (s_rimLight != null) s_rimLight.transform.position = b.center + new Vector3(-dist * 0.7f, dist * 0.4f, dist * 0.6f);

            s_camera.targetTexture = s_rt;
            s_camera.Render();

            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = s_rt;
            var tex = new Texture2D(IconSize, IconSize, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                name = $"ModularWeaponIcon_{weaponVisualId}"
            };
            tex.ReadPixels(new Rect(0, 0, IconSize, IconSize), 0, 0);
            tex.Apply(false, true);
            RenderTexture.active = prev;

            Sprite sp = Sprite.Create(tex, new Rect(0f, 0f, IconSize, IconSize), new Vector2(0.5f, 0.5f), 100f);
            sp.name = tex.name;
            s_cache[key] = sp;
            return sp;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[ModularArmorIconGenerator] Weapon icon failed for {weaponVisualId}: {ex.Message}");
            return null;
        }
        finally
        {
            if (holder != null) UnityEngine.Object.Destroy(holder);
            for (int i = 0; i < tempMats.Count; i++) if (tempMats[i] != null) UnityEngine.Object.Destroy(tempMats[i]);
            if (s_studioRoot != null) s_studioRoot.SetActive(false);
        }
    }

    public static Sprite GetOrRenderIcon(EquipmentSlotType slot, int armorType, int armorColor)
    {
        if (!TryGetGroupAndPrefix(slot, out string groupName, out string partPrefix))
            return null;

        int t = Mathf.Clamp(armorType, 1, 6);
        int c = Mathf.Clamp(armorColor, 1, 3);
        int key = ((int)slot << 16) | (t << 8) | c;

        if (s_cache.TryGetValue(key, out Sprite cached) && cached != null)
            return cached;

        if (!EnsureStudio())
            return null;

        try
        {
            s_studioRoot.SetActive(true);
            DeactivateAllArmorGroups();

            Transform group = s_armorRoot != null ? s_armorRoot.Find(groupName) : null;
            if (group == null) return null;

            string exactName = $"{partPrefix} Type {t} Color {c}";
            Transform targetPart = null;
            for (int i = 0; i < group.childCount; i++)
            {
                Transform child = group.GetChild(i);
                bool match = string.Equals(child.name, exactName, StringComparison.OrdinalIgnoreCase);
                child.gameObject.SetActive(match);
                if (match) targetPart = child;
            }

            if (targetPart == null && group.childCount > 0)
            {
                targetPart = group.GetChild(0);
                targetPart.gameObject.SetActive(true);
            }
            if (targetPart == null) return null;

            group.gameObject.SetActive(true);
            SetLayerRecursive(targetPart.gameObject, IconLayer);

            var smr = targetPart.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (smr == null) return null;
            smr.updateWhenOffscreen = true;

            // วัด Bounds ของชิ้นส่วนเกราะเดี่ยวๆ แล้วซูมกล้อง 3/4 ให้ใหญ่เต็มกรอบ 128x128 (ไม่เล็กจิ๋ว!)
            Bounds b = smr.bounds;
            if (b.size.sqrMagnitude < 0.0001f)
                b = new Bounds(StudioOrigin + Vector3.up * 1.0f, Vector3.one * 0.5f);

            // เกราะอก T-pose มีแขนกางออกกว้าง -> ใช้ความสูงเป็นหลักร่วมกับ 0.72x ของความกว้างเพื่อให้ตัวเกราะใหญ่เต็มตา!
            float frameExtent = slot == EquipmentSlotType.Armor
                ? Mathf.Max(b.extents.y * 1.18f, b.extents.x * 0.72f)
                : Mathf.Max(b.extents.x, Mathf.Max(b.extents.y, b.extents.z));
            frameExtent = Mathf.Max(0.08f, frameExtent);
            float fovRad = s_camera.fieldOfView * 0.5f * Mathf.Deg2Rad;
            float dist = (frameExtent / Mathf.Tan(fovRad)) * 1.08f;

            // มุมถ่ายสวยเฉพาะแต่ละช่อง (หมวก/เกราะอก/เข็มขัด/ขา/รองเท้า/ถุงมือ)
            float yaw = slot switch
            {
                EquipmentSlotType.Helmet => 156f,
                EquipmentSlotType.Gloves => 145f,
                EquipmentSlotType.Boots => 148f,
                _ => 158f
            };
            float pitch = slot == EquipmentSlotType.Belt ? 20f : 12f;

            Vector3 dir = Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward;
            s_camera.transform.position = b.center - dir * dist;
            s_camera.transform.LookAt(b.center, Vector3.up);

            if (s_keyLight != null)
                s_keyLight.transform.position = s_camera.transform.position + s_camera.transform.right * (dist * 0.7f) + Vector3.up * (dist * 0.6f);
            if (s_rimLight != null)
                s_rimLight.transform.position = b.center + dir * (dist * 0.9f) - s_camera.transform.right * (dist * 0.6f) + Vector3.up * (dist * 0.5f);

            s_camera.targetTexture = s_rt;
            s_camera.Render();

            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = s_rt;
            var tex = new Texture2D(IconSize, IconSize, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                name = $"ModularIcon_{slot}_{t}_{c}"
            };
            tex.ReadPixels(new Rect(0, 0, IconSize, IconSize), 0, 0);
            tex.Apply(false, true);
            RenderTexture.active = prev;

            Sprite sp = Sprite.Create(tex, new Rect(0f, 0f, IconSize, IconSize), new Vector2(0.5f, 0.5f), 100f);
            sp.name = tex.name;
            s_cache[key] = sp;
            return sp;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[ModularArmorIconGenerator] Render failed for {slot} T{t}C{c}: {ex.Message}");
            return null;
        }
        finally
        {
            if (s_studioRoot != null) s_studioRoot.SetActive(false);
        }
    }

    private static bool TryGetGroupAndPrefix(EquipmentSlotType slot, out string groupName, out string partPrefix)
    {
        switch (slot)
        {
            case EquipmentSlotType.Helmet:
                groupName = "HEADS"; partPrefix = "Head Armor"; return true;
            case EquipmentSlotType.Armor:
                groupName = "CHESTS"; partPrefix = "Chest Armor"; return true;
            case EquipmentSlotType.Gloves:
                groupName = "ARMS"; partPrefix = "Arm Armor"; return true;
            case EquipmentSlotType.Belt:
                groupName = "BELTS"; partPrefix = "Belt Armor"; return true;
            case EquipmentSlotType.Pants:
                groupName = "LEGS"; partPrefix = "Legs Armor"; return true;
            case EquipmentSlotType.Boots:
                groupName = "FEET"; partPrefix = "Feet Armor"; return true;
            default:
                groupName = null; partPrefix = null; return false;
        }
    }

    private static bool EnsureStudio()
    {
        if (s_studioRoot != null && s_camera != null && s_heroModel != null && s_rt != null)
            return true;

        GameObject prefab = ModularArmorVisualController.LoadModularPrefab();
        if (prefab == null) return false;

        s_studioRoot = new GameObject("ModularArmorIconStudio_Hidden");
        UnityEngine.Object.DontDestroyOnLoad(s_studioRoot);
        s_studioRoot.transform.position = StudioOrigin;

        s_heroModel = UnityEngine.Object.Instantiate(prefab, s_studioRoot.transform);
        s_heroModel.name = "IconSourceHero";
        s_heroModel.transform.localPosition = Vector3.zero;
        s_heroModel.transform.localRotation = Quaternion.identity;
        s_heroModel.transform.localScale = Vector3.one;

        var demoCtrl = s_heroModel.GetComponentInChildren<GanzSe.ModularHeroController>(true);
        if (demoCtrl != null) UnityEngine.Object.Destroy(demoCtrl);
        var anim = s_heroModel.GetComponentInChildren<Animator>(true);
        if (anim != null) anim.enabled = false;

        // ปิดตัวเปล่า + ชิ้นส่วนใบหน้าทั้งหมด เพื่อให้เห็นเฉพาะชิ้นส่วนเกราะเดี่ยวๆ ลอยใสสวยงาม
        Transform baseMesh = FindChildExact(s_heroModel.transform, "Base Character Mesh");
        if (baseMesh != null) baseMesh.gameObject.SetActive(false);
        Transform faceParts = FindChildExact(s_heroModel.transform, "FACE DETAILS PARTS");
        if (faceParts != null) faceParts.gameObject.SetActive(false);

        s_armorRoot = FindChildExact(s_heroModel.transform, "ARMOR PARTS");
        SetLayerRecursive(s_heroModel, IconLayer);
        DeactivateAllArmorGroups();

        s_rt = new RenderTexture(IconSize, IconSize, 24, RenderTextureFormat.ARGB32)
        {
            name = "RT_ModularArmorIcon",
            antiAliasing = 2
        };
        s_rt.Create();

        var camGo = new GameObject("IconCamera");
        camGo.transform.SetParent(s_studioRoot.transform, false);
        s_camera = camGo.AddComponent<Camera>();
        s_camera.clearFlags = CameraClearFlags.SolidColor;
        s_camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
        s_camera.cullingMask = 1 << IconLayer;
        s_camera.fieldOfView = 26f;
        s_camera.nearClipPlane = 0.03f;
        s_camera.farClipPlane = 12f;
        s_camera.allowHDR = false;
        s_camera.allowMSAA = true;
        s_camera.enabled = false;

        var urp = camGo.GetComponent<UniversalAdditionalCameraData>() ?? camGo.AddComponent<UniversalAdditionalCameraData>();
        urp.renderPostProcessing = false;
        urp.renderShadows = false;

        var keyGo = new GameObject("KeyLight");
        keyGo.transform.SetParent(s_studioRoot.transform, false);
        s_keyLight = keyGo.AddComponent<Light>();
        s_keyLight.type = LightType.Point;
        s_keyLight.color = new Color(1.00f, 0.96f, 0.90f, 1f);
        s_keyLight.intensity = 9.5f;
        s_keyLight.range = 10f;
        s_keyLight.cullingMask = 1 << IconLayer;
        s_keyLight.shadows = LightShadows.None;

        var rimGo = new GameObject("RimLight");
        rimGo.transform.SetParent(s_studioRoot.transform, false);
        s_rimLight = rimGo.AddComponent<Light>();
        s_rimLight.type = LightType.Point;
        s_rimLight.color = new Color(0.85f, 0.92f, 1.00f, 1f);
        s_rimLight.intensity = 5.5f;
        s_rimLight.range = 10f;
        s_rimLight.cullingMask = 1 << IconLayer;
        s_rimLight.shadows = LightShadows.None;

        s_studioRoot.SetActive(false);
        return true;
    }

    private static void DeactivateAllArmorGroups()
    {
        if (s_armorRoot == null) return;
        for (int g = 0; g < s_armorRoot.childCount; g++)
        {
            Transform grp = s_armorRoot.GetChild(g);
            for (int c = 0; c < grp.childCount; c++)
                grp.GetChild(c).gameObject.SetActive(false);
            grp.gameObject.SetActive(false);
        }
    }

    private static Transform FindChildExact(Transform root, string exactName)
    {
        if (root == null) return null;
        var all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i].name == exactName) return all[i];
        }
        return null;
    }

    private static void SetLayerRecursive(GameObject go, int layer)
    {
        if (go == null) return;
        go.layer = layer;
        Transform tr = go.transform;
        for (int i = 0; i < tr.childCount; i++)
            SetLayerRecursive(tr.GetChild(i).gameObject, layer);
    }
}
