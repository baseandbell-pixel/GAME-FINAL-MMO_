using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Fusion;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Partial class of MonsterEnemyNPC: unique multi-boss skill kits (all 6 boss archetypes). Pure cut-and-move preserving GUID 100%.
/// </summary>
public partial class MonsterEnemyNPC
{
    // ------------------------------------------------------------------ Unique Multi-Boss Skill Kits (All 6 Boss Archetypes!)

    public BossSkillKit GetBossSkillKit()
    {
        return animatorBridge != null && animatorBridge.Config != null
            ? animatorBridge.Config.bossSkillKit
            : BossSkillKit.DefaultOgre;
    }

    public Color GetBossSkillVfxColor()
    {
        if (animatorBridge != null && animatorBridge.Config != null)
            return animatorBridge.Config.bossSkillVfxColor;
        return new Color(1.0f, 0.22f, 0.12f, 1f);
    }

    private float GetBossPrimarySkillTriggerRange()
    {
        switch (GetBossSkillKit())
        {
            case BossSkillKit.SoulEaterDragon: return 28.0f;
            case BossSkillKit.UnknownFrostVoid: return 25.0f;
            case BossSkillKit.MinotaurWarbull: return 24.0f;
            case BossSkillKit.DragonFlyInferno: return 24.0f;
            case BossSkillKit.LordOfDeathNecro: return 28.0f;
            default: return bossSlamRadius + 6.5f;
        }
    }

    private float GetBossSecondarySkillTriggerRange()
    {
        switch (GetBossSkillKit())
        {
            case BossSkillKit.SoulEaterDragon: return 11.0f;
            case BossSkillKit.UnknownFrostVoid: return 24.0f;
            case BossSkillKit.MinotaurWarbull: return 10.5f;
            case BossSkillKit.DragonFlyInferno: return 28.0f;
            case BossSkillKit.LordOfDeathNecro: return 11.0f;
            default: return bossCleaveRadius + 2.5f;
        }
    }

    private void StartBossPrimarySkillAuthority(PlayerCombat target)
    {
        switch (GetBossSkillKit())
        {
            case BossSkillKit.SoulEaterDragon:
                StartMultiPointBossSkillAuthority(target, skillCode: 1, maxTargets: 4, impactRadius: 4.6f, telegraphSec: 1.15f, dmgMult: 1.45f, healPctPerHit: 0.03f, castName: "SOUL FIREBALL VOLLEY", popupTag: "SOUL FIREBALL!");
                break;
            case BossSkillKit.UnknownFrostVoid:
            {
                string nm = animatorBridge?.Config != null ? animatorBridge.Config.monsterName : gameObject.name;
                if (nm.IndexOf("Small", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    StartUnknownBlinkStrikeAuthority(target); // Small = Agile Dash Assassin!
                else if (nm.IndexOf("Large", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    StartThemedRadialCleaveAuthority(radius: 7.4f, telegraphSec: 1.05f, dmgMult: 1.18f, castName: "GLACIAL TITAN SLAM", popupTag: "FROST SLAM!"); // Large = Juggernaut Tank!
                else
                    StartMultiPointBossSkillAuthority(target, skillCode: 2, maxTargets: 3, impactRadius: 3.3f, telegraphSec: 1.25f, dmgMult: 1.08f, healPctPerHit: 0f, castName: "VOID RIFT NOVA", popupTag: "VOID RIFT!"); // Medium = Archmage Caster!
                break;
            }
            case BossSkillKit.MinotaurWarbull:
                StartMinotaurChargeAuthority(target);
                break;
            case BossSkillKit.DragonFlyInferno:
                StartDragonFlameBreathAuthority(target);
                break;
            case BossSkillKit.LordOfDeathNecro:
                StartMultiPointBossSkillAuthority(target, skillCode: 4, maxTargets: 4, impactRadius: 4.6f, telegraphSec: 1.15f, dmgMult: 1.48f, healPctPerHit: 0.04f, castName: "SOUL REAPER CURSE", popupTag: "SOUL REAPER!");
                break;
            case BossSkillKit.ThreeDemonsElite:
            {
                string nm = animatorBridge?.Config != null ? animatorBridge.Config.monsterName : gameObject.name;
                if (nm.IndexOf("Blue", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    StartMultiPointBossSkillAuthority(target, skillCode: 2, maxTargets: 3, impactRadius: 3.4f, telegraphSec: 1.15f, dmgMult: 1.18f, healPctPerHit: 0f, castName: "FROST SHARD VOLLEY", popupTag: "FROST SHARDS!");
                else if (nm.IndexOf("Brown", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    StartBossLaneChargeAuthority(target, chargeLength: 12.0f, laneWidth: 3.8f, telegraphSec: 1.05f, castName: "BOULDER RAM CHARGE", popupTag: "EARTH RAM!", slamRadius: 5.5f);
                else
                    StartMultiPointBossSkillAuthority(target, skillCode: 3, maxTargets: 3, impactRadius: 3.5f, telegraphSec: 1.10f, dmgMult: 1.24f, healPctPerHit: 0f, castName: "HELLFIRE VOLLEY", popupTag: "HELLFIRE!");
                break;
            }
            case BossSkillKit.AncientGolemElite:
                StartThemedRadialCleaveAuthority(radius: 7.5f, telegraphSec: 1.05f, dmgMult: 1.42f, castName: "ANCIENT STONE QUAKE", popupTag: "STONE QUAKE!");
                break;
            default:
                StartBossSlamAuthority(target);
                break;
        }
    }

    private void StartBossSecondarySkillAuthority(PlayerCombat target)
    {
        switch (GetBossSkillKit())
        {
            case BossSkillKit.SoulEaterDragon:
                StartThemedRadialCleaveAuthority(radius: 8.2f, telegraphSec: 0.92f, dmgMult: 1.40f, castName: "TAIL SWEEP VORTEX", popupTag: "TAIL VORTEX!");
                break;
            case BossSkillKit.UnknownFrostVoid:
            {
                string nm = animatorBridge?.Config != null ? animatorBridge.Config.monsterName : gameObject.name;
                if (nm.IndexOf("Small", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    StartMultiPointBossSkillAuthority(target, skillCode: 2, maxTargets: 2, impactRadius: 3.0f, telegraphSec: 1.20f, dmgMult: 1.02f, healPctPerHit: 0f, castName: "VOID RIFT NOVA", popupTag: "VOID RIFT!");
                else if (nm.IndexOf("Large", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    StartBossLaneChargeAuthority(target, chargeLength: 13.0f, laneWidth: 4.2f, telegraphSec: 1.10f, castName: "GLACIAL BULLRUSH", popupTag: "FROST RUSH!", slamRadius: 5.8f);
                else
                    StartUnknownBlinkStrikeAuthority(target);
                break;
            }
            case BossSkillKit.MinotaurWarbull:
                StartThemedRadialCleaveAuthority(radius: 8.0f, telegraphSec: 0.92f, dmgMult: 1.45f, castName: "EARTHSHAKER STOMP", popupTag: "EARTHSHAKER!");
                break;
            case BossSkillKit.DragonFlyInferno:
                StartMultiPointBossSkillAuthority(target, skillCode: 3, maxTargets: 4, impactRadius: 4.8f, telegraphSec: 1.15f, dmgMult: 1.50f, healPctPerHit: 0f, castName: "SKYFIRE METEOR BARRAGE", popupTag: "METEOR RAIN!");
                break;
            case BossSkillKit.LordOfDeathNecro:
                StartThemedRadialCleaveAuthority(radius: 8.2f, telegraphSec: 0.92f, dmgMult: 1.45f, castName: "DEATH SCYTHE CLEAVE", popupTag: "SCYTHE HARVEST!");
                break;
            case BossSkillKit.ThreeDemonsElite:
            {
                string nm = animatorBridge?.Config != null ? animatorBridge.Config.monsterName : gameObject.name;
                if (nm.IndexOf("Blue", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    StartThemedRadialCleaveAuthority(radius: 6.0f, telegraphSec: 0.98f, dmgMult: 1.18f, castName: "FROST NOVA", popupTag: "FROST NOVA!");
                else if (nm.IndexOf("Brown", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    StartThemedRadialCleaveAuthority(radius: 6.4f, telegraphSec: 1.00f, dmgMult: 1.28f, castName: "EARTH CRUSH STOMP", popupTag: "EARTH CRUSH!");
                else
                    StartDragonFlameBreathAuthority(target); // Red Demon = Fiery Breath Cone!
                break;
            }
            case BossSkillKit.AncientGolemElite:
                StartBossLaneChargeAuthority(target, chargeLength: 14.0f, laneWidth: 4.4f, telegraphSec: 1.05f, castName: "TITAN RAM CHARGE", popupTag: "RAM CHARGE!", slamRadius: 6.2f);
                break;
            default:
                StartBossCleaveAuthority();
                break;
        }
    }

    // ---- Shared Multi-Point Boss Skill (Soul Fireball Volley / Void Rift Nova / Skyfire Meteor Barrage / Soul Reaper Curse) ----

    private void StartMultiPointBossSkillAuthority(
        PlayerCombat target, byte skillCode, int maxTargets, float impactRadius,
        float telegraphSec, float dmgMult, float healPctPerHit, string castName, string popupTag)
    {
        if (!IsAlive || !IsBoss || _isBossSlamming || target == null) return;
        if (_swingRoutine != null) { StopCoroutine(_swingRoutine); _swingRoutine = null; _isSwinging = false; }
        if (_bossSlamRoutine != null) StopCoroutine(_bossSlamRoutine);

        _isBossSlamming = true;
        float baseCd = Mathf.Max(3.8f, bossSlamCooldown * 0.80f);
        float cd = IsEnragedNet ? Mathf.Max(3.0f, baseCd * 0.70f) : baseCd;
        if (skillCode == 3)
        {
            _nextBossCleaveAt = Time.time + cd;
            _nextBossSlamAt = Mathf.Max(_nextBossSlamAt, Time.time + 2.2f);
        }
        else
        {
            _nextBossSlamAt = Time.time + cd;
            _nextBossCleaveAt = Mathf.Max(_nextBossCleaveAt, Time.time + 2.2f);
        }
        _nextAttackAt = Time.time + telegraphSec + 0.65f;
        _hyperArmorUntil = Time.time + telegraphSec + 0.65f;

        FaceInstant(target.transform.position);

        // Gather up to maxTargets living players in 18m, and pad remaining impact zones around primary target so even solo fights look epic!
        var centers = new List<Vector3>(maxTargets);
        float floorRefY = transform.position.y - GetGroundPivotHeight();
        for (int i = 0; i < PlayerCombat.All.Count && centers.Count < maxTargets; i++)
        {
            PlayerCombat p = PlayerCombat.All[i];
            if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
            if (PlanarDistance(transform.position, p.transform.position) <= 28.0f)
            {
                Vector3 pt = p.transform.position;
                pt.y = SandboxWorldSpawner.SampleGroundY(pt, floorRefY);
                centers.Add(pt);
            }
        }
        if (centers.Count == 0)
        {
            Vector3 pt = target.transform.position;
            pt.y = SandboxWorldSpawner.SampleGroundY(pt, floorRefY);
            centers.Add(pt);
        }

        Vector3 anchor = centers[0];
        int extraIdx = 0;
        while (centers.Count < maxTargets)
        {
            float ang = (extraIdx * 2.15f) + Random.Range(0f, 0.7f);
            float r = Random.Range(3.4f, 5.8f);
            Vector3 pt = new Vector3(anchor.x + Mathf.Cos(ang) * r, anchor.y, anchor.z + Mathf.Sin(ang) * r);
            pt.y = SandboxWorldSpawner.SampleGroundY(pt, floorRefY);
            centers.Add(pt);
            extraIdx++;
        }

        _bossSlamRoutine = StartCoroutine(MultiPointBossSkillRoutine(
            centers, skillCode, impactRadius, telegraphSec, dmgMult, healPctPerHit, castName, popupTag));
    }

    private IEnumerator MultiPointBossSkillRoutine(
        List<Vector3> centers, byte skillCode, float impactRadius, float telegraphSec,
        float dmgMult, float healPctPerHit, string castName, string popupTag)
    {
        float dur = IsEnragedNet ? Mathf.Max(0.85f, telegraphSec * 0.85f) : telegraphSec;
        Vector3 p0 = centers.Count > 0 ? centers[0] : transform.position;
        Vector3 p1 = centers.Count > 1 ? centers[1] : p0;
        Vector3 p2 = centers.Count > 2 ? centers[2] : p0;
        Vector3 p3 = centers.Count > 3 ? centers[3] : p0;
        RPC_BossMultiPointTelegraph(skillCode, centers.Count, p0, p1, p2, p3, impactRadius, dur, castName, popupTag);

        float endAt = Time.time + dur;
        while (Time.time < endAt && IsAlive && !IsStunnedNet && State != NpcState.Staggered && State != NpcState.Returning && State != NpcState.Idle)
            yield return null;

        if (IsAlive && !IsStunnedNet && State != NpcState.Staggered && State != NpcState.Returning && State != NpcState.Idle && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            RPC_BossMultiPointImpact(skillCode, centers.Count, p0, p1, p2, p3, impactRadius);

            int rawDmg = Mathf.RoundToInt(AttackDamage * dmgMult);
            int finalDmg = Mathf.Min(rawDmg, AttackDamage * 2);
            _lastDamageDealtToPlayerStamp = Time.time;

            int playersHit = 0;
            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;

                bool hitAny = false;
                for (int c = 0; c < centers.Count; c++)
                {
                    if (PlanarDistance(centers[c], p.transform.position) <= impactRadius)
                    {
                        hitAny = true;
                        break;
                    }
                }
                if (hitAny)
                {
                    p.RPC_ReceiveNpcDamage(Object.Id, finalDmg);
                    ApplyKitElementalStatusAuthority(p, skillCode);
                    playersHit++;
                }
            }

            if (healPctPerHit > 0f && playersHit > 0 && MaxHealth > 0 && CurrentHealth < MaxHealth)
            {
                int healAmt = Mathf.Clamp(Mathf.RoundToInt(MaxHealth * healPctPerHit * playersHit), 15, 350 * playersHit);
                CurrentHealth = Mathf.Min(MaxHealth, CurrentHealth + healAmt);
                RPC_BossHealPopup(healAmt);
            }
        }

        yield return new WaitForSeconds(0.55f);
        _isBossSlamming = false;
        _bossSlamRoutine = null;
    }

    // ---- Minotaur & AncientGolem Signature Skill: BULLDOZER / TITAN RAM CHARGE (Telegraphed Lane Rush + Trample!) ----

    private void StartMinotaurChargeAuthority(PlayerCombat target)
    {
        StartBossLaneChargeAuthority(target, chargeLength: 16.0f, laneWidth: 4.8f, telegraphSec: 1.05f, castName: "BULLDOZER CHARGE", popupTag: "CHARGE!", slamRadius: 6.5f);
    }

    private void StartBossLaneChargeAuthority(
        PlayerCombat target, float chargeLength, float laneWidth, float telegraphSec,
        string castName, string popupTag, float slamRadius)
    {
        if (!IsAlive || !IsBoss || _isBossSlamming || target == null) return;
        if (_swingRoutine != null) { StopCoroutine(_swingRoutine); _swingRoutine = null; _isSwinging = false; }
        if (_bossSlamRoutine != null) StopCoroutine(_bossSlamRoutine);

        _isBossSlamming = true;
        float cd = IsEnragedNet ? 3.5f : Mathf.Min(bossSlamCooldown * 0.82f, 5.0f);
        _nextBossSlamAt = Time.time + cd;
        _nextBossCleaveAt = Mathf.Max(_nextBossCleaveAt, Time.time + 2.4f);
        _nextAttackAt = Time.time + 2.1f;
        _hyperArmorUntil = Time.time + 2.4f;

        FaceInstant(target.transform.position);
        Vector3 dir = target.transform.position - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) dir = transform.forward;
        dir.Normalize();

        float floorRefY = transform.position.y - GetGroundPivotHeight();
        Vector3 startFloor = new Vector3(transform.position.x, SandboxWorldSpawner.SampleGroundY(transform.position, floorRefY), transform.position.z);
        _bossSlamRoutine = StartCoroutine(MinotaurChargeAuthorityRoutine(startFloor, dir, chargeLength, laneWidth, telegraphSec, castName, popupTag, slamRadius));
    }

    private IEnumerator MinotaurChargeAuthorityRoutine(
        Vector3 startFloor, Vector3 dir, float chargeLength, float laneWidth, float telegraphSec,
        string castName, string popupTag, float slamRadius)
    {
        float dur = IsEnragedNet ? Mathf.Max(0.82f, telegraphSec * 0.85f) : telegraphSec;
        RPC_BossLaneTelegraph(startFloor, dir, chargeLength, laneWidth, dur, castName, popupTag);

        float endAt = Time.time + dur;
        while (Time.time < endAt && IsAlive && !IsStunnedNet && State != NpcState.Staggered && State != NpcState.Returning && State != NpcState.Idle)
        {
            FaceDirection(dir, Time.deltaTime * 8f);
            yield return null;
        }

        if (IsAlive && !IsStunnedNet && State != NpcState.Staggered && State != NpcState.Returning && State != NpcState.Idle && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            animatorBridge?.ReleaseSkill();
            int trampleDmg = Mathf.Min(Mathf.RoundToInt(AttackDamage * 1.65f), AttackDamage * 2);
            var alreadyHit = new HashSet<PlayerCombat>();

            const float rushDur = 0.68f;
            float speed = chargeLength / rushDur;
            float elapsed = 0f;
            float nextTrailAt = 0f;
            float maxArenaRad = Mathf.Max(16f, personalLeashRadius * 0.88f);

            while (elapsed < rushDur && IsAlive && !IsStunnedNet && State != NpcState.Staggered)
            {
                float stepDt = Mathf.Min(Time.deltaTime, 0.05f);
                elapsed += stepDt;
                float stepDist = speed * stepDt;
                Vector3 nextPos = transform.position + dir * stepDist;
                nextPos.y = transform.position.y;

                // Only stop on REAL vertical walls/pillars (probe high enough to clear the Colosseum center disc!), SafeZone, or Arena Barrier!
                if (SafeZone.IsPointInAnySafeZone(nextPos, 1.0f)) break;
                if (HomePosition != Vector3.zero && PlanarDistance(nextPos, HomePosition) > maxArenaRad) break;
                if (ProbeObstacleLocal(transform.position, dir, Mathf.Max(1.6f, stepDist + 0.9f), out RaycastHit pillarHit, probeHeightOffset: 1.75f))
                {
                    // ARENA 3 GIMMICK — MINOTAUR WALL-SLAM COUNTER! Baiting Bulldozer Charge into a Colosseum Pillar STUNS Minotaur for 3.2s!
                    if (GetBossSkillKit() == BossSkillKit.MinotaurWarbull)
                    {
                        _currentMoveSpeed = 0f;
                        animatorBridge?.SetWorldSpeed(0f);
                        _isBossSlamming = false;
                        _bossSlamRoutine = null;
                        State = NpcState.Staggered;
                        BaseStaggerEndTimeField?.SetValue(this, Time.time + 3.2f);
                        RPC_MinotaurPillarWallSlam(pillarHit.point);
                        yield break;
                    }
                    break;
                }

                ResolveObstaclePenetrationLocal(ref nextPos);
                nextPos.y = transform.position.y;
                SnapToGround(ref nextPos, searchUp: 3.0f, searchDown: 4.5f);
                transform.position = nextPos;
                transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
                _currentMoveSpeed = speed;
                animatorBridge?.SetWorldSpeed(Mathf.Max(9.5f, speed * 0.55f));

                if (elapsed >= nextTrailAt)
                {
                    nextTrailAt = elapsed + 0.11f;
                    Vector3 trailFloor = new Vector3(nextPos.x, nextPos.y - GetGroundPivotHeight() + 0.15f, nextPos.z);
                    RPC_BossChargeTrailBurst(trailFloor);
                }

                for (int i = 0; i < PlayerCombat.All.Count; i++)
                {
                    PlayerCombat p = PlayerCombat.All[i];
                    if (p == null || !p.IsSpawned || p.IsDead || alreadyHit.Contains(p) || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                    if (IsWithin3DSkillHit(nextPos - Vector3.up * GetGroundPivotHeight(), p.transform.position, laneWidth * 0.62f + 1.15f, 3.2f))
                    {
                        alreadyHit.Add(p);
                        _lastDamageDealtToPlayerStamp = Time.time;
                        p.RPC_ReceiveNpcDamage(Object.Id, trampleDmg);
                        SendPlayerStatusOrImpulseAuthority(p, BossStatusType.None, 0f, 0, p.transform.position - transform.position, 4.0f, 1);
                    }
                }
                yield return null;
            }
            _currentMoveSpeed = 0f;
            animatorBridge?.SetWorldSpeed(0f);
            RPC_MonsterPlayAttack(2, isCounter: false);
            Vector3 impactFloor = new Vector3(transform.position.x, transform.position.y - GetGroundPivotHeight(), transform.position.z);
            RPC_BossThemedWaveImpact(impactFloor, slamRadius, spinBoss: false);
            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead || alreadyHit.Contains(p) || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                if (IsWithin3DSkillHit(impactFloor, p.transform.position, slamRadius, 2.2f))
                {
                    p.RPC_ReceiveNpcDamage(Object.Id, Mathf.RoundToInt(trampleDmg * 0.85f));
                    SendPlayerStatusOrImpulseAuthority(p, BossStatusType.None, 0f, 0, p.transform.position - impactFloor, 3.4f, 1);
                }
            }
        }

        yield return new WaitForSeconds(0.50f);
        _isBossSlamming = false;
        _bossSlamRoutine = null;
    }

    // ---- The Unknown Signature Skill 2: PHANTOM BLINK STRIKE (Shadow Dash + Parryable Void Slash!) ----

    private void StartUnknownBlinkStrikeAuthority(PlayerCombat target)
    {
        if (!IsAlive || !IsBoss || _isBossSlamming || target == null) return;
        if (_swingRoutine != null) { StopCoroutine(_swingRoutine); _swingRoutine = null; _isSwinging = false; }
        if (_bossSlamRoutine != null) StopCoroutine(_bossSlamRoutine);

        _isBossSlamming = true;
        float baseCd = Mathf.Max(10.5f, bossCleaveCooldown);
        float cd = IsEnragedNet ? Mathf.Max(7.8f, baseCd * 0.74f) : baseCd;
        _nextBossCleaveAt = Time.time + cd;
        _nextBossSlamAt = Mathf.Max(_nextBossSlamAt, Time.time + 3.2f);
        _nextAttackAt = Time.time + 1.85f;
        _hyperArmorUntil = Time.time + 1.45f;

        FaceInstant(target.transform.position);
        Vector3 toT = target.transform.position - transform.position;
        toT.y = 0f;
        float dist = Mathf.Clamp(toT.magnitude, 2.5f, 13.0f);
        Vector3 dir = toT.sqrMagnitude > 0.01f ? toT.normalized : transform.forward;
        float floorRefY = transform.position.y - GetGroundPivotHeight();
        Vector3 startFloor = new Vector3(transform.position.x, SandboxWorldSpawner.SampleGroundY(transform.position, floorRefY), transform.position.z);

        _bossSlamRoutine = StartCoroutine(UnknownBlinkStrikeRoutine(target, startFloor, dir, dist));
    }

    private IEnumerator UnknownBlinkStrikeRoutine(PlayerCombat target, Vector3 startFloor, Vector3 dir, float dist)
    {
        float telegraphSec = IsEnragedNet ? 0.92f : 1.10f;
        RPC_BossLaneTelegraph(startFloor, dir, dist, 2.4f, telegraphSec, "PHANTOM BLINK STRIKE", "BLINK!");

        float glintLead = Mathf.Clamp(parryTelegraphLeadTime, 0.16f, 0.28f);
        float glintAt = Time.time + Mathf.Max(0f, telegraphSec - glintLead);
        bool glintSent = false;
        float endAt = Time.time + telegraphSec;
        while (Time.time < endAt && IsAlive && !IsStunnedNet && State != NpcState.Staggered && State != NpcState.Returning && State != NpcState.Idle)
        {
            if (!glintSent && Time.time >= glintAt)
            {
                glintSent = true;
                RPC_MonsterParryTelegraph(glintLead, isHeavyBrute: true);
            }
            yield return null;
        }

        if (IsAlive && !IsStunnedNet && State != NpcState.Staggered && State != NpcState.Returning && State != NpcState.Idle && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            if (target != null && target.IsSpawned && !target.IsDead && !SafeZone.IsPlayerInAnySafeZone(target))
            {
                // Lock dash endpoint to the telegraphed lane destination so dodging sideways actually evades the blink strike.
                Vector3 laneEnd = startFloor + dir * dist;
                Vector3 endPos = new Vector3(laneEnd.x, SandboxWorldSpawner.SampleGroundY(laneEnd, transform.position.y - GetGroundPivotHeight()) + GetGroundPivotHeight(), laneEnd.z);
                if (!SafeZone.IsPointInAnySafeZone(endPos, 1.0f))
                {
                    // Visible high-speed 0.18s Phantom Dash down the rectangular lane (with frost burst trail!)
                    Vector3 dashStart = transform.position;
                    const float dashDur = 0.18f;
                    float dashT = 0f;
                    animatorBridge?.ReleaseSkill();
                    while (dashT < dashDur && IsAlive && !IsStunnedNet && State != NpcState.Staggered)
                    {
                        dashT += Time.deltaTime;
                        float u = Mathf.Clamp01(dashT / dashDur);
                        Vector3 cur = Vector3.Lerp(dashStart, endPos, u);
                        cur.y = transform.position.y;
                        ResolveObstaclePenetrationLocal(ref cur);
                        cur.y = transform.position.y;
                        SnapToGround(ref cur, searchUp: 3.5f, searchDown: 4.5f);
                        transform.position = cur;
                        animatorBridge?.SetWorldSpeed(10f);
                        yield return null;
                    }
                    animatorBridge?.SetWorldSpeed(0f);
                    Vector3 trailFloor = new Vector3(transform.position.x, transform.position.y - GetGroundPivotHeight() + 0.15f, transform.position.z);
                    RPC_BossChargeTrailBurst(trailFloor);
                }
                FaceInstant(target.transform.position);
            }

            Vector3 slashFloor = new Vector3(transform.position.x, transform.position.y - GetGroundPivotHeight(), transform.position.z);
            RPC_BossThemedWaveImpact(slashFloor, 4.2f, spinBoss: false);
            int blinkDmg = Mathf.Min(Mathf.RoundToInt(AttackDamage * 1.12f), AttackDamage * 2);
            _lastDamageDealtToPlayerStamp = Time.time;

            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                if (PlanarDistance(transform.position, p.transform.position) <= 4.2f)
                {
                    p.RPC_ReceiveNpcDamage(Object.Id, blinkDmg);
                    SendPlayerStatusOrImpulseAuthority(p, BossStatusType.Chill, 3.5f, 0, Vector3.zero, 0f, 0);
                }
            }
        }

        yield return new WaitForSeconds(0.45f);
        _isBossSlamming = false;
        _bossSlamRoutine = null;
    }

    // ---- DragonFly Signature Skill 1: INFERNO FLAME BREATH (90° Cone Telegraph + 3 Scorching Waves!) ----

    private void StartDragonFlameBreathAuthority(PlayerCombat target)
    {
        if (!IsAlive || !IsBoss || _isBossSlamming || target == null) return;
        if (_swingRoutine != null) { StopCoroutine(_swingRoutine); _swingRoutine = null; _isSwinging = false; }
        if (_bossSlamRoutine != null) StopCoroutine(_bossSlamRoutine);

        _isBossSlamming = true;
        float cd = IsEnragedNet ? 3.6f : 4.8f;
        _nextBossSlamAt = Time.time + cd;
        _nextBossCleaveAt = Mathf.Max(_nextBossCleaveAt, Time.time + 2.2f);
        _nextAttackAt = Time.time + 2.1f;
        _hyperArmorUntil = Time.time + 2.1f;

        FaceInstant(target.transform.position);
        Vector3 dir = target.transform.position - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) dir = transform.forward;
        dir.Normalize();

        float floorRefY = transform.position.y - GetGroundPivotHeight();
        Vector3 originFloor = new Vector3(transform.position.x, SandboxWorldSpawner.SampleGroundY(transform.position, floorRefY), transform.position.z);
        _bossSlamRoutine = StartCoroutine(DragonFlameBreathRoutine(originFloor, dir, coneRange: 15.0f, halfAngleDeg: 50f, telegraphSec: 1.05f));
    }

    private IEnumerator DragonFlameBreathRoutine(Vector3 originFloor, Vector3 dir, float coneRange, float halfAngleDeg, float telegraphSec)
    {
        float dur = IsEnragedNet ? Mathf.Max(0.85f, telegraphSec * 0.85f) : telegraphSec;
        RPC_BossConeTelegraph(originFloor, dir, coneRange, halfAngleDeg, dur, "INFERNO FLAME BREATH", "FLAME BREATH!");

        float endAt = Time.time + dur;
        while (Time.time < endAt && IsAlive && !IsStunnedNet && State != NpcState.Staggered && State != NpcState.Returning && State != NpcState.Idle)
            yield return null;

        if (IsAlive && !IsStunnedNet && State != NpcState.Staggered && State != NpcState.Returning && State != NpcState.Idle && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            RPC_BossConeBreathBurst(originFloor, dir, coneRange, halfAngleDeg);
            int tickDmg = Mathf.Max(8, Mathf.RoundToInt(AttackDamage * 0.62f));
            float cosLimit = Mathf.Cos(halfAngleDeg * Mathf.Deg2Rad);

            for (int wave = 0; wave < 3 && IsAlive && !IsStunnedNet && State != NpcState.Staggered && State != NpcState.Returning && State != NpcState.Idle; wave++)
            {
                _lastDamageDealtToPlayerStamp = Time.time;
                for (int i = 0; i < PlayerCombat.All.Count; i++)
                {
                    PlayerCombat p = PlayerCombat.All[i];
                    if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                    Vector3 toP = p.transform.position - transform.position;
                    toP.y = 0f;
                    float d = toP.magnitude;
                    if (d <= coneRange && (d < 1.2f || Vector3.Dot(dir, toP / d) >= cosLimit))
                    {
                        p.RPC_ReceiveNpcDamage(Object.Id, tickDmg);
                        if (wave == 0)
                            SendPlayerStatusOrImpulseAuthority(p, BossStatusType.Burn, 4.0f, Mathf.Max(6, AttackDamage / 4), Vector3.zero, 0f, 0);
                    }
                }
                yield return new WaitForSeconds(0.24f);
            }
        }

        yield return new WaitForSeconds(0.45f);
        _isBossSlamming = false;
        _bossSlamRoutine = null;
    }

    // ---- Themed Radial Cleave (Tail Sweep Vortex / Earthshaker Stomp / Death Scythe Cleave — Parryable!) ----

    private void StartThemedRadialCleaveAuthority(float radius, float telegraphSec, float dmgMult, string castName, string popupTag)
    {
        if (!IsAlive || !IsBoss || _isBossSlamming) return;
        if (_swingRoutine != null) { StopCoroutine(_swingRoutine); _swingRoutine = null; _isSwinging = false; }
        if (_bossSlamRoutine != null) StopCoroutine(_bossSlamRoutine);

        _isBossSlamming = true;
        float cd = IsEnragedNet ? 4.4f : Mathf.Min(bossCleaveCooldown, 6.2f);
        _nextBossCleaveAt = Time.time + cd;
        _nextBossSlamAt = Mathf.Max(_nextBossSlamAt, Time.time + 2.2f);
        _nextAttackAt = Time.time + telegraphSec + 0.65f;
        _hyperArmorUntil = Time.time + telegraphSec + 0.50f;

        Vector3 groundCenter = transform.position;
        float floorRefY = transform.position.y - GetGroundPivotHeight();
        groundCenter.y = SandboxWorldSpawner.SampleGroundY(groundCenter, floorRefY);
        _bossSlamRoutine = StartCoroutine(ThemedRadialCleaveRoutine(groundCenter, radius, telegraphSec, dmgMult, castName, popupTag));
    }

    private IEnumerator ThemedRadialCleaveRoutine(Vector3 groundCenter, float radius, float telegraphSec, float dmgMult, string castName, string popupTag)
    {
        float dur = IsEnragedNet ? Mathf.Max(0.72f, telegraphSec * 0.88f) : telegraphSec;
        RPC_BossThemedCleaveTelegraph(groundCenter, radius, dur, castName, popupTag);

        float glintLead = Mathf.Clamp(parryTelegraphLeadTime, 0.16f, Mathf.Max(0.16f, dur - 0.15f));
        float glintAt = Time.time + Mathf.Max(0f, dur - glintLead);
        bool glintSent = false;

        float endAt = Time.time + dur;
        while (Time.time < endAt && IsAlive && !IsStunnedNet && State != NpcState.Staggered && State != NpcState.Returning && State != NpcState.Idle)
        {
            if (!glintSent && Time.time >= glintAt)
            {
                glintSent = true;
                RPC_MonsterParryTelegraph(glintLead, isHeavyBrute: true);
            }
            yield return null;
        }

        if (IsAlive && !IsStunnedNet && State != NpcState.Staggered && State != NpcState.Returning && State != NpcState.Idle && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            RPC_BossThemedWaveImpact(groundCenter, radius, spinBoss: true);
            int finalDmg = Mathf.Min(Mathf.RoundToInt(AttackDamage * dmgMult), AttackDamage * 2);
            _lastDamageDealtToPlayerStamp = Time.time;

            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                if (IsWithin3DSkillHit(groundCenter, p.transform.position, radius, maxHeightDiff: IsGroundJumpableWaveKit() ? 1.35f : 3.6f))
                {
                    p.RPC_ReceiveNpcDamage(Object.Id, finalDmg);
                    ApplyRadialCleaveStatusAuthority(p);
                }
            }
        }

        yield return new WaitForSeconds(0.50f);
        _isBossSlamming = false;
        _bossSlamRoutine = null;
    }

    // ---- True Phase 2 Boss Ultimate Skills (Unlocked at <= 50% HP!) ----

    private void StartBossPhase2UltimateAuthority(PlayerCombat target)
    {
        if (!IsAlive || !IsBoss || !IsEnragedNet || _isBossSlamming || target == null) return;
        if (_swingRoutine != null) { StopCoroutine(_swingRoutine); _swingRoutine = null; _isSwinging = false; }
        if (_bossSlamRoutine != null) StopCoroutine(_bossSlamRoutine);

        _isBossSlamming = true;
        BossSkillKit kit = GetBossSkillKit();
        _nextBossPhase2UltAt = Time.time + (kit == BossSkillKit.UnknownFrostVoid ? 18.0f : 13.5f);
        _nextBossSlamAt = Mathf.Max(_nextBossSlamAt, Time.time + 3.8f);
        _nextBossCleaveAt = Mathf.Max(_nextBossCleaveAt, Time.time + 3.8f);
        _nextAttackAt = Time.time + 2.8f;
        _hyperArmorUntil = Time.time + 3.2f;

        FaceInstant(target.transform.position);

        switch (kit)
        {
            case BossSkillKit.MinotaurWarbull:
                _bossSlamRoutine = StartCoroutine(MinotaurTripleSeismicPhase2Routine());
                break;
            case BossSkillKit.SoulEaterDragon:
                _bossSlamRoutine = StartCoroutine(PurpleEaterSingularityPhase2Routine());
                break;
            case BossSkillKit.UnknownFrostVoid:
            {
                string nm = animatorBridge?.Config != null ? animatorBridge.Config.monsterName : gameObject.name;
                if (nm.IndexOf("Large", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    _bossSlamRoutine = StartCoroutine(MinotaurTripleSeismicPhase2Routine()); // Large Unknown = 3-wave Glacial Tremor!
                else
                    _bossSlamRoutine = StartCoroutine(UnknownCrossRiftPhase2Routine(target));
                break;
            }
            case BossSkillKit.DragonFlyInferno:
                _bossSlamRoutine = StartCoroutine(DragonFlyDiveBombPhase2Routine(target));
                break;
            case BossSkillKit.LordOfDeathNecro:
                _bossSlamRoutine = StartCoroutine(LordOfDeathSummonNovaPhase2Routine());
                break;
            default:
                _bossSlamRoutine = StartCoroutine(MinotaurTripleSeismicPhase2Routine());
                break;
        }
    }

    /// <summary>Minotaur / Ogre / Ancient Golem Phase 2 Ultimate: 3 expanding seismic shockwaves (5.5m -> 9.5m -> 13.5m) with heavy knockback!</summary>
    private IEnumerator MinotaurTripleSeismicPhase2Routine()
    {
        Vector3 center = new Vector3(transform.position.x, transform.position.y - GetGroundPivotHeight(), transform.position.z);
        RPC_BossThemedCleaveTelegraph(center, 13.5f, 1.15f, "TITAN TREMOR (PHASE II)", "SEISMIC NOVA!");
        yield return new WaitForSeconds(1.15f);

        float[] radii = { 5.5f, 9.5f, 13.5f };
        int dmg = Mathf.Min(Mathf.RoundToInt(AttackDamage * 1.15f), AttackDamage * 2);
        for (int w = 0; w < radii.Length && IsAlive && !IsStunnedNet && State != NpcState.Staggered; w++)
        {
            if (Object == null || !Object.IsValid || !Object.HasStateAuthority) break;
            float r = radii[w];
            RPC_BossThemedWaveImpact(center, r, spinBoss: false);
            _lastDamageDealtToPlayerStamp = Time.time;

            float innerR = w == 0 ? 0f : radii[w - 1] - 1.5f;
            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                float d = PlanarDistance(center, p.transform.position);
                // Jumpable Ground Shockwave! Jumping above +1.35m over the ground clears the seismic ring cleanly!
                if (d >= innerR && d <= r && IsPlayerGroundedForWave(center.y, p.transform.position.y))
                {
                    p.RPC_ReceiveNpcDamage(Object.Id, dmg);
                    SendPlayerStatusOrImpulseAuthority(p, BossStatusType.None, 0f, 0, p.transform.position - center, 3.2f, 1);
                }
            }
            yield return new WaitForSeconds(0.55f);
        }

        yield return new WaitForSeconds(0.45f);
        _isBossSlamming = false;
        _bossSlamRoutine = null;
    }

    /// <summary>Purple Eater Phase 2 Ultimate: Swirling Soul Singularity pulls players inward for 1.35s, then explodes in a Parryable Soul Nova!</summary>
    private IEnumerator PurpleEaterSingularityPhase2Routine()
    {
        Vector3 center = new Vector3(transform.position.x, transform.position.y - GetGroundPivotHeight(), transform.position.z);
        const float pullDur = 1.35f;
        RPC_BossSingularityPullVfx(center, 11.5f, pullDur);

        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            PlayerCombat p = PlayerCombat.All[i];
            if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
            if (PlanarDistance(center, p.transform.position) <= 15.0f)
                SendPlayerStatusOrImpulseAuthority(p, BossStatusType.SoulDrain, 3.2f, 0, center, 4.4f, 2);
        }

        float glintLead = 0.24f;
        yield return new WaitForSeconds(Mathf.Max(0.1f, pullDur - glintLead));
        if (IsAlive && !IsStunnedNet && State != NpcState.Staggered)
            RPC_MonsterParryTelegraph(glintLead, isHeavyBrute: true);
        yield return new WaitForSeconds(glintLead);

        if (IsAlive && !IsStunnedNet && State != NpcState.Staggered && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            RPC_BossThemedWaveImpact(center, 9.5f, spinBoss: true);
            int novaDmg = Mathf.Min(Mathf.RoundToInt(AttackDamage * 1.55f), AttackDamage * 2);
            _lastDamageDealtToPlayerStamp = Time.time;
            int hits = 0;
            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                if (PlanarDistance(center, p.transform.position) <= 9.5f)
                {
                    p.RPC_ReceiveNpcDamage(Object.Id, novaDmg);
                    SendPlayerStatusOrImpulseAuthority(p, BossStatusType.SoulDrain, 3.5f, 0, p.transform.position - center, 3.2f, 1);
                    hits++;
                }
            }
            if (hits > 0 && MaxHealth > 0 && CurrentHealth < MaxHealth)
            {
                int heal = Mathf.Clamp(Mathf.RoundToInt(MaxHealth * 0.04f * hits), 25, 400 * hits);
                CurrentHealth = Mathf.Min(MaxHealth, CurrentHealth + heal);
                RPC_BossHealPopup(heal);
            }

            // ARENA 1 GIMMICK — PURPLE EATER SOUL SIPHON CRYSTAL! Stand in the violet ring for 1.2s to shatter it before it heals Purple Eater!
            if (_arenaGimmickRoutine == null)
            {
                float ang = Random.Range(0f, Mathf.PI * 2f);
                Vector3 crystalFloor = center + new Vector3(Mathf.Cos(ang) * 7.2f, 0f, Mathf.Sin(ang) * 7.2f);
                crystalFloor.y = SandboxWorldSpawner.SampleGroundY(crystalFloor, center.y);
                _arenaGimmickRoutine = StartCoroutine(PurpleEaterSoulCrystalGimmickRoutine(crystalFloor));
            }
        }

        yield return new WaitForSeconds(0.50f);
        _isBossSlamming = false;
        _bossSlamRoutine = null;
    }

    /// <summary>The Unknown Phase 2 Ultimate: 4-way Abyssal Cross-Rift burst applying Chill!</summary>
    private IEnumerator UnknownCrossRiftPhase2Routine(PlayerCombat target)
    {
        float floorRefY = transform.position.y - GetGroundPivotHeight();
        Vector3 anchor = target != null ? target.transform.position : transform.position;
        anchor.y = SandboxWorldSpawner.SampleGroundY(anchor, floorRefY);
        Vector3 p0 = anchor + new Vector3(4.2f, 0f, 4.2f); p0.y = anchor.y;
        Vector3 p1 = anchor + new Vector3(-4.2f, 0f, 4.2f); p1.y = anchor.y;
        Vector3 p2 = anchor + new Vector3(4.2f, 0f, -4.2f); p2.y = anchor.y;
        Vector3 p3 = anchor + new Vector3(-4.2f, 0f, -4.2f); p3.y = anchor.y;

        RPC_BossMultiPointTelegraph(2, 4, p0, p1, p2, p3, 3.4f, 1.30f, "ABYSSAL CROSS-RIFT (PHASE II)", "CROSS RIFT!");
        yield return new WaitForSeconds(1.30f);

        if (IsAlive && !IsStunnedNet && State != NpcState.Staggered && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            RPC_BossMultiPointImpact(2, 4, p0, p1, p2, p3, 3.4f);
            int dmg = Mathf.Min(Mathf.RoundToInt(AttackDamage * 1.18f), AttackDamage * 2);
            _lastDamageDealtToPlayerStamp = Time.time;
            Vector3[] pts = { p0, p1, p2, p3 };
            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                for (int k = 0; k < pts.Length; k++)
                {
                    if (PlanarDistance(pts[k], p.transform.position) <= 3.4f)
                    {
                        p.RPC_ReceiveNpcDamage(Object.Id, dmg);
                        SendPlayerStatusOrImpulseAuthority(p, BossStatusType.Chill, 3.5f, 0, Vector3.zero, 0f, 0);
                        break;
                    }
                }
            }
        }

        yield return new WaitForSeconds(0.50f);
        _isBossSlamming = false;
        _bossSlamRoutine = null;
    }

    /// <summary>DragonFly Phase 2 Ultimate: Ascends +5.2m into the sky, locks onto target with blazing telegraph, then dive-bombs down!</summary>
    private IEnumerator DragonFlyDiveBombPhase2Routine(PlayerCombat target)
    {
        float floorRefY = transform.position.y - GetGroundPivotHeight();
        Vector3 dropCenter = target != null ? target.transform.position : transform.position;
        dropCenter.y = SandboxWorldSpawner.SampleGroundY(dropCenter, floorRefY);
        const float hoverSec = 1.45f;
        RPC_BossSkyDiveVisual(dropCenter, 8.5f, hoverSec);

        yield return new WaitForSeconds(hoverSec);

        if (IsAlive && !IsStunnedNet && State != NpcState.Staggered && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            Vector3 landPos = dropCenter;
            landPos.y = transform.position.y;
            if (!SafeZone.IsPointInAnySafeZone(landPos, 1.0f) && PlanarDistance(landPos, HomePosition) <= personalLeashRadius * 0.88f)
            {
                ResolveObstaclePenetrationLocal(ref landPos);
                SnapToGround(ref landPos, searchUp: 4.0f, searchDown: 6.0f);
                transform.position = landPos;
            }

            RPC_BossThemedWaveImpact(dropCenter, 8.5f, spinBoss: false);
            // ARENA 4 GIMMICK — DRAGONFLY PHASE 2 PERSISTENT MAGMA POOL (controls arena space for 6.5s!)
            RPC_BossPersistentHazardPool(dropCenter, 5.2f, 6.5f, isLava: true);
            StartCoroutine(BossLavaPoolDamageAuthorityRoutine(dropCenter, 5.2f, 6.5f));
            int dmg = Mathf.Min(Mathf.RoundToInt(AttackDamage * 1.65f), AttackDamage * 2);
            _lastDamageDealtToPlayerStamp = Time.time;

            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                if (PlanarDistance(dropCenter, p.transform.position) <= 8.5f)
                {
                    p.RPC_ReceiveNpcDamage(Object.Id, dmg);
                    SendPlayerStatusOrImpulseAuthority(p, BossStatusType.Burn, 4.5f, Mathf.Max(8, AttackDamage / 4), p.transform.position - dropCenter, 4.0f, 1);
                }
            }
        }

        yield return new WaitForSeconds(0.55f);
        _isBossSlamming = false;
        _bossSlamRoutine = null;
    }

    /// <summary>Lord of the Death Phase 2 Ultimate: Emerald Death Nova + Summons up to 2 Spectral Minions (despawned on Lord's death)!</summary>
    private IEnumerator LordOfDeathSummonNovaPhase2Routine()
    {
        Vector3 center = new Vector3(transform.position.x, transform.position.y - GetGroundPivotHeight(), transform.position.z);
        RPC_BossThemedCleaveTelegraph(center, 8.2f, 1.25f, "NECROMANCER'S HARVEST (PHASE II)", "RISE, UNDEAD!");
        yield return new WaitForSeconds(1.25f);

        if (IsAlive && !IsStunnedNet && State != NpcState.Staggered && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            RPC_BossThemedWaveImpact(center, 8.2f, spinBoss: true);
            int dmg = Mathf.Min(Mathf.RoundToInt(AttackDamage * 1.45f), AttackDamage * 2);
            _lastDamageDealtToPlayerStamp = Time.time;
            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                if (PlanarDistance(center, p.transform.position) <= 8.2f)
                {
                    p.RPC_ReceiveNpcDamage(Object.Id, dmg);
                    SendPlayerStatusOrImpulseAuthority(p, BossStatusType.Curse, 5.0f, Mathf.Max(8, AttackDamage / 4), Vector3.zero, 0f, 0);
                }
            }

            // Summon up to 2 Spectral Minions if currently below cap
            PruneDeadSummonedMinions();
            int needed = Mathf.Max(0, 2 - _summonedMinions.Count);
            if (needed > 0 && Runner != null && Runner.IsRunning)
            {
                EnemyNPC minionPrefab = FindSummonMinionPrefab();
                if (minionPrefab != null)
                {
                    int minionLvl = Mathf.Clamp(ScaledLevel - 6, 1, PlayerCombat.MaxLevel);
                    for (int m = 0; m < needed; m++)
                    {
                        float ang = (m == 0 ? 1.2f : -1.2f) + Random.Range(-0.35f, 0.35f);
                        Vector3 sp = transform.position + new Vector3(Mathf.Cos(ang) * 4.5f, 0f, Mathf.Sin(ang) * 4.5f);
                        sp.y = center.y + 1.2f;
                        EnemyNPC summoned = Runner.Spawn(minionPrefab, sp, Quaternion.identity, null, (r, obj) =>
                        {
                            var e = obj.GetComponent<EnemyNPC>();
                            if (e != null) { e.IsBoss = false; e.ApplyZoneLevel(minionLvl); }
                        });
                        if (summoned != null) _summonedMinions.Add(summoned);
                    }
                }
            }

            // ARENA 5 GIMMICK — LORD OF THE DEATH NECRO SUMMONING TOTEM! Step into emerald ring for 1.3s to purify totem & execute all minions!
            if (_arenaGimmickRoutine == null)
            {
                float ang = Random.Range(0f, Mathf.PI * 2f);
                Vector3 totemFloor = center + new Vector3(Mathf.Cos(ang) * 7.5f, 0f, Mathf.Sin(ang) * 7.5f);
                totemFloor.y = SandboxWorldSpawner.SampleGroundY(totemFloor, center.y);
                _arenaGimmickRoutine = StartCoroutine(LordOfDeathNecroTotemGimmickRoutine(totemFloor));
            }
        }

        yield return new WaitForSeconds(0.55f);
        _isBossSlamming = false;
        _bossSlamRoutine = null;
    }

    private void PruneDeadSummonedMinions()
    {
        for (int i = _summonedMinions.Count - 1; i >= 0; i--)
        {
            var m = _summonedMinions[i];
            if (m == null || !m.IsSpawned || !m.IsAlive)
                _summonedMinions.RemoveAt(i);
        }
    }

    private void DespawnSummonedMinionsAuthority()
    {
        if (Runner == null || !Runner.IsRunning) { _summonedMinions.Clear(); return; }
        for (int i = 0; i < _summonedMinions.Count; i++)
        {
            var m = _summonedMinions[i];
            if (m != null && m.IsSpawned && m.Object != null && m.Object.IsValid && m.Object.HasStateAuthority)
                Runner.Despawn(m.Object);
        }
        _summonedMinions.Clear();
    }

    private static EnemyNPC FindSummonMinionPrefab()
    {
        for (int i = 0; i < MonsterSpawnZone.All.Count; i++)
        {
            var z = MonsterSpawnZone.All[i];
            if (z == null || z.IsBossZone || z.MonsterPrefab == null) continue;
            if (z.MonsterPrefab.name.IndexOf("Goblin", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return z.MonsterPrefab;
        }
        for (int i = 0; i < MonsterSpawnZone.All.Count; i++)
        {
            var z = MonsterSpawnZone.All[i];
            if (z != null && !z.IsBossZone && z.MonsterPrefab != null)
                return z.MonsterPrefab;
        }
        return null;
    }

    // ---- Elemental Status & Impulse Dispatch Helpers ----

    private void ApplyKitElementalStatusAuthority(PlayerCombat p, byte skillCode)
    {
        switch (skillCode)
        {
            case 1: // Soul Fireball (Purple Eater)
                SendPlayerStatusOrImpulseAuthority(p, BossStatusType.SoulDrain, 3.0f, 0, Vector3.zero, 0f, 0);
                break;
            case 2: // Void Rift (The Unknown)
                SendPlayerStatusOrImpulseAuthority(p, BossStatusType.Chill, 3.5f, 0, Vector3.zero, 0f, 0);
                break;
            case 3: // Skyfire Meteor / Demon Elemental Volley
                SendPlayerStatusOrImpulseAuthority(p, BossStatusType.Burn, 4.0f, Mathf.Max(6, AttackDamage / 4), Vector3.zero, 0f, 0);
                break;
            case 4: // Soul Reaper Curse (Lord of the Death)
                SendPlayerStatusOrImpulseAuthority(p, BossStatusType.Curse, 5.0f, Mathf.Max(7, AttackDamage / 4), Vector3.zero, 0f, 0);
                break;
        }
    }

    private void ApplyRadialCleaveStatusAuthority(PlayerCombat p)
    {
        switch (GetBossSkillKit())
        {
            case BossSkillKit.MinotaurWarbull:
            case BossSkillKit.AncientGolemElite:
            case BossSkillKit.DefaultOgre:
                SendPlayerStatusOrImpulseAuthority(p, BossStatusType.None, 0f, 0, p.transform.position - transform.position, 3.4f, 1);
                break;
            case BossSkillKit.SoulEaterDragon:
                SendPlayerStatusOrImpulseAuthority(p, BossStatusType.SoulDrain, 3.0f, 0, p.transform.position - transform.position, 2.2f, 1);
                break;
            case BossSkillKit.LordOfDeathNecro:
                SendPlayerStatusOrImpulseAuthority(p, BossStatusType.Curse, 4.5f, Mathf.Max(7, AttackDamage / 4), Vector3.zero, 0f, 0);
                break;
            case BossSkillKit.ThreeDemonsElite:
            {
                string nm = animatorBridge?.Config != null ? animatorBridge.Config.monsterName : gameObject.name;
                if (nm.IndexOf("Blue", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    SendPlayerStatusOrImpulseAuthority(p, BossStatusType.Chill, 3.5f, 0, Vector3.zero, 0f, 0);
                else if (nm.IndexOf("Brown", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    SendPlayerStatusOrImpulseAuthority(p, BossStatusType.None, 0f, 0, p.transform.position - transform.position, 3.4f, 1);
                else
                    SendPlayerStatusOrImpulseAuthority(p, BossStatusType.Burn, 3.5f, Mathf.Max(5, AttackDamage / 5), Vector3.zero, 0f, 0);
                break;
            }
            case BossSkillKit.UnknownFrostVoid:
            {
                string nm = animatorBridge?.Config != null ? animatorBridge.Config.monsterName : gameObject.name;
                bool isLarge = nm.IndexOf("Large", System.StringComparison.OrdinalIgnoreCase) >= 0;
                SendPlayerStatusOrImpulseAuthority(p, BossStatusType.Chill, 3.5f, 0,
                    isLarge ? (p.transform.position - transform.position) : Vector3.zero, isLarge ? 3.2f : 0f, (byte)(isLarge ? 1 : 0));
                break;
            }
        }
    }

    private void SendPlayerStatusOrImpulseAuthority(
        PlayerCombat target, BossStatusType statusType, float duration, int dmgPerTick,
        Vector3 impulseVec, float impulseStrength, byte impulseMode)
    {
        if (target == null || !target.IsSpawned || target.IsDead || target.IsDodging || target.Object == null || !target.Object.IsValid) return;
        PlayerRef pRef = target.Object.InputAuthority;
        if (pRef == PlayerRef.None) pRef = target.Object.StateAuthority;
        if (pRef == PlayerRef.None) return;
        RPC_ApplyBossStatusOrImpulse(pRef, (byte)statusType, duration, dmgPerTick, impulseVec, impulseStrength, impulseMode);
    }

    // ---- Normal Camp Ranged Caster & Support Shaman AI ----

    public MonsterCombatRole GetEffectiveCombatRole()
    {
        if (IsBoss) return MonsterCombatRole.Melee;
        if (CombatRoleOverride == 1) return MonsterCombatRole.Melee;
        if (CombatRoleOverride == 2) return MonsterCombatRole.RangedCaster;
        if (CombatRoleOverride == 3) return MonsterCombatRole.SupportShaman;
        return animatorBridge != null && animatorBridge.Config != null
            ? animatorBridge.Config.combatRole
            : MonsterCombatRole.Melee;
    }

    private float GetRangedAttackRange()
    {
        return animatorBridge != null && animatorBridge.Config != null
            ? Mathf.Max(6.0f, animatorBridge.Config.rangedAttackRange)
            : 11.5f;
    }

    private void StartRangedProjectileAuthority(PlayerCombat target)
    {
        if (target == null || !IsAlive || _isSwinging) return;
        _isSwinging = true;
        _nextRangedOrSupportAt = Time.time + Random.Range(2.8f, 3.8f);
        _nextAttackAt = Time.time + 1.4f;
        _attackLockUntil = Time.time + 0.85f;
        FaceInstant(target.transform.position);
        _swingRoutine = StartCoroutine(RangedProjectileAuthorityRoutine(target));
    }

    private const float RangedProjectileSpeed = 13.5f;
    private const float RangedProjectileArcHeight = 0.75f;
    private const float RangedProjectileHitRadius = 1.15f;

    public static float ComputeRangedProjectileDuration(Vector3 origin, Vector3 aimPos)
    {
        float dist = Mathf.Max(0.5f, Vector3.Distance(origin, aimPos));
        return Mathf.Clamp(dist / RangedProjectileSpeed, 0.18f, 1.45f);
    }

    public static Vector3 EvaluateRangedProjectilePosition(Vector3 origin, Vector3 aimPos, float u)
    {
        float clampedU = Mathf.Clamp01(u);
        Vector3 pos = Vector3.Lerp(origin, aimPos, clampedU);
        pos.y += Mathf.Sin(clampedU * Mathf.PI) * RangedProjectileArcHeight;
        return pos;
    }

    public static bool DoesProjectileHitBody(Vector3 projPos, Vector3 playerPosition, float hitRadius = RangedProjectileHitRadius)
    {
        Vector3 bodyCenter = playerPosition + Vector3.up * 0.9f;
        float dx = projPos.x - bodyCenter.x;
        float dz = projPos.z - bodyCenter.z;
        float planarSq = dx * dx + dz * dz;
        float dy = Mathf.Abs(projPos.y - bodyCenter.y);
        return planarSq <= hitRadius * hitRadius && dy <= 1.35f;
    }

    private IEnumerator RangedProjectileAuthorityRoutine(PlayerCombat target)
    {
        Vector3 origin = _strikeBone != null
            ? new Vector3(_strikeBone.position.x, Mathf.Max(transform.position.y + 0.7f, _strikeBone.position.y), _strikeBone.position.z)
            : transform.position + Vector3.up * 1.1f;
        Vector3 aimPos = target != null ? target.transform.position + Vector3.up * 0.9f : (origin + transform.forward * 7f);
        Color col = animatorBridge != null && animatorBridge.Config != null
            ? animatorBridge.Config.rangedProjectileColor
            : new Color(0.45f, 1.0f, 0.30f, 1f);

        RPC_MonsterRangedShot(origin, aimPos, col);
        float flightSec = ComputeRangedProjectileDuration(origin, aimPos);
        int dmg = Mathf.Max(3, Mathf.RoundToInt(AttackDamage * 0.88f));
        bool hitLanded = false;
        bool blockedByWall = false;
        float elapsed = 0f;
        Vector3 prevProjPos = origin;

        while (elapsed < flightSec)
        {
            elapsed += Time.deltaTime;
            float u = Mathf.Clamp01(elapsed / flightSec);
            Vector3 projPos = EvaluateRangedProjectilePosition(origin, aimPos, u);

            Vector3 seg = projPos - prevProjPos;
            float segLen = seg.magnitude;
            if (segLen > 0.01f && Physics.Raycast(prevProjPos, seg / segLen, out RaycastHit wallHit, segLen, ~0, QueryTriggerInteraction.Ignore))
            {
                if (wallHit.collider != null &&
                    wallHit.collider.GetComponentInParent<PlayerCombat>() == null &&
                    wallHit.collider.GetComponentInParent<EnemyNPC>() == null)
                {
                    blockedByWall = true;
                    break;
                }
            }
            prevProjPos = projPos;

            if (Object != null && Object.IsValid && Object.HasStateAuthority)
            {
                for (int i = 0; i < PlayerCombat.All.Count; i++)
                {
                    PlayerCombat p = PlayerCombat.All[i];
                    if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                    if (DoesProjectileHitBody(projPos, p.transform.position))
                    {
                        p.RPC_ReceiveNpcDamage(Object.Id, dmg);
                        hitLanded = true;
                        break;
                    }
                }
            }

            if (hitLanded) break;
            yield return null;
        }

        if (!hitLanded && !blockedByWall && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                if (DoesProjectileHitBody(aimPos, p.transform.position, 1.45f))
                {
                    p.RPC_ReceiveNpcDamage(Object.Id, dmg);
                    break;
                }
            }
        }
        _isSwinging = false;
        _swingRoutine = null;
    }

    private bool TryStartSupportHealAuthority()
    {
        EnemyNPC injuredAlly = null;
        float lowestFrac = 0.74f;
        for (int i = 0; i < All.Count; i++)
        {
            EnemyNPC e = All[i];
            if (e == null || e == this || !e.IsSpawned || !e.IsAlive || e.IsBoss) continue;
            if (PlanarDistance(transform.position, e.transform.position) > 14.5f) continue;
            float frac = e.CurrentHealth / (float)Mathf.Max(1, e.MaxHealth);
            if (frac < lowestFrac)
            {
                lowestFrac = frac;
                injuredAlly = e;
            }
        }
        if (injuredAlly == null) return false;

        _isSwinging = true;
        _nextRangedOrSupportAt = Time.time + 8.5f;
        _attackLockUntil = Time.time + 1.55f;
        FaceInstant(injuredAlly.transform.position);
        _swingRoutine = StartCoroutine(SupportShamanHealRoutine(injuredAlly));
        return true;
    }

    private IEnumerator SupportShamanHealRoutine(EnemyNPC ally)
    {
        if (ally == null || ally.Object == null || !ally.Object.IsValid)
        {
            _isSwinging = false;
            _swingRoutine = null;
            yield break;
        }
        RPC_MonsterSupportHealBeam(ally.Object.Id, 1.35f);
        float endAt = Time.time + 1.35f;
        // Interruptible! If the player hits/flinches/stuns the Shaman mid-channel, heal is cancelled!
        while (Time.time < endAt && IsAlive && !IsStunnedNet && State != NpcState.Staggered && Time.time >= _hitFlinchUntil)
            yield return null;

        if (Time.time >= endAt && IsAlive && !IsStunnedNet && ally != null && ally.IsSpawned && ally.IsAlive && ally.Object.HasStateAuthority)
        {
            int healAmt = Mathf.Max(12, Mathf.RoundToInt(ally.MaxHealth * 0.22f));
            ally.CurrentHealth = Mathf.Min(ally.MaxHealth, ally.CurrentHealth + healAmt);
        }
        _isSwinging = false;
        _swingRoutine = null;
    }

    // ------------------------------------------------------------------ Boss AoE Ground Slam (Telegraphed & Dodgeable)

    private void StartBossSlamAuthority(PlayerCombat target)
    {
        if (!IsAlive || !IsBoss || _isBossSlamming || target == null) return;
        if (_swingRoutine != null) { StopCoroutine(_swingRoutine); _swingRoutine = null; _isSwinging = false; }
        if (_bossSlamRoutine != null) StopCoroutine(_bossSlamRoutine);

        _isBossSlamming = true;
        float cd = IsEnragedNet ? Mathf.Max(5.5f, bossSlamCooldown * 0.72f) : bossSlamCooldown;
        _nextBossSlamAt = Time.time + cd;
        _nextAttackAt = Time.time + bossSlamTelegraphSeconds + 0.9f;
        _hyperArmorUntil = Time.time + bossSlamTelegraphSeconds + 0.65f;

        FaceInstant(target.transform.position);
        Vector3 slamCenter = Vector3.Lerp(transform.position, target.transform.position, 0.35f);
        // แปลงความสูงเป็นระดับพื้นดินจริง (หัก GetGroundPivotHeight ออก) เพื่อให้วงแดงเตือนทาบพื้นพอดีไม่ลอยกลางอากาศระดับหัวคน
        float floorRefY = transform.position.y - GetGroundPivotHeight();
        slamCenter.y = SandboxWorldSpawner.SampleGroundY(slamCenter, floorRefY);

        _bossSlamRoutine = StartCoroutine(BossSlamAuthorityRoutine(slamCenter));
    }

    private IEnumerator BossSlamAuthorityRoutine(Vector3 groundCenter)
    {
        float telegraphDur = IsEnragedNet ? Mathf.Max(0.85f, bossSlamTelegraphSeconds * 0.85f) : bossSlamTelegraphSeconds;
        RPC_BossSlamTelegraph(groundCenter, bossSlamRadius, telegraphDur);

        float endAt = Time.time + telegraphDur;
        while (Time.time < endAt && IsAlive && !IsStunnedNet && State != NpcState.Staggered)
            yield return null;

        if (IsAlive && !IsStunnedNet && State != NpcState.Staggered && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            RPC_BossSlamImpact(groundCenter, bossSlamRadius);

            int rawSlam = Mathf.RoundToInt(AttackDamage * bossSlamDamageMultiplier);
            int slamDmg = Mathf.Min(rawSlam, AttackDamage * 2);
            _lastDamageDealtToPlayerStamp = Time.time;

            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead) continue;
                if (SafeZone.IsPlayerInAnySafeZone(p)) continue;

                float dist = PlanarDistance(groundCenter, p.transform.position);
                if (dist <= bossSlamRadius)
                {
                    p.RPC_ReceiveNpcDamage(Object.Id, slamDmg);
                }
            }
        }

        yield return new WaitForSeconds(0.55f);
        _isBossSlamming = false;
        _bossSlamRoutine = null;
    }

    // ------------------------------------------------------------------ Boss Stationary 360° Cleave (Phase 2 / Anti-Backhug, Parryable & Zero Wall-Clip)

    private bool HasPlayerFlankingBehind(float maxRadius)
    {
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var p = PlayerCombat.All[i];
            if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
            Vector3 toP = p.transform.position - transform.position;
            toP.y = 0f;
            float d = toP.magnitude;
            if (d > 0.2f && d <= maxRadius)
            {
                if (Vector3.Dot(transform.forward, toP / d) < -0.15f)
                    return true;
            }
        }
        return false;
    }

    /// <summary>ตัวช่วยทดสอบใน Play Mode: สั่งให้บอสออกท่า 360° Cleave ทันทีบน State Authority</summary>
    public bool TryTriggerBossCleaveForTest()
    {
        if (!IsSpawned || !Object.HasStateAuthority || !IsAlive || !IsBoss || _isBossSlamming) return false;
        StartBossCleaveAuthority();
        return true;
    }

    private void StartBossCleaveAuthority()
    {
        if (!IsAlive || !IsBoss || _isBossSlamming) return;
        if (_swingRoutine != null) { StopCoroutine(_swingRoutine); _swingRoutine = null; _isSwinging = false; }
        if (_bossSlamRoutine != null) StopCoroutine(_bossSlamRoutine);

        _isBossSlamming = true;
        float cd = IsEnragedNet ? Mathf.Max(6.5f, bossCleaveCooldown * 0.78f) : bossCleaveCooldown;
        _nextBossCleaveAt = Time.time + cd;
        // เว้นระยะห่างจาก Slam อย่างน้อย 3.8 วินาที เพื่อไม่ให้บอสออกท่าใหญ่ 2 ท่าติดกันจนผู้เล่นหนีไม่ทัน
        _nextBossSlamAt = Mathf.Max(_nextBossSlamAt, Time.time + 3.8f);
        _nextAttackAt = Time.time + bossCleaveTelegraphSeconds + 0.85f;
        _hyperArmorUntil = Time.time + bossCleaveTelegraphSeconds + 0.50f;

        Vector3 groundCenter = transform.position;
        float floorRefY = transform.position.y - GetGroundPivotHeight();
        groundCenter.y = SandboxWorldSpawner.SampleGroundY(groundCenter, floorRefY);
        _bossSlamRoutine = StartCoroutine(BossCleaveAuthorityRoutine(groundCenter));
    }

    private IEnumerator BossCleaveAuthorityRoutine(Vector3 groundCenter)
    {
        float telegraphDur = IsEnragedNet ? Mathf.Max(0.70f, bossCleaveTelegraphSeconds * 0.90f) : bossCleaveTelegraphSeconds;
        RPC_BossCleaveTelegraph(groundCenter, bossCleaveRadius, telegraphDur);

        // ยิงแสงเตือน Parry Glint ช่วง 0.22 วินาทีสุดท้ายก่อนฟาดกวาด เพื่อให้ผู้เล่นกด [F] Perfect Parry สวนได้จริง
        float glintLead = Mathf.Clamp(parryTelegraphLeadTime, 0.16f, Mathf.Max(0.16f, telegraphDur - 0.15f));
        float glintAt = Time.time + Mathf.Max(0f, telegraphDur - glintLead);
        bool glintSent = false;

        float endAt = Time.time + telegraphDur;
        while (Time.time < endAt && IsAlive && !IsStunnedNet && State != NpcState.Staggered && State != NpcState.Returning && State != NpcState.Idle)
        {
            if (!glintSent && Time.time >= glintAt)
            {
                glintSent = true;
                RPC_MonsterParryTelegraph(glintLead, isHeavyBrute: true);
            }
            yield return null;
        }

        if (IsAlive && !IsStunnedNet && State != NpcState.Staggered && State != NpcState.Returning && State != NpcState.Idle && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            RPC_BossCleaveImpact(groundCenter, bossCleaveRadius);

            int rawCleave = Mathf.RoundToInt(AttackDamage * bossCleaveDamageMultiplier);
            int cleaveDmg = Mathf.Min(rawCleave, AttackDamage * 2);
            _lastDamageDealtToPlayerStamp = Time.time;

            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead) continue;
                if (SafeZone.IsPlayerInAnySafeZone(p)) continue;

                // ฟาดกวาดรอบตัว 360° ภายในรัศมี bossCleaveRadius (หลบด้วย Ctrl, บล็อก หรือ Perfect Parry ด้วย [F] ได้!)
                float dist = PlanarDistance(transform.position, p.transform.position);
                if (dist <= bossCleaveRadius)
                {
                    p.RPC_ReceiveNpcDamage(Object.Id, cleaveDmg);
                }
            }
        }

        yield return new WaitForSeconds(0.50f);
        _isBossSlamming = false;
        _bossSlamRoutine = null;
    }

    private IEnumerator MeleeSwingImpactRoutine(PlayerCombat target, bool isCounter, bool isHeavyBrute)
    {
        // Enforce human-reactable minimum impact delay (>= 0.48s) so players have a crisp ~0.34s Where Winds Meet Parry Flash window!
        float baseImpactDelay = Mathf.Max(0.48f, attackImpactDelay);
        float baseCounterDelay = Mathf.Max(0.42f, counterImpactDelay);
        float delay = isCounter ? baseCounterDelay : (isHeavyBrute ? baseImpactDelay + 0.24f : baseImpactDelay);

        // Ensure Counter impact never lands inside PlayerCombat's 0.4 * AttackCooldown anti-spam rejection window!
        if (isCounter)
        {
            float safeTime = _lastDamageDealtToPlayerStamp + (AttackCooldown * 0.42f) + 0.06f;
            float neededDelay = safeTime - Time.time;
            if (neededDelay > delay)
                delay = Mathf.Min(neededDelay, 0.72f);
        }

        // Fire Parry Telegraph Glint (~0.34s before impact for crisp readable Perfect Parry timing across all mobs!)
        float glintLead = Mathf.Clamp(Mathf.Max(parryTelegraphLeadTime, 0.32f), 0.24f, Mathf.Max(0.24f, delay - 0.10f));
        float preGlintWait = Mathf.Max(0f, delay - glintLead);
        if (preGlintWait > 0.01f)
            yield return new WaitForSeconds(preGlintWait);

        if (IsAlive && !IsStunnedNet && State != NpcState.Staggered && (enableParryTelegraphGlint || isHeavyBrute))
        {
            RPC_MonsterParryTelegraph(glintLead, isHeavyBrute);
        }

        yield return new WaitForSeconds(glintLead);

        // Active Multi-Frame Bone / Weapon-Tip Directional Sweep Window (0.18s across real frames — sidestepping behind shoulder cleanly dodges!)
        if (IsAlive && !IsStunnedNet && State != NpcState.Staggered)
        {
            float mult = isCounter ? counterDamageMultiplier : (isHeavyBrute ? 1.35f : 1.0f);
            int rawDmg = Mathf.RoundToInt(AttackDamage * mult);
            int maxAccepted = IsBoss ? AttackDamage * 2 : AttackDamage + 4;
            int dmg = (isCounter || isHeavyBrute) ? Mathf.Min(rawDmg, maxAccepted) : AttackDamage;
            float baseReach = AttackRange + Mathf.Max(0.45f, impactReachSlack * 0.55f) + (isHeavyBrute ? 0.35f : 0f);
            float boneHitRadius = IsBoss ? 2.15f : 1.35f;
            float minFrontDot = isHeavyBrute ? 0.15f : 0.37f; // ~±68° crisp forward weapon sweep arc (no phantom back hits!)

            var hitThisSwing = new HashSet<PlayerCombat>();
            const float sweepDuration = 0.18f;
            float sweepEnd = Time.time + sweepDuration;
            while (Time.time <= sweepEnd && IsAlive && !IsStunnedNet && State != NpcState.Staggered)
            {
                Vector3 strikePos = _strikeBone != null ? _strikeBone.position : (transform.position + transform.forward * (AttackRange * 0.65f));
                for (int i = 0; i < PlayerCombat.All.Count; i++)
                {
                    PlayerCombat p = PlayerCombat.All[i];
                    if (p == null || !p.IsSpawned || p.IsDead || hitThisSwing.Contains(p) || SafeZone.IsPlayerInAnySafeZone(p)) continue;

                    Vector3 toP = p.transform.position - transform.position;
                    float dy = Mathf.Abs(toP.y);
                    if (dy > 2.65f) continue;
                    toP.y = 0f;
                    float dist = toP.magnitude;

                    bool inCone = dist < 0.70f || Vector3.Dot(transform.forward, toP / dist) >= minFrontDot;
                    bool boneSwept = Vector3.Distance(strikePos, p.transform.position + Vector3.up * 0.9f) <= boneHitRadius;
                    if ((dist <= baseReach && inCone) || (boneSwept && inCone))
                    {
                        hitThisSwing.Add(p);
                        _lastDamageDealtToPlayerStamp = Time.time;
                        p.RPC_ReceiveNpcDamage(Object.Id, dmg);
                        if (IsBoss && IsSpawned && Object != null && Object.HasStateAuthority
                            && GetMythicAffix(ZoneSignature, BossDifficultyTierNet) == MythicAffixKind.Vampiric
                            && MaxHealth > 0 && CurrentHealth > 0 && CurrentHealth < MaxHealth)
                        {
                            int leech = ComputeVampiricHealAmount(MaxHealth);
                            if (leech > 0)
                            {
                                CurrentHealth = Mathf.Min(MaxHealth, CurrentHealth + leech);
                                _lastValidArenaHp = CurrentHealth;
                            }
                        }
                        if (isHeavyBrute || isCounter || IsBoss)
                            RPC_WeaponClashSparkAndHitStop(p.transform.position + Vector3.up * 1.0f, isHeavyBrute || IsBoss);
                    }
                }
                yield return null;
            }
        }

        // Keep feet planted until the Animator finishes the Attack state (safety cap 1.35s)
        float waitEnd = Time.time + 1.35f;
        while (Time.time < waitEnd && IsAlive && !IsStunnedNet && State != NpcState.Staggered)
        {
            if (Time.time >= _attackLockUntil && (animatorBridge == null || !animatorBridge.IsInAttackState))
                break;
            yield return null;
        }

        _isSwinging = false;
        _swingRoutine = null;
    }
}
