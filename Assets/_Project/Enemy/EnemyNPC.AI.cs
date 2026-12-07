using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;

/// <summary>
/// Partial class of EnemyNPC: stealth assassination check, vision cone, AI state loop and target resolution. Pure cut-and-move preserving GUID 100%.
/// </summary>
public partial class EnemyNPC
{
    // ------------------------------------------------------------------ ระบบตรวจสอบการลอบสังหาร (Stealth Assassination & Vision Cone)

    /// <summary>
    /// ตรวจสอบว่าผู้เล่นอยู่ในมุมมองสายตา (Vision Cone) หรือระยะได้ยินเสียงของมอนสเตอร์หรือไม่
    /// </summary>
    public bool CanDetectPlayer(PlayerCombat player)
    {
        if (player == null || !player.IsSpawned || player.IsDead) return false;
        if (SafeZone.IsPlayerInAnySafeZone(player)) return false;

        Vector3 toPlayer = player.transform.position - transform.position;
        toPlayer.y = 0f;
        float dist = toPlayer.magnitude;
        if (dist > aggroRadius) return false;

        // บอสมีประสาทสัมผัสรอบทิศทางในลานประลอง
        if (IsBoss) return true;

        // หากเข้าใกล้ด้านหลังเกินระยะได้ยินเสียงฝีเท้า (1.15m) มอนสเตอร์จะรู้ตัวทันที
        if (dist <= backHearingRadius) return true;

        // ตรวจสอบมุมมองสายตาด้านหน้า (Vision Cone 110 องศา)
        Vector3 dirToPlayer = toPlayer / Mathf.Max(0.0001f, dist);
        float angle = Vector3.Angle(transform.forward, dirToPlayer);
        return angle <= (visionConeAngle * 0.5f);
    }

    /// <summary>
    /// ตรวจสอบว่าผู้เล่นสามารถใช้ท่าลอบสังหารจากด้านหลัง (Stealth Assassination Strike) ใส่มอนสเตอร์ตัวนี้ได้หรือไม่
    /// เงื่อนไข: มอนสเตอร์ยังมีชีวิต, ไม่ใช่บอส, ยังไม่รู้ตัว (Idle หรือ Patrol), และผู้เล่นอยู่ด้านหลังในระยะลอบสังหาร
    /// </summary>
    public bool CanBeAssassinatedBy(Transform attackerTransform)
    {
        if (attackerTransform == null || !IsAlive || IsBoss || IsAlerted) return false;
        if (State == NpcState.Returning || State == NpcState.Dead) return false;

        Vector3 toAttacker = attackerTransform.position - transform.position;
        toAttacker.y = 0f;
        float dist = toAttacker.magnitude;
        if (dist > stealthAssassinateRange || dist < 0.1f) return false;

        // ผู้เล่นต้องอยู่ด้านหลังมอนสเตอร์ (Dot Product กับทิศด้านหน้าของมอนสเตอร์น้อยกว่า 0.05)
        Vector3 dirToAttacker = toAttacker / dist;
        float dot = Vector3.Dot(transform.forward, dirToAttacker);
        return dot <= 0.05f;
    }

    // ------------------------------------------------------------------ ระบบ AI หลัก (State Authority)

    public override void FixedUpdateNetwork()
    {
        if (!IsSpawned || !Object.HasStateAuthority) return;

        // มอนสเตอร์ทั่วไปในค่ายที่ไม่มีผู้เล่นอยู่ในรัศมี 65m ให้พัก AI & NavMesh (เช็กซ้ำ 2 Hz)
        if (CheckShouldHibernate())
        {
            StopNavAgent();
            return;
        }

        float dt = Runner.DeltaTime;

        // อัปเดตระบบผู้ร่วมสู้บอส คูลดาวน์ 10 วินาที และฟื้นฟูเลือดทีละ 25% ทุก 3 วินาที
        if (IsBoss && State != NpcState.Dead)
        {
            TickBossCombatAndRegen(dt);
        }
        switch (State)
        {
            case NpcState.Idle:
                StopNavAgent();
                TickIdle(dt);
                break;
            case NpcState.Patrol:
                TickPatrol(dt);
                break;
            case NpcState.Chasing:
                TickChasing(dt);
                break;
            case NpcState.Attacking:
                StopNavAgent();
                TickAttacking(dt);
                break;
            case NpcState.Returning:
                TickReturning(dt);
                break;
            case NpcState.Staggered:
                StopNavAgent();
                TickStaggered(dt);
                break;
            case NpcState.Dead:
                StopNavAgent();
                TickDead();
                return;
        }

        if (IsSpawned && Object != null && Object.IsValid && State != NpcState.Dead && !IsUsingNavMesh)
        {
            Vector3 pos = transform.position;
            if (ResolveObstaclePenetration(ref pos))
                transform.position = pos;
        }
    }

    /// <summary>
    /// ประมวลผลช่วงเวลาที่มอนสเตอร์/บอสติดสถานะชะงักจากการถูกผู้เล่น Perfect Parry
    /// </summary>
    private void TickStaggered(float dt)
    {
        if (Time.time < _staggerEndTime) return;

        PlayerCombat target = ResolveTarget();
        if (target != null && !target.IsDead && !SafeZone.IsPlayerInAnySafeZone(target))
        {
            ChangeState(NpcState.Chasing, "recovered from parry stagger");
        }
        else
        {
            _stateTimer = 0.4f;
            ChangeState(NpcState.Idle, "recovered from parry stagger");
        }
    }

    private void TickIdle(float dt)
    {
        if (TryAcquireNearestPlayer()) return;

        float activePatrolRadius = PatrolRadius;
        _stateTimer -= dt;
        if (_stateTimer <= 0f && activePatrolRadius > 0.5f)
        {
            if (TryPickPatrolWaypoint(out Vector3 waypoint))
            {
                _patrolPoint = waypoint;
                _hasPatrolPoint = true;
                _patrolMoveElapsed = 0f;
                ChangeState(NpcState.Patrol, "personal zone patrol");
            }
            else
            {
                _stateTimer = 0.75f;
            }
        }
    }

    /// <summary>
    /// สุ่มหาจุดเดินลาดตระเวนภายในโซนส่วนตัว (HomePosition + PersonalPatrolRadius) ของมอนสเตอร์ตัวนี้เท่านั้น
    /// พร้อมตรวจไม่ให้ล้ำเข้าไปใน Safe Zone หรือทับซ้อนกับโซนส่วนตัวของมอนสเตอร์ตัวอื่น เพื่อป้องกันการเดินกระจุกตัว
    /// </summary>
    private bool TryPickPatrolWaypoint(out Vector3 waypoint)
    {
        float activeRadius = Mathf.Max(1.2f, PatrolRadius);
        for (int attempt = 0; attempt < 10; attempt++)
        {
            float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            float dist = UnityEngine.Random.Range(activeRadius * 0.35f, activeRadius);
            Vector3 candidate = HomePosition + new Vector3(Mathf.Cos(angle) * dist, 0f, Mathf.Sin(angle) * dist);
            candidate.y = transform.position.y;

            if (SafeZone.IsPointInAnySafeZone(candidate, 1.0f)) continue;
            if (PlanarDistance(transform.position, candidate) < 1.1f) continue;

            // ตรวจสอบไม่ให้จุดเดินล้ำเข้าเขตโซนส่วนตัวของมอนสเตอร์ตัวอื่น
            bool overlapsOtherZone = false;
            for (int i = 0; i < All.Count; i++)
            {
                EnemyNPC other = All[i];
                if (other == null || other == this || !other.IsSpawned || !other.IsAlive || other.IsBoss) continue;
                float minClearance = other.PatrolRadius + 0.5f;
                if (PlanarDistance(candidate, other.HomePosition) < minClearance)
                {
                    overlapsOtherZone = true;
                    break;
                }
            }
            if (overlapsOtherZone) continue;

            waypoint = candidate;
            return true;
        }
        waypoint = HomePosition;
        return false;
    }

    private void TickPatrol(float dt)
    {
        if (TryAcquireNearestPlayer()) return;

        if (!_hasPatrolPoint)
        {
            _stateTimer = UnityEngine.Random.Range(idleWaitRange.x, idleWaitRange.y);
            ChangeState(NpcState.Idle, "no patrol point");
            return;
        }

        // หากมอนสเตอร์หลุดออกนอกรัศมีโซนส่วนตัวของตัวเอง ให้เบี่ยงเป้าหมายกลับเข้าจุด HomePosition ทันที
        float activeRadius = PatrolRadius;
        if (PlanarDistance(transform.position, HomePosition) > activeRadius + 1.0f)
        {
            _patrolPoint = HomePosition;
        }

        _patrolMoveElapsed += dt;
        float remaining = MoveTowards(_patrolPoint, patrolSpeed, dt);
        // หากเดินถึงจุดหมาย หรือใช้เวลาเดินนานเกิน 4.5 วินาที ให้เปลี่ยนจุดลาดตระเวนใหม่เพื่อไม่ให้ติดกำแพง
        if (remaining <= 0.4f || _patrolMoveElapsed >= 4.5f)
        {
            _hasPatrolPoint = false;
            _stateTimer = UnityEngine.Random.Range(idleWaitRange.x, idleWaitRange.y);
            ChangeState(NpcState.Idle, "reached personal patrol waypoint");
        }
    }

    private void TickChasing(float dt)
    {
        PlayerCombat target = ResolveTarget();
        bool targetInvalid = target == null || target.IsDead || SafeZone.IsPlayerInAnySafeZone(target);
        if (targetInvalid)
        {
            // สำหรับบอส: หากเป้าหมายหลักตายหรือเข้า Safe Zone แต่ยังมีผู้ร่วมตีบอสคนอื่นรอดชีวิต ให้สลับเป้าหมายทันทีโดยไม่รีเซ็ตเลือด!
            if (IsBoss && TrySwitchBossToNextLivingParticipant(out PlayerCombat nextParticipant))
            {
                if (nextParticipant == null) return;
                target = nextParticipant;
            }
            else
            {
                BeginReturn(target == null ? "target lost" : (target.IsDead ? "target died" : "target entered Comfort Safe Zone"));
                return;
            }
        }

        if (PlanarDistance(transform.position, HomePosition) > leashRadius)
        {
            if (IsBoss && TrySwitchBossToNextLivingParticipant(out PlayerCombat altTarget) && altTarget != null &&
                PlanarDistance(altTarget.transform.position, HomePosition) <= leashRadius)
            {
                target = altTarget;
            }
            else
            {
                BeginReturn("leash radius exceeded");
                return;
            }
        }

        float dist = PlanarDistance(transform.position, target.transform.position);

        if (IsBoss && !_isTelegraphing && Time.time >= _nextAttackTime && dist > AttackRange * 1.1f && dist <= 13.5f)
        {
            StartBossPatternAttack(target, BossAttackPattern.DarkVolleyAndCharge);
            return;
        }
        if (!IsBoss && IsRangedCasterMob && !_isTelegraphing && Time.time >= _nextAttackTime && dist >= 2.8f && dist <= 9.5f && HasClearMeleeLine(target.transform.position))
        {
            StartRangedCasterAttack(target);
            return;
        }

        if (dist <= AttackRange && HasClearMeleeLine(target.transform.position))
        {
            ChangeState(NpcState.Attacking, $"in range ({dist:0.0}m)");
            return;
        }
        MoveTowards(target.transform.position, chaseSpeed, dt);
    }

    private void TickAttacking(float dt)
    {
        PlayerCombat target = ResolveTarget();
        bool targetInvalid = target == null || target.IsDead || SafeZone.IsPlayerInAnySafeZone(target);
        if (targetInvalid)
        {
            // สำหรับบอส: สลับเป้าหมายไปยังผู้ร่วมสู้ที่ยังมีชีวิตอยู่แทนการยกเลิกไฟต์และรีเซ็ตเลือด
            if (IsBoss && TrySwitchBossToNextLivingParticipant(out PlayerCombat nextParticipant))
            {
                if (nextParticipant == null) return;
                target = nextParticipant;
            }
            else
            {
                BeginReturn(target == null ? "target lost" : (target.IsDead ? "target died" : "target entered Comfort Safe Zone"));
                return;
            }
        }

        if (_isTelegraphing)
        {
            FaceTowards(target.transform.position, dt);
            return;
        }

        float dist = PlanarDistance(transform.position, target.transform.position);
        if (IsBoss && Time.time >= _nextAttackTime && dist > AttackRange * 1.3f && dist <= 13.5f)
        {
            StartBossPatternAttack(target, BossAttackPattern.DarkVolleyAndCharge);
            return;
        }
        if (!IsBoss && IsRangedCasterMob && Time.time >= _nextAttackTime && dist >= 2.8f && dist <= 9.5f && HasClearMeleeLine(target.transform.position))
        {
            StartRangedCasterAttack(target);
            return;
        }

        if (dist > AttackRange * 1.25f || !HasClearMeleeLine(target.transform.position))
        {
            ChangeState(NpcState.Chasing, $"target moved to {dist:0.0}m");
            return;
        }

        FaceTowards(target.transform.position, dt);

        if (Time.time < _nextAttackTime) return;

        if (IsBoss)
        {
            BossAttackPattern nextPattern = (_bossPatternCycle % 3) switch
            {
                0 => BossAttackPattern.HeavyCleave,
                1 => BossAttackPattern.ShockwaveSpinAoE,
                _ => BossAttackPattern.DarkVolleyAndCharge
            };
            _bossPatternCycle++;
            StartBossPatternAttack(target, nextPattern);
            return;
        }

        // มอนสเตอร์ปกติ: แสดงแสงวาบเตือน (Parry Flash Telegraph 0.36s) ก่อนฟาดจริง (แยกอยู่ที่ EnemyNPC.Telegraph.cs)
        StartNormalMobTelegraphAttack(target);
    }

    public void TriggerBossPatternForTest(BossAttackPattern pattern, PlayerCombat target)
    {
        if (!IsSpawned || !Object.HasStateAuthority || target == null) return;
        StartBossPatternAttack(target, pattern, fastTestTelegraph: true);
    }

    private void StartBossPatternAttack(PlayerCombat target, BossAttackPattern pattern, bool fastTestTelegraph = false)
    {
        if (_bossAttackRoutine != null) StopCoroutine(_bossAttackRoutine);
        _bossAttackRoutine = StartCoroutine(ExecuteBossPatternRoutine(target, pattern, fastTestTelegraph));
    }

    private IEnumerator ExecuteBossPatternRoutine(PlayerCombat target, BossAttackPattern pattern, bool fastTestTelegraph)
    {
        CheckBossPhase2Transition();
        bool phase2 = IsBossPhase2;
        _isTelegraphing = true;
        LastBossPattern = pattern;
        _usedPatterns.Add(pattern);
        BossAttackExecutions++;

        Vector3 origin = transform.position;
        Vector3 aimDir = target != null ? (target.transform.position - origin) : transform.forward;
        aimDir.y = 0f;
        if (aimDir.sqrMagnitude < 0.001f) aimDir = transform.forward;
        else aimDir.Normalize();

        float baseWindup = pattern == BossAttackPattern.ShockwaveSpinAoE ? 0.85f : 0.60f;
        float windup = fastTestTelegraph ? 0.12f : (phase2 ? baseWindup * 0.85f : baseWindup);
        float cdScale = phase2 ? 0.82f : 1.0f;
        _nextAttackTime = Time.time + windup + AttackCooldown * cdScale;

        RPC_BossTelegraph((byte)pattern, origin, aimDir, windup);
        yield return new WaitForSeconds(windup);

        _isTelegraphing = false;
        _bossAttackRoutine = null;

        if (!IsAlive || !IsSpawned || !Object.HasStateAuthority) yield break;

        if (pattern == BossAttackPattern.HeavyCleave)
        {
            int cleaveDmg = Mathf.RoundToInt(AttackDamage * (phase2 ? 1.65f : 1.5f));
            if (target != null && target.IsSpawned && !target.IsDead && !SafeZone.IsPlayerInAnySafeZone(target))
            {
                Vector3 toCleave = target.transform.position - transform.position;
                toCleave.y = 0f;
                float d = toCleave.magnitude;
                bool inFrontCone = d <= 1.25f || Vector3.Angle(transform.forward, toCleave) <= 75f;
                if (inFrontCone && d <= AttackRange + (phase2 ? 2.8f : 2.4f))
                {
                    target.RPC_ReceiveNpcDamage(Object.Id, cleaveDmg);
                }
            }
        }
        else if (pattern == BossAttackPattern.ShockwaveSpinAoE)
        {
            int aoeDmg = Mathf.RoundToInt(AttackDamage * (phase2 ? 1.50f : 1.35f));
            float shockwaveRadius = phase2 ? 7.4f : 6.2f;
            RPC_PlayBossShockwaveRelease(transform.position, shockwaveRadius);

            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                var p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                if (PlanarDistance(transform.position, p.transform.position) <= shockwaveRadius)
                {
                    p.RPC_ReceiveNpcDamage(Object.Id, aoeDmg);
                }
            }
        }
        else if (pattern == BossAttackPattern.DarkVolleyAndCharge)
        {
            if (target != null && target.IsSpawned && !target.IsDead && !SafeZone.IsPlayerInAnySafeZone(target))
            {
                Vector3 toTarget = target.transform.position - transform.position;
                toTarget.y = 0f;
                float dist = toTarget.magnitude;
                if (dist > 2.2f)
                {
                    Vector3 lungeDir = toTarget / dist;
                    float lungeStep = Mathf.Min(3.4f, dist - 1.8f);
                    Vector3 lungedPos = transform.position + lungeDir * lungeStep;
                    ResolveObstaclePenetration(ref lungedPos);
                    EnforceSafeZoneExclusion(ref lungedPos);
                    lungedPos.y = transform.position.y;
                    transform.position = lungedPos;
                    FaceDirection(lungeDir, 1f);
                }
            }

            Vector3 currentAim = target != null ? (target.transform.position - transform.position) : aimDir;
            currentAim.y = 0f;
            if (currentAim.sqrMagnitude < 0.001f) currentAim = transform.forward;
            else currentAim.Normalize();

            int projDmg = Mathf.RoundToInt(AttackDamage * (phase2 ? 1.10f : 0.95f));
            RPC_SpawnBossVolley(transform.position + Vector3.up * 1.3f, currentAim, projDmg);
        }
    }

    private void TickReturning(float dt)
    {
        // สำหรับบอส: หากระหว่างเดินกลับมีผู้ร่วมสู้ที่ยังมีชีวิตอยู่ในลานบอส ให้สลับกลับไปสู้ต่อทันทีโดยไม่รีเซ็ตเลือด
        if (IsBoss && CountActiveBossParticipants() > 0 && TrySwitchBossToNextLivingParticipant(out PlayerCombat activeFighter))
        {
            if (activeFighter != null)
            {
                ChangeState(NpcState.Chasing, "active boss participant detected during return");
                return;
            }
        }

        if (MoveTowards(HomePosition, returnSpeed, dt) <= 0.35f)
        {
            TargetId = default;
            _stateTimer = UnityEngine.Random.Range(idleWaitRange.x, idleWaitRange.y);

            if (IsBoss)
            {
                // สำหรับบอส: ห้ามเด้งเลือดเต็ม 100% ทันทีและห้ามล้างผู้ร่วมสู้!
                // ปล่อยให้ TickBossCombatAndRegen รอคูลดาวน์ 10 วินาที แล้วค่อยๆ ฟื้นเลือดทีละ 25% ทุก 3 วินาที
            }
            else
            {
                CurrentHealth = MaxHealth;
                _damageDealtMap.Clear();
            }

            ChangeState(NpcState.Idle, IsBoss ? "arrived home, awaiting 10s cooldown before gradual regen" : "arrived home, health & aggro reset");
        }
    }

    private void TickDead()
    {
        if (Time.time - _deathTime >= despawnDelayAfterDeath)
        {
            Runner.Despawn(Object);
        }
    }

    /// <summary>
    /// ค้นหาผู้เล่นที่อยู่ในระยะสายตา (Vision Cone) เพื่อเริ่มไล่ล่า (หากผู้เล่นย่องมาด้านหลังนอก Vision Cone จะยังไม่ถูกพบ)
    /// </summary>
    private bool TryAcquireNearestPlayer()
    {
        PlayerCombat best = null;
        float bestDist = aggroRadius;
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var p = PlayerCombat.All[i];
            if (!CanDetectPlayer(p)) continue;

            float d = PlanarDistance(transform.position, p.transform.position);
            if (d <= bestDist) { bestDist = d; best = p; }
        }
        if (best == null) return false;

        SetTarget(best);
        ChangeState(NpcState.Chasing, "player spotted in vision cone");
        BroadcastCampAggro(best);
        return true;
    }

    /// <summary>
    /// ส่งสัญญาณเรียกเพื่อนร่วมแคมป์เฉพาะตัวที่อยู่ใกล้ในระยะ campAllyAlertRadius (ป้องกันมอนสเตอร์ที่อยู่ห่างกันคนละโซนส่วนตัววิ่งกรูมารวมกัน)
    /// </summary>
    private void BroadcastCampAggro(PlayerCombat target)
    {
        if (target == null || !target.IsSpawned || CampId <= 0 || IsBoss || SafeZone.IsPlayerInAnySafeZone(target)) return;

        for (int i = 0; i < All.Count; i++)
        {
            EnemyNPC ally = All[i];
            if (ally == null || !ally.IsSpawned || !ally.IsAlive || ally == this || ally.CampId != CampId) continue;
            if (PlanarDistance(transform.position, ally.transform.position) > campAllyAlertRadius) continue;
            ally.RPC_JoinCampAggro(target.Object.Id);
        }
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RPC_JoinCampAggro(NetworkId targetId, RpcInfo info = default)
    {
        if (!IsSpawned || !Object.HasStateAuthority || !IsAlive || CampId <= 0) return;
        if (State == NpcState.Returning || State == NpcState.Dead) return;

        PlayerCombat target = FindPlayerByNetworkId(targetId);
        if (target == null || target.IsDead || SafeZone.IsPlayerInAnySafeZone(target)) return;

        // ตรวจสอบระยะห่างของเป้าหมายเทียบกับอาณาเขตแคมป์ (ป้องกันการยิง RPC_JoinCampAggro ปลอมจากระยะไกลทั่วแมป)
        float maxAggroPullDist = Mathf.Max(campAllyAlertRadius, leashRadius) + aggroRadius;
        if (PlanarDistance(HomePosition, target.transform.position) > maxAggroPullDist)
            return;

        SetTarget(target);
        if (State == NpcState.Idle || State == NpcState.Patrol)
            ChangeState(NpcState.Chasing, "camp ally aggro");
    }

    private void BeginReturn(string reason)
    {
        TargetId = default;
        if (_bossAttackRoutine != null) { StopCoroutine(_bossAttackRoutine); _bossAttackRoutine = null; }
        _isTelegraphing = false;
        ChangeState(NpcState.Returning, reason);
    }

    private void SetTarget(PlayerCombat p)
    {
        TargetId = p.Object.Id;
    }

    /// <summary>เป้าหมายผู้เล่นที่บอสกำลังเล็ง (Aggro) อยู่ในปัจจุบัน (ซิงก์ผ่าน Networked TargetId)</summary>
    public PlayerCombat CurrentAggroTarget => ResolveTarget();

    private PlayerCombat ResolveTarget()
    {
        if (!TargetId.IsValid) return null;
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var p = PlayerCombat.All[i];
            if (p != null && p.IsSpawned && p.Object.Id == TargetId) return p;
        }
        return null;
    }

    private static PlayerCombat FindPlayerByNetworkId(NetworkId id)
    {
        if (!id.IsValid) return null;
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            PlayerCombat player = PlayerCombat.All[i];
            if (player != null && player.IsSpawned && player.Object.Id == id) return player;
        }
        return null;
    }

    private void ChangeState(NpcState next, string reason)
    {
        if (State == next) return;
        State = next;
    }

    // ------------------------------------------------------------------ การเคลื่อนที่และหลบสิ่งกีดขวาง

    private float MoveTowards(Vector3 destination, float speed, float dt)
    {
        Vector3 pos = transform.position;
        Vector3 delta = destination - pos;
        delta.y = 0f;
        float dist = delta.magnitude;
        if (dist < 0.0001f) return 0f;

        // โหมด Hybrid NavMesh: ใช้ NavMeshAgent นำทางอัตโนมัติเมื่อฉากมีการ Bake NavMesh แล้ว
        if (IsUsingNavMesh)
        {
            Vector3 navDest = destination;
            EnforceSafeZoneExclusion(ref navDest);
            _navAgent.speed = speed;
            _navAgent.isStopped = false;
            _navAgent.SetDestination(navDest);

            Vector3 velDir = _navAgent.desiredVelocity;
            velDir.y = 0f;
            if (velDir.sqrMagnitude > 0.01f)
                FaceDirection(velDir.normalized, dt);
            else
                FaceDirection(delta / dist, dt);

            return PlanarDistance(transform.position, destination);
        }

        Vector3 desiredDir = delta / dist;
        Vector3 steeredDir = ComputeObstacleAvoidanceDir(pos, desiredDir, Mathf.Min(dist, obstacleCheckDistance));

        Vector3 separation = ComputeAllySeparation(pos);
        Vector3 finalDir = steeredDir + separation * 0.65f;
        finalDir.y = 0f;
        if (finalDir.sqrMagnitude > 0.0001f)
            finalDir.Normalize();
        else
            finalDir = steeredDir;

        float step = Mathf.Min(speed * dt, dist);
        Vector3 nextPos = pos + finalDir * step;

        ResolveObstaclePenetration(ref nextPos);
        EnforceSafeZoneExclusion(ref nextPos);
        if (snapToGround)
            SnapPositionToGround(ref nextPos, dt);
        else
            nextPos.y = pos.y;

        transform.position = nextPos;
        FaceDirection(finalDir, dt);
        return PlanarDistance(nextPos, destination);
    }

    /// <summary>
    /// ยิง Raycast ลงพื้นแบบไม่จัดสรรหน่วยความจำใหม่ เพื่อปรับความสูง Y ให้เดินขึ้นเนิน/สะพานได้โดยไม่ลอยหรือจมพื้น
    /// </summary>
    private void SnapPositionToGround(ref Vector3 pos, float dt)
    {
        float originOffset = hasRiggedModel ? 1.5f : 0.9f;
        Vector3 origin = new Vector3(pos.x, pos.y + originOffset, pos.z);
        int hits = Physics.RaycastNonAlloc(origin, Vector3.down, s_groundRayBuffer, originOffset + 3.5f, groundSnapMask, QueryTriggerInteraction.Ignore);

        bool found = false;
        float bestY = float.NegativeInfinity;
        for (int i = 0; i < hits; i++)
        {
            var col = s_groundRayBuffer[i].collider;
            if (col == null) continue;
            if (col.transform.IsChildOf(transform)) continue;
            if (col.attachedRigidbody != null) continue;
            if (col.gameObject.layer == 4) continue;
            if (col.name.IndexOf("Water", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (col.name.IndexOf("NoCol", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (col.GetComponentInParent<PlayerCombat>() != null) continue;
            if (col.GetComponentInParent<EnemyNPC>() != null) continue;

            float y = s_groundRayBuffer[i].point.y;
            if (y > bestY)
            {
                bestY = y;
                found = true;
            }
        }

        if (!found) return;

        float targetY = bestY;
        if (!hasRiggedModel && BodyCollider is CapsuleCollider cap)
        {
            targetY += cap.height * 0.5f * Mathf.Abs(transform.lossyScale.y);
        }
        pos.y = Mathf.MoveTowards(pos.y, targetY, 14f * dt);
    }

    private static void EnforceSafeZoneExclusion(ref Vector3 candidatePos)
    {
        var zone = SafeZone.Instance;
        if (zone == null) return;
        Vector3 diff = candidatePos - zone.Center;
        diff.y = 0f;
        float minDist = zone.Radius + 0.6f;
        float d = diff.magnitude;
        if (d < minDist)
        {
            Vector3 pushDir = d > 0.001f ? diff / d : Vector3.forward;
            candidatePos.x = zone.Center.x + pushDir.x * minDist;
            candidatePos.z = zone.Center.z + pushDir.z * minDist;
        }
    }

    private Vector3 ComputeObstacleAvoidanceDir(Vector3 pos, Vector3 desiredDir, float checkDist)
    {
        if (!ProbeObstacle(pos, desiredDir, checkDist, out RaycastHit directHit))
            return desiredDir;

        if (Time.time > _avoidSignUntil || _avoidSign == 0)
        {
            Vector3 tangentRight = new Vector3(desiredDir.z, 0f, -desiredDir.x);
            float dot = Vector3.Dot(directHit.normal, tangentRight);
            _avoidSign = dot >= 0f ? 1 : -1;
            _avoidSignUntil = Time.time + 1.15f;
        }

        float[] angles = { 30f, 50f, 70f, 90f, 115f, 140f };
        int[] signs = { _avoidSign, -_avoidSign };

        Vector3 bestDir = Vector3.ProjectOnPlane(desiredDir, directHit.normal);
        bestDir.y = 0f;
        float bestClearDist = -1f;

        for (int s = 0; s < signs.Length; s++)
        {
            int sign = signs[s];
            for (int a = 0; a < angles.Length; a++)
            {
                Vector3 candidate = Quaternion.Euler(0f, angles[a] * sign, 0f) * desiredDir;
                candidate.y = 0f;
                candidate.Normalize();

                if (!ProbeObstacle(pos, candidate, checkDist, out RaycastHit hit))
                {
                    _avoidSign = sign;
                    _avoidSignUntil = Time.time + 0.9f;
                    return candidate;
                }

                if (hit.distance > bestClearDist)
                {
                    bestClearDist = hit.distance;
                    bestDir = candidate;
                }
            }
        }

        return bestDir.sqrMagnitude > 0.0001f ? bestDir.normalized : desiredDir;
    }

    private bool ProbeObstacle(Vector3 pos, Vector3 dir, float distance, out RaycastHit closestObstacleHit)
    {
        closestObstacleHit = default;
        Vector3 origin = new Vector3(pos.x, pos.y + 0.9f, pos.z);
        int count = Physics.SphereCastNonAlloc(origin, obstacleProbeRadius, dir, s_castBuffer, distance, ~0, QueryTriggerInteraction.Ignore);

        float bestDist = float.MaxValue;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            RaycastHit h = s_castBuffer[i];
            if (!IsSolidObstacle(h.collider)) continue;
            if (h.distance < bestDist)
            {
                bestDist = h.distance;
                closestObstacleHit = h;
                found = true;
            }
        }
        return found;
    }

    private bool HasClearMeleeLine(Vector3 targetPos)
    {
        Vector3 origin = new Vector3(transform.position.x, transform.position.y + 1.0f, transform.position.z);
        Vector3 end = new Vector3(targetPos.x, targetPos.y + 1.0f, targetPos.z);
        Vector3 delta = end - origin;
        float dist = delta.magnitude;
        if (dist < 0.05f) return true;

        int count = Physics.RaycastNonAlloc(origin, delta / dist, s_castBuffer, dist, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (IsSolidObstacle(s_castBuffer[i].collider))
                return false;
        }
        return true;
    }

    private Vector3 ComputeAllySeparation(Vector3 pos)
    {
        Vector3 push = Vector3.zero;
        for (int i = 0; i < All.Count; i++)
        {
            EnemyNPC other = All[i];
            if (other == null || other == this || !other.IsAlive) continue;
            Vector3 diff = pos - other.transform.position;
            diff.y = 0f;
            float d = diff.magnitude;
            if (d > 0.001f && d < allySeparationRadius)
            {
                push += (diff / d) * ((allySeparationRadius - d) / allySeparationRadius);
            }
        }
        return push;
    }

    private bool ResolveObstaclePenetration(ref Vector3 candidatePos)
    {
        if (BodyCollider == null) return false;

        Vector3 checkCenter = new Vector3(candidatePos.x, candidatePos.y + 1.0f, candidatePos.z);
        int count = Physics.OverlapSphereNonAlloc(checkCenter, 1.4f, s_overlapBuffer, ~0, QueryTriggerInteraction.Ignore);
        bool pushed = false;

        for (int i = 0; i < count; i++)
        {
            Collider col = s_overlapBuffer[i];
            if (!IsSolidObstacle(col)) continue;

            if (Physics.ComputePenetration(
                BodyCollider, candidatePos, transform.rotation,
                col, col.transform.position, col.transform.rotation,
                out Vector3 penDir, out float penDist))
            {
                penDir.y = 0f;
                if (penDir.sqrMagnitude > 0.0001f)
                {
                    penDir.Normalize();
                    candidatePos += penDir * (penDist + 0.02f);
                    pushed = true;
                }
            }
        }
        return pushed;
    }

    private bool IsSolidObstacle(Collider col)
    {
        if (col == null || col.isTrigger || col == BodyCollider) return false;
        if (col.GetComponentInParent<EnemyNPC>() != null) return false;
        if (col.GetComponentInParent<PlayerCombat>() != null) return false;

        Bounds b = col.bounds;
        if (b.max.y <= transform.position.y + 0.25f) return false;
        return true;
    }

    private void FaceTowards(Vector3 worldPoint, float dt)
    {
        Vector3 d = worldPoint - transform.position;
        d.y = 0f;
        if (d.sqrMagnitude > 0.0001f) FaceDirection(d.normalized, dt);
    }

    private void FaceDirection(Vector3 dir, float dt)
    {
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir, Vector3.up), 1f - Mathf.Exp(-turnSpeed * dt));
    }

    private static float PlanarDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f; b.y = 0f;
        return Vector3.Distance(a, b);
    }
}
