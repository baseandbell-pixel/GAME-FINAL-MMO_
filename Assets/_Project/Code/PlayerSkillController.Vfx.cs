using System;
using System.Collections;
using System.Collections.Generic;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// Partial class of PlayerSkillController: lightweight owner-bound URP VFX builders and input helpers. Pure cut-and-move preserving GUID 100%.
/// </summary>
public sealed partial class PlayerSkillController
{
    // ------------------------------------------------------------------ Lightweight Owner-Bound URP VFX

    private MysticVisualTheme ResolveAureliaMysticTheme()
    {
        return (characterIdentity == CharacterIdentityId.Aurelia && _combat != null)
            ? _combat.ActiveMysticTheme
            : MysticVisualTheme.None;
    }

    private Material GetThemedVfxMaterial(bool goldAccent, bool shockwave)
    {
        MysticVisualTheme theme = ResolveAureliaMysticTheme();
        if (theme == MysticVisualTheme.Light)
        {
            if (goldAccent)
            {
                if (_sMysticLightCoreMat == null)
                    _sMysticLightCoreMat = CreateUnlitVfxMat(new Color(1.00f, 0.86f, 0.34f, 0.78f));
                return _sMysticLightCoreMat;
            }
            if (_sMysticLightMat == null)
                _sMysticLightMat = CreateUnlitVfxMat(new Color(ItemData.MysticLightOrange.r, ItemData.MysticLightOrange.g, ItemData.MysticLightOrange.b, 0.72f));
            return _sMysticLightMat;
        }
        if (theme == MysticVisualTheme.Dark)
        {
            if (goldAccent)
            {
                if (_sMysticDarkCoreMat == null)
                    _sMysticDarkCoreMat = CreateUnlitVfxMat(new Color(0.82f, 0.42f, 1.00f, 0.76f));
                return _sMysticDarkCoreMat;
            }
            if (_sMysticDarkMat == null)
                _sMysticDarkMat = CreateUnlitVfxMat(new Color(0.42f, 0.08f, 0.94f, 0.72f));
            return _sMysticDarkMat;
        }
        return GetVfxMaterial(goldAccent, shockwave);
    }

    private void GetAureliaSkillColors(bool empowered, out Color primaryCol, out Color accentCol, out Color coreCol, out Color sparkA, out Color sparkB, out Color lightCol)
    {
        MysticVisualTheme theme = ResolveAureliaMysticTheme();
        if (theme == MysticVisualTheme.Light)
        {
            primaryCol = empowered ? new Color(1.00f, 0.64f, 0.12f, 0.88f) : new Color(1.00f, 0.52f, 0.08f, 0.85f);
            accentCol = new Color(1.00f, 0.82f, 0.28f, 0.92f);
            coreCol = new Color(1.00f, 0.98f, 0.84f, 0.96f);
            sparkA = ItemData.MysticLightOrange;
            sparkB = new Color(1.00f, 0.96f, 0.74f, 1f);
            lightCol = new Color(1.00f, 0.64f, 0.14f);
            return;
        }
        if (theme == MysticVisualTheme.Dark)
        {
            primaryCol = empowered ? new Color(0.64f, 0.16f, 1.00f, 0.88f) : new Color(0.46f, 0.08f, 0.92f, 0.85f);
            accentCol = new Color(0.16f, 0.03f, 0.34f, 0.92f);
            coreCol = new Color(0.92f, 0.62f, 1.00f, 0.96f);
            sparkA = new Color(0.62f, 0.14f, 1.00f, 1f);
            sparkB = new Color(0.14f, 0.02f, 0.28f, 1f);
            lightCol = new Color(0.62f, 0.18f, 1.00f);
            return;
        }
        primaryCol = empowered ? new Color(1.00f, 0.84f, 0.24f, 0.85f) : new Color(1.00f, 0.54f, 0.16f, 0.82f);
        accentCol = empowered ? new Color(1.00f, 0.96f, 0.72f, 0.92f) : new Color(0.98f, 0.26f, 0.12f, 0.80f);
        coreCol = new Color(1.00f, 0.98f, 0.86f, 0.92f);
        sparkA = empowered ? new Color(1.00f, 0.82f, 0.22f, 1f) : new Color(1.00f, 0.44f, 0.12f, 1f);
        sparkB = new Color(1.00f, 0.96f, 0.72f, 1f);
        lightCol = empowered ? new Color(1.00f, 0.86f, 0.34f) : new Color(1.00f, 0.56f, 0.18f);
    }

    private static Material GetVfxMaterial(bool goldAccent, bool shockwave)
    {
        if (shockwave)
        {
            if (_sShockwaveMat == null)
                _sShockwaveMat = CreateUnlitVfxMat(new Color(1f, 0.46f, 0.12f, 0.52f));
            return _sShockwaveMat;
        }
        if (goldAccent)
        {
            if (_sGoldMat == null)
                _sGoldMat = CreateUnlitVfxMat(new Color(1f, 0.76f, 0.20f, 0.55f));
            return _sGoldMat;
        }
        if (_sCrimsonMat == null)
            _sCrimsonMat = CreateUnlitVfxMat(new Color(0.95f, 0.14f, 0.22f, 0.52f));
        return _sCrimsonMat;
    }

    private static Material CreateUnlitVfxMat(Color color)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit")
                        ?? Shader.Find("Sprites/Default");
        var mat = new Material(shader);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f); // Transparent
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 2f); // Additive glow
        if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
        if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
        if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f); // Double-sided
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.renderQueue = 3100;
        return mat;
    }

    private void EnsureOverdriveAura()
    {
        if (_overdriveAuraRoot != null) return;

        _overdriveAuraRoot = new GameObject("Aurelia_ValorOverdriveAura");
        _overdriveAuraRoot.transform.SetParent(transform, false);
        float invScaleY = 1f / Mathf.Max(0.25f, Mathf.Abs(transform.lossyScale.y));
        _overdriveAuraRoot.transform.localPosition = new Vector3(0f, 0.035f * invScaleY, 0f);
        _overdriveAuraRoot.transform.localScale = Vector3.one * invScaleY;

        Material auraMat = characterIdentity == CharacterIdentityId.Elara
            ? GetArcaneVfxMaterial(violetAccent: true)
            : GetThemedVfxMaterial(goldAccent: true, shockwave: false);
        float innerR = characterIdentity == CharacterIdentityId.Elara ? 0.52f : 0.78f;
        float outerR = characterIdentity == CharacterIdentityId.Elara ? 0.68f : 0.96f;
        GameObject ring = BuildFlatRingMesh("OverdriveRing", innerR, outerR, 24, auraMat);
        ring.transform.SetParent(_overdriveAuraRoot.transform, false);
        _overdriveAuraRing = ring.transform;
        _overdriveAuraRenderer = ring.GetComponent<Renderer>();
        _appliedOverdriveTheme = ResolveAureliaMysticTheme();

        _overdriveAuraRoot.SetActive(false);
    }

    private void UpdateOverdriveAuraVisual()
    {
        if (_overdriveAuraRoot == null) return;

        bool readyStance = _combat.IsWeaponDrawn || characterIdentity == CharacterIdentityId.Elara;
        bool show = _isSpawned && _combat != null && !_combat.IsDead && readyStance &&
                    !_combat.IsInSafeZone && IsEmpoweredReady;

        if (_overdriveAuraRoot.activeSelf != show)
            _overdriveAuraRoot.SetActive(show);

        if (show && _overdriveAuraRing != null)
        {
            if (characterIdentity == CharacterIdentityId.Aurelia && _overdriveAuraRenderer != null)
            {
                MysticVisualTheme curTheme = ResolveAureliaMysticTheme();
                if (curTheme != _appliedOverdriveTheme)
                {
                    _appliedOverdriveTheme = curTheme;
                    _overdriveAuraRenderer.sharedMaterial = GetThemedVfxMaterial(goldAccent: true, shockwave: false);
                }
            }
            _overdriveSpinAngle = (_overdriveSpinAngle + 85f * Time.deltaTime) % 360f;
            float pulse = 1f + Mathf.Sin(Time.time * 5.2f) * 0.06f;
            _overdriveAuraRing.localRotation = Quaternion.Euler(0f, _overdriveSpinAngle, 0f);
            _overdriveAuraRing.localScale = new Vector3(pulse, 1f, pulse);
        }
    }

    private static GameObject SpawnHovlSkillPrefab(GameObject prefab, Vector3 pos, Quaternion rot, float scale, Color tintRgb, float lifetime, Transform parent = null, bool loop = false, float alphaScale = 0.78f)
    {
        if (prefab == null) return null;
        GameObject inst = parent != null ? Instantiate(prefab, parent) : Instantiate(prefab, pos, rot);
        if (parent != null)
        {
            inst.transform.localPosition = pos;
            inst.transform.localRotation = rot;
        }
        inst.transform.localScale = Vector3.one * scale;
        foreach (var aud in inst.GetComponentsInChildren<AudioSource>(true)) Destroy(aud);
        // ปิด PointLight จาก Prefab ทันที (ห้าม Destroy ทันทีเฟรมเดียวกับ Instantiate เพื่อกัน URP 6 RenderGraph ForwardLights NRE และคุม FPS 60+!)
        foreach (var l in inst.GetComponentsInChildren<Light>(true))
        {
            if (l == null) continue;
            l.enabled = false;
            l.intensity = 0f;
            l.range = 0f;
            l.cullingMask = 0;
        }

        var systems = inst.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            var ps = systems[i];
            if (ps == null) continue;
            var psLights = ps.lights;
            if (psLights.enabled) psLights.enabled = false;
            var main = ps.main;
            main.loop = loop;
            // รักษาความโปร่งใส (Alpha) เดิมของ Prefab เพื่อไม่ให้โล่พลังงานหรือหมอกกลายเป็นลูกบอลทึบ!
            Color origCol = main.startColor.color;
            float preservedA = Mathf.Clamp01((origCol.a > 0.01f ? origCol.a : 0.75f) * alphaScale);
            // กรณีลูกบอลเมช (Sphere Mesh) ของ Magic Shield ให้โปร่งใสแบบกระจกพลังงาน (<= 0.08) ไม่ให้ทึบบังตัวละคร!
            var psRend = ps.GetComponent<ParticleSystemRenderer>();
            if (psRend != null && psRend.renderMode == ParticleSystemRenderMode.Mesh && ps.name.IndexOf("Sphere", StringComparison.OrdinalIgnoreCase) >= 0)
                preservedA = Mathf.Min(preservedA, 0.08f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(tintRgb.r, tintRgb.g, tintRgb.b, preservedA));

            var colLife = ps.colorOverLifetime;
            if (colLife.enabled && colLife.color.mode == ParticleSystemGradientMode.Gradient && colLife.color.gradient != null)
            {
                var origGrad = colLife.color.gradient;
                var newGrad = new Gradient();
                var origAlphaKeys = origGrad.alphaKeys;
                var scaledAlpha = new GradientAlphaKey[origAlphaKeys.Length];
                for (int k = 0; k < origAlphaKeys.Length; k++)
                    scaledAlpha[k] = new GradientAlphaKey(Mathf.Clamp01(origAlphaKeys[k].alpha * alphaScale), origAlphaKeys[k].time);
                newGrad.SetKeys(
                    new[] { new GradientColorKey(Color.Lerp(tintRgb, Color.white, 0.25f), 0f), new GradientColorKey(tintRgb, 1f) },
                    scaledAlpha);
                colLife.color = new ParticleSystem.MinMaxGradient(newGrad);
            }
            ps.Play(true);
        }
        Destroy(inst, Mathf.Max(0.4f, lifetime));
        return inst;
    }

    private void SpawnCrimsonCycloneVfx(bool empowered, bool lightweightRemote)
    {
        float radius = empowered ? AureliaSkillCatalog.CrimsonCyclone.EmpoweredRadius : AureliaSkillCatalog.CrimsonCyclone.BaseRadius;
        MysticVisualTheme theme = ResolveAureliaMysticTheme();
        GetAureliaSkillColors(empowered, out Color primaryCol, out _, out _, out Color sparkA, out _, out _);

        // ใช้เอฟเฟกต์จริงจาก Magic Effects FREE ล้วนๆ (ตัดวงแหวนโปรโตไทป์ทิ้งทั้งหมด!)
        var cat = EquipmentVisualCatalog.Instance;
        if (cat != null)
        {
            GameObject slashPrefab = theme == MysticVisualTheme.Dark
                ? (cat.hovlChargeSlashPurplePrefab != null ? cat.hovlChargeSlashPurplePrefab : cat.hovlAoeSlashOrangePrefab)
                : (theme == MysticVisualTheme.Light
                    ? cat.hovlAoeSlashOrangePrefab
                    : (cat.hovlChargeSlashRedPrefab != null ? cat.hovlChargeSlashRedPrefab : cat.hovlAoeSlashOrangePrefab));
            SpawnHovlSkillPrefab(slashPrefab, new Vector3(0f, 1.02f, 0f), Quaternion.identity, radius * 0.30f, primaryCol, 1.15f, parent: transform, loop: false, alphaScale: 0.78f);

            if (!lightweightRemote)
            {
                GameObject hitAccent = theme == MysticVisualTheme.Dark ? cat.hovlElectroHitPrefab : cat.hovlHolyHitPrefab;
                SpawnHovlSkillPrefab(hitAccent, transform.position + Vector3.up * 1.02f, Quaternion.identity, radius * 0.26f, sparkA, 0.95f, alphaScale: 0.65f);
            }
        }
    }

    private void SpawnSovereignLeapTrailVfx(bool empowered, bool lightweightRemote)
    {
        // ใช้เอฟเฟกต์พุ่งฟาดจาก Magic Effects FREE ล้วนๆ (ตัดแท่งกระบอกและวงแหวนโปรโตไทป์ทิ้งทั้งหมด!)
        var cat = EquipmentVisualCatalog.Instance;
        if (cat == null) return;
        MysticVisualTheme theme = ResolveAureliaMysticTheme();
        GetAureliaSkillColors(empowered, out Color primaryCol, out _, out _, out _, out _, out _);
        GameObject leapPrefab = theme == MysticVisualTheme.Dark
            ? (cat.hovlChargeSlashPurplePrefab != null ? cat.hovlChargeSlashPurplePrefab : cat.hovlAoeSlashOrangePrefab)
            : (cat.hovlAoeSlashOrangePrefab != null ? cat.hovlAoeSlashOrangePrefab : cat.hovlChargeSlashRedPrefab);
        SpawnHovlSkillPrefab(leapPrefab, new Vector3(0f, 0.95f, 0f), Quaternion.identity, empowered ? 0.55f : 0.44f, primaryCol, 0.75f, parent: transform, loop: false, alphaScale: 0.65f);
    }

    private void SpawnSovereignImpactVfx(Vector3 impactOrigin, bool empowered, bool isSecondaryWave, bool lightweightRemote)
    {
        float radius = empowered
            ? (isSecondaryWave ? AureliaSkillCatalog.SovereignBreaker.EmpoweredRadius + 0.95f : AureliaSkillCatalog.SovereignBreaker.EmpoweredRadius + 0.45f)
            : AureliaSkillCatalog.SovereignBreaker.BaseRadius + 0.35f;

        if (IsLocallyControlled)
        {
            PlayerFollowCamera.ShakeActiveDirectional(
                Vector3.down,
                isSecondaryWave ? 0.52f : (empowered ? 0.85f : 0.68f),
                isSecondaryWave ? 0.24f : (empowered ? 0.40f : 0.30f),
                isSecondaryWave ? 3.2f : (empowered ? 6.0f : 4.4f));
        }

        // ใช้เอฟเฟกต์ระเบิดและวงเวทจริงจาก Magic Effects FREE ล้วนๆ (ตัดเสากระบอก ดาบสี่เหลี่ยม โดมกลม และวงแหวนโปรโตไทป์ทิ้ง 100%!)
        var cat = EquipmentVisualCatalog.Instance;
        if (cat == null) return;

        MysticVisualTheme theme = ResolveAureliaMysticTheme();
        GetAureliaSkillColors(empowered, out Color primaryCol, out _, out _, out Color sparkA, out _, out _);
        Vector3 fxPos = new Vector3(impactOrigin.x, impactOrigin.y + 0.08f, impactOrigin.z);

        if (!isSecondaryWave)
        {
            SpawnHovlSkillPrefab(cat.hovlGroundAoeExplosionPrefab, fxPos, Quaternion.identity, radius * 0.28f, primaryCol, 1.8f, alphaScale: 0.82f);
            if (!lightweightRemote)
            {
                GameObject burstPrefab = theme == MysticVisualTheme.Dark ? cat.hovlSmokeAoeExplosionPrefab : cat.hovlRedEnergyExplosionPrefab;
                SpawnHovlSkillPrefab(burstPrefab, fxPos, Quaternion.identity, radius * 0.24f, sparkA, 1.5f, alphaScale: 0.68f);

                GameObject circlePrefab = theme == MysticVisualTheme.Dark ? cat.hovlMagicCircleDarkPrefab : cat.hovlMagicCircleLightPrefab;
                SpawnHovlSkillPrefab(circlePrefab, fxPos, Quaternion.identity, radius * 0.30f, primaryCol, 1.35f, alphaScale: 0.72f);
            }
        }
        else
        {
            GameObject wavePrefab = theme == MysticVisualTheme.Dark ? cat.hovlElectroHitPrefab : cat.hovlHolyHitPrefab;
            SpawnHovlSkillPrefab(wavePrefab, fxPos + Vector3.up * 0.25f, Quaternion.identity, radius * 0.32f, primaryCol, 1.1f, alphaScale: 0.75f);
        }
    }

    private void SpawnElaraUltimateMagicCircleAndRift(Vector3 center, float radius, float duration, bool empowered, bool lightweightRemote)
    {
        var root = new GameObject("VFX_Elara_UltimateConstellation");
        root.transform.position = new Vector3(center.x, center.y + 0.09f, center.z);

        Color violetCol = empowered ? new Color(0.76f, 0.34f, 1.00f, 0.82f) : new Color(0.58f, 0.32f, 1.00f, 0.74f);
        Color cyanCol = new Color(0.32f, 0.92f, 1.00f, 0.86f);

        // 1) Giant Ground Constellation Circle (วงเวทจักรราศี 2 ชั้น + ดาวหกแฉก Hexagram!)
        var outerRing = BuildFlatRingMesh("AstralOuterCircle", radius * 0.88f, radius, lightweightRemote ? 24 : 40,
            GetArcaneVfxMaterial(violetAccent: true));
        outerRing.transform.SetParent(root.transform, false);

        var innerRing = BuildFlatRingMesh("AstralInnerCircle", radius * 0.52f, radius * 0.62f, lightweightRemote ? 18 : 30,
            GetArcaneVfxMaterial(violetAccent: false));
        innerRing.transform.SetParent(root.transform, false);
        innerRing.transform.localPosition = new Vector3(0f, 0.04f, 0f);

        if (!lightweightRemote)
        {
            // 6-Pointed Astral Hexagram Star Beams (2 overlapping equilateral triangles)
            for (int t = 0; t < 2; t++)
            {
                float baseRot = t * 60f;
                for (int edge = 0; edge < 3; edge++)
                {
                    float a0 = (baseRot + edge * 120f) * Mathf.Deg2Rad;
                    float a1 = (baseRot + (edge + 1) * 120f) * Mathf.Deg2Rad;
                    Vector3 p0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * (radius * 0.88f);
                    Vector3 p1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * (radius * 0.88f);
                    Vector3 mid = (p0 + p1) * 0.5f + Vector3.up * 0.06f;
                    float edgeLen = Vector3.Distance(p0, p1);
                    var beam = CreateUltimatePrimitive(root.transform, $"HexagramBeam_{t}_{edge}", PrimitiveType.Cube,
                        mid, new Vector3(0.14f, 0.06f, edgeLen), t == 0 ? cyanCol : violetCol);
                    beam.transform.localRotation = Quaternion.LookRotation((p1 - p0).normalized, Vector3.up);
                }
            }

            // 2) Dimensional Sky-Rift Portal 13m overhead (แยก Root อิสระบนฟ้า ไม่ให้โดน yScale ยุบร่วงลงมาทับหัวผู้เล่น!)
            var riftRoot = new GameObject("VFX_Elara_DimensionalSkyRift");
            riftRoot.transform.position = new Vector3(center.x, center.y + 13.0f, center.z);

            var riftOuter = BuildFlatRingMesh("SkyRiftOuter", radius * 0.65f, radius * 1.05f, 32,
                GetArcaneVfxMaterial(violetAccent: true));
            riftOuter.transform.SetParent(riftRoot.transform, false);

            var riftCore = CreateUltimatePrimitive(riftRoot.transform, "SkyRiftCore", PrimitiveType.Sphere,
                Vector3.zero, new Vector3(radius * 1.1f, 0.35f, radius * 1.1f),
                new Color(0.18f, 0.05f, 0.38f, 0.82f));
            riftCore.transform.localRotation = Quaternion.identity;

            var riftAnim = riftRoot.AddComponent<UltimateCataclysmVfxRunner>();
            riftAnim.Init(duration: duration, spinDegreesPerSec: empowered ? -95f : -68f, startScale: 0.25f, endScale: 1.08f, riseSpeed: 0f, fadePointLight: null);

            // 6 Perimeter Rising Arcane Pillars
            for (int p = 0; p < 6; p++)
            {
                float ang = p * 60f * Mathf.Deg2Rad;
                Vector3 pos = new Vector3(Mathf.Cos(ang) * radius * 0.88f, 2.4f, Mathf.Sin(ang) * radius * 0.88f);
                CreateUltimatePrimitive(root.transform, $"RunePillar_{p}", PrimitiveType.Cylinder,
                    pos, new Vector3(0.18f, 2.4f, 0.18f), p % 2 == 0 ? cyanCol : violetCol);
            }
        }

        var anim = root.AddComponent<UltimateCataclysmVfxRunner>();
        anim.Init(duration: duration, spinDegreesPerSec: empowered ? 58f : 38f, startScale: 0.78f, endScale: 1.04f, riseSpeed: 0f, fadePointLight: null);
    }

    private void SpawnElaraUltimateSupernovaBurst(Vector3 impactOrigin, float radius, bool empowered, bool lightweightRemote)
    {
        var root = new GameObject("VFX_Elara_AstralSupernova");
        root.transform.position = new Vector3(impactOrigin.x, impactOrigin.y + 0.08f, impactOrigin.z);

        Color violetGlow = new Color(0.72f, 0.32f, 1.00f, 0.52f);
        Color cyanCore = new Color(0.42f, 0.96f, 1.00f, 0.86f);
        Color starWhite = new Color(0.94f, 0.96f, 1.00f, 0.94f);

        // 1) Towering 16m Astral Supernova Pillar (ลำแสงซูเปอร์โนวาสูงเสียดฟ้า!)
        float pillarH = empowered ? 17.0f : 13.5f;
        float pillarW = empowered ? 2.4f : 1.75f;
        CreateUltimatePrimitive(root.transform, "SupernovaPillarOuter", PrimitiveType.Cylinder,
            new Vector3(0f, pillarH * 0.5f, 0f), new Vector3(pillarW, pillarH * 0.5f, pillarW), violetGlow);
        CreateUltimatePrimitive(root.transform, "SupernovaPillarMid", PrimitiveType.Cylinder,
            new Vector3(0f, pillarH * 0.5f, 0f), new Vector3(pillarW * 0.55f, pillarH * 0.52f, pillarW * 0.55f), cyanCore);
        CreateUltimatePrimitive(root.transform, "SupernovaPillarCore", PrimitiveType.Cylinder,
            new Vector3(0f, pillarH * 0.5f, 0f), new Vector3(pillarW * 0.24f, pillarH * 0.54f, pillarW * 0.24f), starWhite);

        // 2) Expanding Starlight Singularity Dome
        CreateUltimatePrimitive(root.transform, "SupernovaDome", PrimitiveType.Sphere,
            new Vector3(0f, 0.45f, 0f), Vector3.one * (radius * 1.55f),
            new Color(0.56f, 0.38f, 1.00f, 0.30f));

        // 3) Shockwave Rings + 6-Ray Celestial Starburst
        var ring1 = BuildFlatRingMesh("SupernovaRingOuter", radius * 0.72f, radius * 1.12f, lightweightRemote ? 18 : 32,
            GetArcaneVfxMaterial(violetAccent: true));
        ring1.transform.SetParent(root.transform, false);

        Light flashLight = null;
        if (!lightweightRemote)
        {
            var ring2 = BuildFlatRingMesh("SupernovaRingInner", radius * 0.34f, radius * 0.56f, 24,
                GetArcaneVfxMaterial(violetAccent: false));
            ring2.transform.SetParent(root.transform, false);
            ring2.transform.localPosition = new Vector3(0f, 0.08f, 0f);

            for (int r = 0; r < 6; r++)
            {
                float ang = r * 60f;
                var ray = CreateUltimatePrimitive(root.transform, $"StarburstRay_{r}", PrimitiveType.Cube,
                    Quaternion.Euler(0f, ang, 0f) * new Vector3(0f, 0.14f, radius * 0.58f),
                    new Vector3(0.22f, 0.14f, radius * 1.05f), r % 2 == 0 ? cyanCore : violetGlow);
                ray.transform.localRotation = Quaternion.Euler(0f, ang, 0f);
            }
        }

        // 4) Explosive Starlight Particle Burst (ใช้ Player Burst เฉพาะ ไม่โดน YeenBossLegacyVFXReplacer ดักเปลี่ยนเป็นหินน้ำตาล!)
        SpawnPlayerSkillSparkBurst(
            impactOrigin + Vector3.up * 0.45f,
            radius * (empowered ? 1.45f : 1.18f),
            new Color(0.68f, 0.30f, 1.00f, 1f),
            new Color(0.45f, 0.96f, 1.00f, 1f),
            lightweightRemote ? 20 : (empowered ? 56 : 40));

        var anim = root.AddComponent<UltimateCataclysmVfxRunner>();
        anim.Init(
            duration: empowered ? 1.25f : 0.98f,
            spinDegreesPerSec: empowered ? 220f : 150f,
            startScale: 0.30f,
            endScale: 1.22f,
            riseSpeed: 0.06f,
            fadePointLight: flashLight);
    }

    private static GameObject CreateUltimatePrimitive(Transform parent, string name, PrimitiveType type, Vector3 localPos, Vector3 localScale, Color color)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;
        var col = go.GetComponent<Collider>();
        if (col != null) Destroy(col);
        var rend = go.GetComponent<Renderer>();
        if (rend != null) UrpMaterialHelper.ApplyTransparentColor(rend, color, disableShadows: true);
        return go;
    }

    private static Material _sPlayerSparkParticleMat;
    private static Texture2D _sPlayerSparkSoftCircleTex;

    private static Material GetPlayerSparkParticleMaterial()
    {
        if (_sPlayerSparkParticleMat != null) return _sPlayerSparkParticleMat;

        if (_sPlayerSparkSoftCircleTex == null)
        {
            const int sz = 32;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var px = new Color[sz * sz];
            float half = (sz - 1) * 0.5f;
            for (int y = 0; y < sz; y++)
            {
                float ny = (y - half) / half;
                for (int x = 0; x < sz; x++)
                {
                    float nx = (x - half) / half;
                    float d = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = Mathf.Pow(Mathf.Clamp01(1f - d), 1.85f);
                    px[y * sz + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            _sPlayerSparkSoftCircleTex = tex;
        }

        // Sprites/Default รองรับ Vertex Color (ParticleSystem.main.startColor) ใน URP 100% โดยไม่เกิด Keyword mismatch!
        Shader sh = Shader.Find("Sprites/Default");
        if (sh == null) sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        var mat = new Material(sh);
        mat.mainTexture = _sPlayerSparkSoftCircleTex;
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", _sPlayerSparkSoftCircleTex);
        mat.color = Color.white;
        _sPlayerSparkParticleMat = mat;
        return _sPlayerSparkParticleMat;
    }

    /// <summary>
    /// ระเบิดพาร์ติเคิลเฉพาะสกิลผู้เล่น (ชื่อ VFX_PlayerSkillBurst และใช้ Soft Circle Sprite Material ที่รับสี startColor จริง ไม่ใช่สี่เหลี่ยมขาว!)
    /// </summary>
    private void SpawnPlayerSkillSparkBurst(Vector3 pos, float radius, Color primaryColor, Color coreColor, int count)
    {
        float vfxMult = GameUserSettings.GetAllySparkCountMultiplier(IsLocallyControlled);
        if (vfxMult <= 0.01f) return;
        int scaledCount = Mathf.Clamp(Mathf.RoundToInt(count * vfxMult), 4, 80);

        var go = new GameObject("VFX_PlayerSkillBurst");
        go.transform.position = pos;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.duration = 0.25f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.42f, 0.82f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(radius * 1.15f, radius * 2.55f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.24f, 0.56f);
        main.startColor = new ParticleSystem.MinMaxGradient(primaryColor, coreColor);
        main.gravityModifier = 0.55f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.stopAction = ParticleSystemStopAction.Destroy;

        var em = ps.emission;
        em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)scaledCount) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Hemisphere;
        shape.radius = Mathf.Max(0.35f, radius * 0.28f);

        var sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 1.0f), new Keyframe(0.7f, 0.55f), new Keyframe(1f, 0f)));

        var rend = go.GetComponent<ParticleSystemRenderer>();
        if (rend != null)
        {
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            rend.sharedMaterial = GetPlayerSparkParticleMaterial();
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            rend.receiveShadows = false;
        }

        ps.Play();
        Destroy(go, 1.5f);
    }

    private static GameObject BuildFlatRingMesh(string objName, float innerRadius, float outerRadius, int segments, Material mat)
    {
        var go = new GameObject(objName);
        var mf = go.AddComponent<MeshFilter>();
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;

        int seg = Mathf.Max(8, segments);
        var verts = new Vector3[seg * 2];
        var tris = new int[seg * 12]; // double-sided for clear camera readability

        for (int i = 0; i < seg; i++)
        {
            float a = (i / (float)seg) * Mathf.PI * 2f;
            float c = Mathf.Cos(a);
            float s = Mathf.Sin(a);
            verts[i * 2] = new Vector3(c * innerRadius, 0f, s * innerRadius);
            verts[i * 2 + 1] = new Vector3(c * outerRadius, 0f, s * outerRadius);

            int next = (i + 1) % seg;
            int i0 = i * 2;
            int i1 = i * 2 + 1;
            int n0 = next * 2;
            int n1 = next * 2 + 1;

            int t = i * 12;
            // Top face
            tris[t] = i0; tris[t + 1] = i1; tris[t + 2] = n1;
            tris[t + 3] = i0; tris[t + 4] = n1; tris[t + 5] = n0;
            // Bottom face
            tris[t + 6] = i0; tris[t + 7] = n1; tris[t + 8] = i1;
            tris[t + 9] = i0; tris[t + 10] = n0; tris[t + 11] = n1;
        }

        var mesh = new Mesh { name = objName + "_Mesh" };
        mesh.vertices = verts;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        mf.sharedMesh = mesh;
        return go;
    }

    private static bool IsAnyTextFieldFocused()
    {
        if (EventSystem.current == null) return false;
        var selected = EventSystem.current.currentSelectedGameObject;
        if (selected == null) return false;
        return selected.GetComponent<TMP_InputField>() != null || selected.GetComponent<UnityEngine.UI.InputField>() != null;
    }
}
