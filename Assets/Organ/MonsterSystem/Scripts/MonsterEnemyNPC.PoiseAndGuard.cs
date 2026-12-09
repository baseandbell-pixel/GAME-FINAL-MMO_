using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Fusion;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Partial class of MonsterEnemyNPC: anti-stunlock poise, guard, counter, guard break and arena boundary check. Pure cut-and-move preserving GUID 100%.
/// </summary>
public partial class MonsterEnemyNPC
{
    // ------------------------------------------------------------------ Anti-Stunlock Poise, Guard, Counter & Guard Break

    private float _nextOutsideArenaCalloutAt;

    /// <summary>เรียกจาก EnemyNPC ก่อนหัก HP ทันทีเมื่อผู้เล่นยิงบอสจากนอกกำแพงหมอก (กันทั้งฮิตปิดชีพและกันคืนเลือดผิดคนใน Co-op!)</summary>
    protected override void OnBossOutsideArenaBlocked(PlayerCombat attacker)
    {
        if (!IsSpawned || !Object.HasStateAuthority) return;
        if (Time.time >= _nextOutsideArenaCalloutAt)
        {
            _nextOutsideArenaCalloutAt = Time.time + 1.15f;
            RPC_MonsterSpeciesCallout("ENTER ARENA!", new Color(1.0f, 0.35f, 0.25f, 1f));
        }
    }

    private void HandleBaseOnHit()
    {
        if (!IsSpawned || !IsAlive) return;

        // Only State Authority decides Guard / Counter / Guard Break / Poise; RPCs sync visuals to all peers
        if (!Object.HasStateAuthority) return;

        PlayerCombat attacker = FindLikelyAttacker(7.5f);
        if (attacker == null && IsBoss) attacker = FindLikelyAttacker(38.0f);
        if (attacker != null)
            _lastKnownAttacker = attacker;

        // หมายเหตุ: การบล็อกดาเมจจากนอกกำแพงหมอก (BossArenaBarrier) ถูกตรวจแบบ Pre-Damage ใน EnemyNPC
        // ด้วยตัวตนผู้โจมตีจริง (info.Source) แล้ว จึงไม่ทำ Post-Damage Rollback ที่อาจคืนเลือดบอสผิดจังหวะใน Co-op!
        int hpBeforeThisHit = _lastValidArenaHp;
        _lastValidArenaHp = CurrentHealth;

        // Visual Hit-Stop + Metallic Clash Sparks on Heavy / Guard-Break hits against Bosses!
        if (IsBoss && IsGuardBreakingAttack(attacker) && attacker != null)
            RPC_WeaponClashSparkAndHitStop(Vector3.Lerp(transform.position, attacker.transform.position, 0.45f) + Vector3.up * 1.2f, true);
        if (attacker != null && !TargetId.IsValid)
        {
            TargetId = attacker.Object.Id;
            if (State == NpcState.Idle || State == NpcState.Patrol)
                State = NpcState.Chasing;
        }

        // Case 1: Player hit the monster while Guarding!
        if (IsGuarding)
        {
            bool isGuardBreaker = IsGuardBreakingAttack(attacker);
            if (isGuardBreaker)
            {
                // GUARD BREAK! Heavy Attack / Stealth Backstab / Combo 3 shatters Guard -> Stun 1.5s + Knockback!
                ExitGuardAuthority();
                IsStunnedNet = true;
                _stunUntil = Time.time + guardBreakStunDuration;
                _consecutiveHits = 0;
                ApplyMicroKnockbackAuthority(attacker, microKnockbackDistance * 1.35f);
                RPC_MonsterGuardFeedback((byte)MonsterGuardFeedback.GuardBreak);
                if (verboseLogs) Debug.Log($"[MonsterEnemyNPC] {name} GUARD BROKEN by Heavy/Combo3/Stealth! Stunned for {guardBreakStunDuration:0.0}s.");
            }
            else
            {
                // BLOCKED! Spamming Light Combo 1/2 into Guard triggers immediate Counter-Attack!
                ExitGuardAuthority();
                RPC_MonsterGuardFeedback((byte)MonsterGuardFeedback.Blocked);
                if (attacker != null && !attacker.IsDead && !SafeZone.IsPlayerInAnySafeZone(attacker))
                {
                    // TurtleShell Species Mechanic: Shell Thorns reflects 25% damage back at light spammers!
                    string spName = animatorBridge?.Config != null ? animatorBridge.Config.monsterName : gameObject.name;
                    if (!IsBoss && spName.IndexOf("Turtle", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        int thornsDmg = Mathf.Max(5, Mathf.RoundToInt(AttackDamage * 0.45f));
                        attacker.RPC_ReceiveNpcDamage(Object.Id, thornsDmg);
                        RPC_MonsterSpeciesCallout("SHELL THORNS!", new Color(0.28f, 0.90f, 0.78f, 1f));
                    }

                    FaceInstant(attacker.transform.position);
                    int counterIdx = animatorBridge != null && animatorBridge.AttackVariantCount >= 2 ? 1 : 0;
                    StartMeleeSwingAuthority(attacker, counterIdx, isCounter: true, isHeavyBrute: false);
                    if (verboseLogs) Debug.Log($"[MonsterEnemyNPC] {name} BLOCKED hit and launched COUNTER-ATTACK!");
                }
            }
            return;
        }

        // Species Mechanics on Non-Guard Hit: Golem Heavy Weakness + Goblin Pack Rally!
        {
            string spName = animatorBridge?.Config != null ? animatorBridge.Config.monsterName : gameObject.name;
            if (!IsBoss && spName.IndexOf("Golem", System.StringComparison.OrdinalIgnoreCase) >= 0 && IsGuardBreakingAttack(attacker) && CurrentHealth > 1)
            {
                int bonusCrack = Mathf.Max(12, Mathf.RoundToInt(MaxHealth * 0.06f));
                CurrentHealth = Mathf.Max(1, CurrentHealth - bonusCrack);
                RPC_MonsterSpeciesCallout("ARMOR CRACK!", new Color(1.0f, 0.78f, 0.28f, 1f));
            }
            else if (!IsBoss && !_goblinFledOnce && spName.IndexOf("Goblin", System.StringComparison.OrdinalIgnoreCase) >= 0 &&
                     CurrentHealth > 0 && CurrentHealth <= Mathf.RoundToInt(MaxHealth * 0.24f))
            {
                _goblinFledOnce = true;
                _goblinFleeUntil = Time.time + 1.85f;
                RPC_MonsterSpeciesCallout("FLEEING!", new Color(1.0f, 0.85f, 0.30f, 1f));
            }
            else if (!IsBoss && !_goblinRallied && spName.IndexOf("Goblin", System.StringComparison.OrdinalIgnoreCase) >= 0 &&
                     CurrentHealth > 0 && CurrentHealth <= Mathf.RoundToInt(MaxHealth * 0.55f))
            {
                _goblinRallied = true;
                RallyNearbyAlliesAuthority(attacker, 11.5f);
                RPC_MonsterSpeciesCallout("RALLY!", new Color(1.0f, 0.65f, 0.20f, 1f));
            }
        }

        // Boss Exposed Stagger Crit (+45% bonus damage while Poise-Broken!) & Elemental/Class Weakness Matrix (+20%)
        if (IsBoss && CurrentHealth > 1 && attacker != null)
        {
            int rawHit = Mathf.Max(1, hpBeforeThisHit - CurrentHealth);
            if (State == NpcState.Staggered)
            {
                int exposedBonus = Mathf.Max(10, Mathf.RoundToInt(rawHit * BossExposedStaggerBonusRatio));
                CurrentHealth = Mathf.Max(1, CurrentHealth - exposedBonus);
                RPC_WeaponClashSparkAndHitStop(transform.position + Vector3.up * 1.4f, true);
                RPC_MonsterSpeciesCallout($"EXPOSED +{exposedBonus}!", new Color(1.0f, 0.88f, 0.24f, 1f));
            }
            else
            {
                BossSkillKit kit = GetBossSkillKit();
                bool hitWeakness =
                    (kit == BossSkillKit.UnknownFrostVoid && attacker.IsMageCaster) ||
                    (kit == BossSkillKit.MinotaurWarbull && IsGuardBreakingAttack(attacker)) ||
                    (kit == BossSkillKit.DragonFlyInferno && attacker.IsMageCaster) ||
                    (kit == BossSkillKit.SoulEaterDragon && attacker.ComboStep >= 3) ||
                    (kit == BossSkillKit.LordOfDeathNecro && IsGuardBreakingAttack(attacker));
                if (hitWeakness)
                {
                    int weakBonus = Mathf.Max(6, Mathf.RoundToInt(rawHit * 0.20f));
                    CurrentHealth = Mathf.Max(1, CurrentHealth - weakBonus);
                    RPC_MonsterSpeciesCallout($"WEAKNESS +{weakBonus}!", new Color(0.42f, 0.96f, 1.0f, 1f));
                }
            }
        }

        // Boss Live Poise / Posture Gauge Damage -> Triggers 4.0s Stagger on Poise Break!
        if (IsBoss && BossPoiseMax > 0f && State != NpcState.Staggered)
        {
            float poiseDmg = IsGuardBreakingAttack(attacker) ? 28f : 10f;
            if (ApplyBossPoiseDamageAuthority(poiseDmg))
                return;
        }

        // Boss Phase 2 Enrage check (< 50% HP while alive)
        if (IsBoss && !IsEnragedNet && CurrentHealth > 0 &&
            CurrentHealth <= Mathf.RoundToInt(MaxHealth * bossEnrageHpFraction))
        {
            IsEnragedNet = true;
            _nextBossSlamAt = Mathf.Min(_nextBossSlamAt, Time.time + 4.5f);
            _nextBossCleaveAt = Mathf.Min(_nextBossCleaveAt, Time.time + 5.5f);
            _nextBossPhase2UltAt = Time.time + 2.4f;
            RPC_BossEnrageFeedback();
        }

        // Case 2: Hit while Stunned or Parried-Staggered -> always flinch, flash & micro-knockback
        if (IsStunnedNet || State == NpcState.Staggered)
        {
            ApplyMicroKnockbackAuthority(attacker, microKnockbackDistance * 0.75f);
            RPC_MonsterHitFeedback(flinch: true);
            return;
        }

        // Track consecutive hits for Anti-Stunlock Poise
        if (Time.time - _lastHitStamp > comboResetWindow)
            _consecutiveHits = 0;
        _lastHitStamp = Time.time;
        _consecutiveHits++;

        // Species-tuned Anti-Stunlock & Optional Low-HP Emergency Guard (ALL 7 species supported with distinct personalities!)
        int guardThreshold = Mathf.Max(1, hitsBeforeGuard);
        bool lowHpEmergencyGuard = allowLowHpEmergencyGuard &&
                                   _consecutiveHits >= 1 &&
                                   CurrentHealth > 0 &&
                                   CurrentHealth <= Mathf.RoundToInt(MaxHealth * 0.55f);
        if ((_consecutiveHits >= guardThreshold || lowHpEmergencyGuard) &&
            Time.time >= _nextGuardAllowedAt &&
            Time.time >= _hyperArmorUntil &&
            !_isBossSlamming)
        {
            _consecutiveHits = 0;
            CancelActiveMeleeSwing();
            if (attacker != null) FaceInstant(attacker.transform.position);
            EnterGuardAuthority(guardDuration);
            RPC_MonsterHitFeedback(flinch: false);
            return;
        }

        // Hyper Armor (mid-counter, Boss, or Brute Archetype) -> no flinch on single hits, just hit flash
        if (Time.time < _hyperArmorUntil || (animatorBridge != null && !animatorBridge.CanFlinch))
        {
            RPC_MonsterHitFeedback(flinch: false);
            return;
        }

        // Micro Knockback on Heavy / Combo 3 / Stealth Backstab hits for tactile impact feel!
        if (IsGuardBreakingAttack(attacker))
            ApplyMicroKnockbackAuthority(attacker, microKnockbackDistance);

        // Standard Hit_React flinch (cancel any unfinished normal melee swing so it never deals phantom damage while flinching!)
        CancelActiveMeleeSwing();
        _hitFlinchUntil = Time.time + hitFlinchPause;
        RPC_MonsterHitFeedback(flinch: true);
    }

    private static bool IsGuardBreakingAttack(PlayerCombat attacker)
    {
        if (attacker == null) return false;
        if (attacker.ComboStep >= 3) return true;
        PlayerAttackKind kind = attacker.CurrentAttackKind;
        return kind == PlayerAttackKind.HeavyCombo ||
               kind == PlayerAttackKind.RunHeavyAttack ||
               kind == PlayerAttackKind.JumpHeavyAttack ||
               kind == PlayerAttackKind.RunJumpHeavyAttack ||
               kind == PlayerAttackKind.StealthAssassination;
    }

    private void ApplyMicroKnockbackAuthority(PlayerCombat attacker, float distance)
    {
        if (!Object.HasStateAuthority || attacker == null || distance <= 0.01f) return;
        Vector3 pushDir = transform.position - attacker.transform.position;
        pushDir.y = 0f;
        if (pushDir.sqrMagnitude < 0.001f) pushDir = -transform.forward;
        pushDir.Normalize();

        Vector3 candidate = transform.position + pushDir * distance;
        ResolveObstaclePenetrationLocal(ref candidate);
        EnforceSafeZoneLocal(ref candidate);
        SnapToGround(ref candidate, searchUp: 2.5f, searchDown: 10.0f);
        transform.position = candidate;
    }

    private void HandleBaseOnDeath()
    {
        _deathStamp = Time.time;
        StopAllCombatRoutines();

        // สั่งเล่นท่าตายและปิด VFX ต่อสู้เป็นอันดับแรกสุด ก่อนระบบของดรอป/MVP เพื่อไม่ให้ Exception ใดๆ ขัดขวางแอนิเมชันตายของบอส!
        SetGuardVfxVisible(false);
        SetStunVfxVisible(false);
        SetParryGlintVisible(false);
        SetBruteRingVisible(false);
        if (IsBoss && GetBossSkillKit() == BossSkillKit.DragonFlyInferno)
            animatorBridge?.SetHoverAltitudeWorld(0f);
        animatorBridge?.SetDead(true);
        PlayClip(animatorBridge?.Config?.deathClip);

        // ลบ FindLikelyAttacker(12f) ทิ้ง เพื่อป้องกันคนยืนดูเฉยๆ (Bystander) ได้สิทธิ์ของดรอปหรือทองฟรี
        PlayerCombat killer = _lastKnownAttacker ?? ResolveCurrentTarget();

        try
        {
            // รวมตารางดาเมจของมอนตัวนี้เข้า Zone Ledger บนทุกเครื่อง (Host-Migration Safe: หาก Host หลุดกลางแคมป์ MasterClient คนใหม่จะยังมีข้อมูลครบ)
            MergeMonsterDamageIntoZoneLedgerOnce(killer);

            if (Object != null && Object.IsValid && Object.HasStateAuthority)
            {
                if (IsGuarding) ExitGuardAuthority();
                IsStunnedNet = false;
                IsEnragedNet = false;
                DespawnSummonedMinionsAuthority();
                RollAndSpawnConfiguredLoot();
                RecordAndCheckZoneClearOnAuthority(killer);
                if (IsBoss) BroadcastPostBossMvpSummaryAuthority(killer);
            }
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning($"[MonsterEnemyNPC] Exception in HandleBaseOnDeath rewards/authority block for {name}: {ex.Message}");
        }

        // Trigger Death Blood + Boss Defeat Cinematic Banner & Golden Dissolve Particles!
        if (CombatHud.IsWithinCombatVisualRange(transform.position, IsBoss))
        {
            float modelHeight = animatorBridge?.Config != null ? Mathf.Max(0.8f, animatorBridge.Config.targetWorldHeight) : 2.15f;
            float bloodScale = Mathf.Clamp(modelHeight / 2.15f, 0.55f, 1.55f);
            Vector3 bloodPos = new Vector3(transform.position.x, transform.position.y - GetGroundPivotHeight() + 0.05f, transform.position.z);
            MMOMonsterDeathBloodVFX.SpawnDeathBlood(bloodPos, bloodScale);

            if (IsBoss)
            {
                Color accent = GetBossSkillVfxColor();
                BossVfxFactory.SpawnBossDefeatDissolve(transform.position, accent, modelHeight);
                string bName = animatorBridge?.Config != null && !string.IsNullOrWhiteSpace(animatorBridge.Config.monsterName)
                    ? animatorBridge.Config.monsterName : gameObject.name;
                BossStatusEffectController.ShowCinematicBannerLocal(
                    GameLocalization.T("BOSS DEFEATED", "พิชิตบอสสำเร็จ!"),
                    bName, new Color(1.0f, 0.84f, 0.28f, 1f), 3.6f);
                if (PlayerFollowCamera.Active != null)
                    PlayerFollowCamera.Active.TriggerDirectionalShake(Vector3.up, 0.42f, 0.35f, 3.0f);
            }
        }

        // ARENA 2 GIMMICK — THE UNKNOWN TRIO SIBLING ENRAGE LINK! When one Unknown sibling dies, surviving siblings enter Brotherhood Fury!
        if (IsBoss && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            ClearActiveArenaGimmick();
            if (GetBossSkillKit() == BossSkillKit.UnknownFrostVoid)
                TriggerUnknownSiblingEnrageLinkAuthority();
        }

        // Slime Species Mechanic: Toxic Acid Pool on death!
        string deadSpecies = animatorBridge?.Config != null && !string.IsNullOrWhiteSpace(animatorBridge.Config.monsterName)
            ? animatorBridge.Config.monsterName : gameObject.name;
        if (!IsBoss && Object != null && Object.IsValid && Object.HasStateAuthority &&
            deadSpecies.IndexOf("Slime", System.StringComparison.OrdinalIgnoreCase) >= 0)
        {
            Vector3 poolPos = new Vector3(transform.position.x, transform.position.y - GetGroundPivotHeight() + 0.04f, transform.position.z);
            RPC_SlimeDeathAcidPool(poolPos, 2.8f, 3.5f);
            StartCoroutine(SlimeAcidPoolDamageAuthorityRoutine(poolPos, 2.8f, 3.5f));
        }

        // Bestiary & First-Clear Boss Bonus (+500G) ONLY if local player dealt damage or is in killer's party (fixes #10 non-party gold leak)
        if (CombatHud.IsWithinCombatVisualRange(transform.position, IsBoss))
        {
            PlayerRef localRef = Runner != null ? Runner.LocalPlayer : PlayerRef.None;
            PlayerRef killerRef = ResolveKillerPlayerRefStrict();
            bool localDealtDamage = localRef != PlayerRef.None && GetPlayerDamageShare(localRef) > 0f;
            bool inKillerParty = PartyManager.IsSelfOrPartyMember(killerRef, localRef);
            if (localDealtDamage || inKillerParty)
            {
                float clearDur = (_bossFightStartStamp > 0.1f) ? (Time.time - _bossFightStartStamp) : 0f;
                BossBestiaryTracker.NotifyLocalKill(deadSpecies, IsBoss, clearDur);
            }
        }

        MonsterSystemManager.NotifyMonsterKilled(this, killer);
    }

    /// <summary>
    /// รวมยอดดาเมจของมอนสเตอร์ที่เพิ่งตายเข้าตาราง Zone Ledger เพียงครั้งเดียวต่อเครื่อง (รองรับทั้ง Authority และ Remote Peer เพื่อกัน Host Migration)
    /// </summary>
    private void MergeMonsterDamageIntoZoneLedgerOnce(PlayerCombat fallbackKiller)
    {
        if (_zoneLedgerMerged) return;
        int sig = ZoneSignature;
        if (sig == 0) return;
        _zoneLedgerMerged = true;

        bool recordedAny = false;
        IReadOnlyDictionary<PlayerRef, float> dmgMap = DamageDealtMap;
        if (dmgMap != null && dmgMap.Count > 0)
        {
            foreach (var kv in dmgMap)
            {
                if (kv.Key != PlayerRef.None && kv.Value > 0f)
                {
                    MonsterSpawnZone.RecordZoneDamageFromAuthority(sig, kv.Key, kv.Value);
                    recordedAny = true;
                }
            }
        }

        // เฉพาะกรณีพิเศษที่ไม่มีบันทึกใน DamageDealtMap จริงๆ (เช่น สั่งฆ่าในการทดสอบ) และรู้ตัวผู้โจมตีชัดเจนเท่านั้น
        if (!recordedAny && fallbackKiller != null && fallbackKiller.IsSpawned)
        {
            PlayerRef killerRef = PlayerRef.None;
            if (fallbackKiller.Object != null && fallbackKiller.Object.IsValid && fallbackKiller.Object.StateAuthority != PlayerRef.None)
                killerRef = fallbackKiller.Object.StateAuthority;
            else if (Runner != null && Runner.IsRunning)
                killerRef = Runner.LocalPlayer;

            if (killerRef != PlayerRef.None)
                MonsterSpawnZone.RecordZoneDamageFromAuthority(sig, killerRef, Mathf.Max(1f, ScaledMaxHealth));
        }
    }

    /// <summary>
    /// On State Authority, merges this dying monster's <see cref="EnemyNPC.DamageDealtMap"/> into its
    /// <see cref="MonsterSpawnZone"/> damage ledger and, if this was the last living monster in the zone,
    /// broadcasts the compact contributor payload to all peers so their LootChest unlocks for real participants!
    /// </summary>
    private void RecordAndCheckZoneClearOnAuthority(PlayerCombat fallbackKiller)
    {
        int sig = ZoneSignature;
        if (sig == 0) return;

        MergeMonsterDamageIntoZoneLedgerOnce(fallbackKiller);

        // Check if any other monster in this same MonsterSpawnZone is still alive
        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            MonsterEnemyNPC other = EnemyNPC.All[i] as MonsterEnemyNPC;
            if (other == null || other == this || !other.IsSpawned || !other.IsAlive) continue;
            if (other.ZoneSignature == sig)
                return;
        }

        string payload = MonsterSpawnZone.BuildZoneContributorPayload(sig, IsBoss);
        SandboxWorldSpawner.SplitPayload64_32(payload, out var p1, out var p2);
        byte clearedDiffTier = (byte)Mathf.Clamp(Mathf.Max((int)BossDifficultyTierNet, IsHeroicNet ? 1 : 0), 0, 2);
        RPC_NotifyMonsterZoneCleared(sig, p1, p2, clearedDiffTier);
    }

    /// <summary>
    /// Rolls this monster's loose-coupled <see cref="MonsterAnimationConfig.lootDrops"/> table on State Authority,
    /// supporting IndependentPerItem / SinglePickTable modes, genuine "No Drop" rolls, Raycasted ground placement
    /// (never sinks under hills/terrain), and optional Gold drops.
    /// </summary>
    private void RollAndSpawnConfiguredLoot()
    {
        if (_lootDropped || Runner == null || !Runner.IsRunning) return;
        _lootDropped = true;

        MonsterAnimationConfig cfg = animatorBridge != null ? animatorBridge.Config : null;
        if (cfg == null) return;

        MonsterSystemManager mgr = MonsterSystemManager.Active;
        float dropRateMult = mgr != null ? Mathf.Max(0f, mgr.globalDropRateMultiplier) : 1.0f;

        // 1. แจก Gold รายตัวจากมอนสเตอร์ผ่าน Targeted RPC ให้ผู้เล่นที่มีส่วนร่วมทำดาเมจจริงทุกคน (แก้บั๊ก Remote Client ไม่ได้รับทองใน Shared Mode)
        if (cfg.goldDropChancePercent > 0f && dropRateMult > 0f)
        {
            float effectiveGoldChance = Mathf.Clamp(cfg.goldDropChancePercent * dropRateMult, 0f, 100f);
            if (Random.value * 100f < effectiveGoldChance)
            {
                int minG = Mathf.Min(cfg.minGold, cfg.maxGold);
                int maxG = Mathf.Max(cfg.minGold, cfg.maxGold);
                int baseGoldAmount = Random.Range(minG, maxG + 1);
                if (baseGoldAmount > 0)
                {
                    PlayerRef fallbackKillerRef = ResolveKillerPlayerRefStrict();
                    LootDropSystem.AnalyzeDamageContribution(
                        DamageDealtMap,
                        fallbackKillerRef,
                        IsBoss,
                        out float totalDmg,
                        out _,
                        out List<PlayerRef> eligiblePlayers);

                    string cleanSource = string.IsNullOrWhiteSpace(cfg.monsterName) ? name : cfg.monsterName;
                    if (cleanSource.Length > 28) cleanSource = cleanSource.Substring(0, 28);

                    for (int pIdx = 0; pIdx < eligiblePlayers.Count; pIdx++)
                    {
                        PlayerRef targetRef = eligiblePlayers[pIdx];
                        if (targetRef == PlayerRef.None) continue;

                        float dealt = (DamageDealtMap != null && DamageDealtMap.TryGetValue(targetRef, out float d)) ? d : totalDmg;
                        float share = totalDmg > 0f ? Mathf.Clamp01(dealt / totalDmg) : 1f;
                        // ผู้ร่วมตีทุกคนที่ผ่านเกณฑ์ได้รับ Gold อย่างน้อย 65% ถึง 100% ตามสัดส่วนดาเมจ (Solo = 100%)
                        int bTier = IsBoss ? Mathf.Max(BossDifficultyTierNet, IsHeroicNet ? 1 : 0) : 0;
                        float goldBonusMult = (!IsBoss && IsChampionNet) ? 3.0f : (bTier >= 2 ? 2.20f : (bTier == 1 ? 1.5f : 1.0f));
                        int award = Mathf.Max(1, Mathf.RoundToInt(baseGoldAmount * goldBonusMult * Mathf.Lerp(0.65f, 1.0f, share)));
                        RPC_GrantMonsterGold(targetRef, award, cleanSource, fallbackKillerRef, IsBoss);
                        if (verboseLogs) Debug.Log($"[MonsterEnemyNPC] {name} sent Targeted Gold RPC ({award}G) to {targetRef} (share={share * 100f:0}%).");
                    }
                }
            }
        }

        // 2. Item Loot Table (ItemData chosen in Config_<Monster>.asset)
        int dropTier = IsBoss ? Mathf.Max(BossDifficultyTierNet, IsHeroicNet ? 1 : 0) : 0;
        if (!IsBoss && IsChampionNet) dropRateMult *= 2.0f;
        else if (dropTier >= 2) dropRateMult *= 2.0f;
        else if (dropTier == 1) dropRateMult *= 1.5f;
        if (cfg.lootDrops == null || cfg.lootDrops.Count == 0 || dropRateMult <= 0f)
            return;

        // Fair Co-op Personal Loot for Bosses: EVERY eligible contributor rolls their OWN personal Boss Signature Drops!
        if (IsBoss)
        {
            LootDropSystem.AnalyzeDamageContribution(
                DamageDealtMap, ResolveKillerPlayerRefStrict(), IsBoss,
                out _, out _, out List<PlayerRef> eligibleLooters);
            if (eligibleLooters.Count == 0 && _lastKnownAttacker != null && _lastKnownAttacker.Object != null)
            {
                PlayerRef pr = _lastKnownAttacker.Object.InputAuthority;
                if (pr == PlayerRef.None) pr = _lastKnownAttacker.Object.StateAuthority;
                if (pr != PlayerRef.None) eligibleLooters.Add(pr);
            }

            string cleanSrc = string.IsNullOrWhiteSpace(cfg.monsterName) ? name : cfg.monsterName;
            if (cleanSrc.Length > 28) cleanSrc = cleanSrc.Substring(0, 28);
            int maxCap = cfg.maxDropsPerKill > 0 ? cfg.maxDropsPerKill : int.MaxValue;

            for (int pIdx = 0; pIdx < eligibleLooters.Count; pIdx++)
            {
                PlayerRef looter = eligibleLooters[pIdx];
                if (looter == PlayerRef.None) continue;
                int droppedForPlayer = 0;

                for (int i = 0; i < cfg.lootDrops.Count && droppedForPlayer < maxCap; i++)
                {
                    MonsterLootDropEntry entry = cfg.lootDrops[i];
                    if (entry == null || entry.item == null || string.IsNullOrEmpty(entry.item.itemId) || entry.dropRatePercent <= 0f) continue;
                    float rate = Mathf.Clamp(entry.dropRatePercent * dropRateMult, 0f, 100f);
                    if (Random.value * 100f < rate)
                    {
                        int qty = Random.Range(Mathf.Max(1, entry.minAmount), Mathf.Max(1, entry.maxAmount) + 1);
                        float ang = (droppedForPlayer * 2.1f) + Random.Range(0f, 1.0f);
                        float rad = 1.0f + droppedForPlayer * 0.45f;
                        Vector3 dropPt = ResolveLootGroundPoint(new Vector3(transform.position.x + Mathf.Cos(ang) * rad, transform.position.y, transform.position.z + Mathf.Sin(ang) * rad));
                        RPC_GrantPersonalBossLoot(looter, dropPt, entry.item.itemId, qty, cleanSrc);
                        droppedForPlayer++;
                    }
                }
            }
            return;
        }

        WorldItem worldItemPrefab = (mgr != null && mgr.sharedWorldItemPrefab != null)
            ? mgr.sharedWorldItemPrefab
            : BaseLootPrefabField?.GetValue(this) as WorldItem;

        if (worldItemPrefab == null)
        {
            if (verboseLogs) Debug.LogWarning($"[MonsterEnemyNPC] {name} has loot configured but no WorldItem prefab assigned.");
            return;
        }

        int spawnedCount = 0;

        if (cfg.lootRollMode == MonsterLootRollMode.SinglePickTable)
        {
            float roll = Random.Range(0f, 100f);
            float cursor = 0f;
            for (int i = 0; i < cfg.lootDrops.Count; i++)
            {
                MonsterLootDropEntry entry = cfg.lootDrops[i];
                if (entry == null || entry.item == null || entry.dropRatePercent <= 0f) continue;
                if (!LootDropSystem.IsItemTierAllowedForDrop(isBoss: false, entry.item.tier)) continue;

                float effectiveRate = Mathf.Max(0f, entry.dropRatePercent * dropRateMult);
                cursor += effectiveRate;
                if (roll < cursor)
                {
                    SpawnSingleLootDrop(worldItemPrefab, entry, spawnedCount);
                    spawnedCount++;
                    break;
                }
            }
        }
        else
        {
            int maxCap = cfg.maxDropsPerKill > 0 ? cfg.maxDropsPerKill : int.MaxValue;
            for (int i = 0; i < cfg.lootDrops.Count; i++)
            {
                if (spawnedCount >= maxCap) break;
                MonsterLootDropEntry entry = cfg.lootDrops[i];
                if (entry == null || entry.item == null || entry.dropRatePercent <= 0f) continue;
                if (!LootDropSystem.IsItemTierAllowedForDrop(isBoss: false, entry.item.tier)) continue;

                float effectiveRate = Mathf.Clamp(entry.dropRatePercent * dropRateMult, 0f, 100f);
                if (Random.value * 100f < effectiveRate)
                {
                    SpawnSingleLootDrop(worldItemPrefab, entry, spawnedCount);
                    spawnedCount++;
                }
            }
        }

        if (verboseLogs)
            Debug.Log($"[MonsterEnemyNPC] {name} loot roll finished -> {spawnedCount} item(s) dropped.");
    }

    private void SpawnSingleLootDrop(WorldItem worldItemPrefab, MonsterLootDropEntry entry, int dropIndex)
    {
        int minQty = Mathf.Max(1, Mathf.Min(entry.minAmount, entry.maxAmount));
        int maxQty = Mathf.Max(minQty, Mathf.Max(entry.minAmount, entry.maxAmount));
        int qty = Random.Range(minQty, maxQty + 1);

        // Gentle radial scatter so multiple drops never stack directly on top of each other
        float angle = (dropIndex * 2.1f) + Random.Range(0f, 1.2f);
        float radius = 0.65f + (dropIndex * 0.22f) + Random.Range(0f, 0.35f);
        Vector3 candidate = new Vector3(
            transform.position.x + Mathf.Cos(angle) * radius,
            transform.position.y,
            transform.position.z + Mathf.Sin(angle) * radius);

        Vector3 dropPos = ResolveLootGroundPoint(candidate);
        // ดรอปเสริมจากมอนธรรมดา (ยา/วัตถุดิบ) เปิดให้เพื่อนที่ช่วยกันตีในแคมป์เก็บได้ทุกคน (PlayerRef.None)
        // ป้องกันกรณีเกิดกล่องลอยที่เก็บไม่ได้/ไม่มีป้าย UI ในห้อง Co-op 3-4 คน (ส่วนหีบและบอสยังคง Personal Loot แยกทุกคน)
        WorldItem.Spawn(Runner, worldItemPrefab, dropPos, entry.item, qty, allowedLooter: PlayerRef.None);
    }

    private PlayerRef ResolveKillerPlayerRefStrict()
    {
        PlayerCombat killer = _lastKnownAttacker ?? ResolveCurrentTarget();
        if (killer != null && killer.IsSpawned && killer.Object != null && killer.Object.IsValid)
            return killer.Object.StateAuthority != PlayerRef.None ? killer.Object.StateAuthority : killer.Object.InputAuthority;
        return PlayerRef.None;
    }

    private PlayerRef ResolveTopDpsPlayerRefStrict()
    {
        PlayerRef fallback = ResolveKillerPlayerRefStrict();
        LootDropSystem.AnalyzeDamageContribution(DamageDealtMap, fallback, IsBoss, out _, out PlayerRef topDps, out _);
        return topDps != PlayerRef.None ? topDps : fallback;
    }

    private Vector3 ResolveLootGroundPoint(Vector3 candidate)
    {
        float footY = SandboxWorldSpawner.SampleGroundY(candidate, transform.position.y - GetGroundPivotHeight());
        return new Vector3(candidate.x, footY + 0.45f, candidate.z);
    }

    private void EnterGuardAuthority(float duration)
    {
        if (!Object.HasStateAuthority || !IsAlive || IsGuarding) return;
        CancelActiveMeleeSwing();
        _monsterBaseDefense = GetCanonicalBaseDefense();
        // High flat Guard defense absorbs the blocked blow (1 scratch dmg) so low-level monsters never die through an active Guard Shield!
        int scaledGuardDef = Mathf.Max(guardBonusDefense, 999, Mathf.RoundToInt(AttackDamage * 4.0f));
        Defense = _monsterBaseDefense + scaledGuardDef;
        IsGuarding = true;
        _guardUntil = Time.time + duration;
        _nextGuardAllowedAt = Time.time + duration + guardCooldown;
        _hyperArmorUntil = Time.time + duration;
        animatorBridge?.SetGuarding(true);
        RPC_MonsterGuardFeedback((byte)MonsterGuardFeedback.GuardRaised);
    }

    private void ExitGuardAuthority()
    {
        if (!Object.HasStateAuthority) return;
        if (IsGuarding)
        {
            IsGuarding = false;
            // Always restore canonical Defense so Host Migration mid-Guard never resets Defense to 0!
            Defense = GetCanonicalBaseDefense();
            animatorBridge?.SetGuarding(false);
        }
    }

    private Vector3 GetOverheadPopupPosition()
    {
        float modelHeight = animatorBridge?.Config != null ? Mathf.Max(0.8f, animatorBridge.Config.targetWorldHeight) : 2.15f;
        float footY = transform.position.y - GetGroundPivotHeight();
        return new Vector3(transform.position.x, footY + modelHeight + 0.35f, transform.position.z);
    }
}
