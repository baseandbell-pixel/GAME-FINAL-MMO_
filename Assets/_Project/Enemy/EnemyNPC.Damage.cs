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
/// Partial class of EnemyNPC: damage pipeline, personal damage ledger (host-migration safe), stagger and death handling. Pure cut-and-move preserving GUID 100%.
/// </summary>
public partial class EnemyNPC
{
    // ------------------------------------------------------------------ ระบบรับดาเมจและบันทึกสัดส่วนดาเมจรายบุคคล

    // ควบคุมความถี่การส่ง RPC ยอดดาเมจ/Damage Board เพื่อลดแพ็กเก็ต Reliable ลง ~80-85% ในไฟต์บอส 4 คน
    // (ฮิตแรกของผู้เล่นใหม่ส่งทันที + Flush ยอดสุดท้ายครบ 100% ก่อนตายและตอนรีเซ็ต คงความปลอดภัย Host Migration เต็มรูปแบบ)
    public const float DamageContributionSyncIntervalSeconds = 0.25f;
    public const float BossDamageBoardSyncIntervalSeconds = 0.40f;
    private readonly Dictionary<PlayerRef, float> _lastDamageContribSyncAt = new Dictionary<PlayerRef, float>();
    private readonly Dictionary<PlayerRef, int> _lastSyncedDamageContribValue = new Dictionary<PlayerRef, int>();
    private float _nextBossBoardSyncAt = -100f;
    private bool _bossBoardSyncDirty;

    /// <summary>Pure helper ตัดสินใจว่าควรส่ง RPC ซิงก์ดาเมจในจังหวะนี้หรือไม่ (ฮิตแรก/Flush ส่งทันที, ฮิตถัดไปหน่วงตาม interval)</summary>
    public static bool ShouldSendThrottledDamageSync(bool isFirstHitFromPlayer, bool forceFlush, float elapsedSinceLastSync, float minIntervalSeconds)
    {
        return isFirstHitFromPlayer || forceFlush || elapsedSinceLastSync >= minIntervalSeconds;
    }

    private void ClearDamageSyncThrottles()
    {
        _lastDamageContribSyncAt.Clear();
        _lastSyncedDamageContribValue.Clear();
        _nextBossBoardSyncAt = -100f;
        _bossBoardSyncDirty = false;
    }

    private void FlushPendingDamageContributionSyncs()
    {
        if (!IsSpawned || Object == null || !Object.IsValid || !Object.HasStateAuthority) return;
        foreach (var kv in _damageDealtMap)
        {
            if (kv.Key == PlayerRef.None || kv.Value <= 0f) continue;
            int totalInt = Mathf.Max(1, Mathf.RoundToInt(kv.Value));
            if (!_lastSyncedDamageContribValue.TryGetValue(kv.Key, out int prevSent) || totalInt > prevSent)
            {
                _lastSyncedDamageContribValue[kv.Key] = totalInt;
                _lastDamageContribSyncAt[kv.Key] = Time.time;
                RPC_SyncDamageContribution(kv.Key, totalInt);
            }
        }
        if (IsBoss && _bossBoardSyncDirty)
        {
            _bossBoardSyncDirty = false;
            _nextBossBoardSyncAt = Time.time + BossDamageBoardSyncIntervalSeconds;
            BroadcastBossDamageBoard();
        }
    }

    /// <summary>
    /// บันทึกดาเมจสะสมของผู้เล่นแต่ละคนลงใน _damageDealtMap, รายงานต่อไปยังตารางดาเมจประจำแคมป์,
    /// และซิงก์สำเนาตารางดาเมจข้ามเครื่องแบบ Throttled (Host-Migration Safe + ลด RPC spam 4 คนลง ~80%)
    /// </summary>
    public void RecordPlayerDamage(PlayerRef player, float amount)
    {
        if (player == PlayerRef.None || amount <= 0f) return;
        bool isFirstHitFromPlayer = !_damageDealtMap.TryGetValue(player, out float current) || current <= 0f;
        float updatedTotal = isFirstHitFromPlayer ? amount : (current + amount);
        _damageDealtMap[player] = updatedTotal;

        // สะสมดาเมจรวมทั้งแคมป์เพื่อใช้ล็อกหีบสมบัติเฉพาะผู้มีส่วนร่วมในการต่อสู้
        SandboxWorldSpawner.Instance?.RecordCampDamage(CampId, IsBoss, player, amount);

        if (IsSpawned && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            float now = Time.time;
            float elapsed = _lastDamageContribSyncAt.TryGetValue(player, out float lastAt) ? (now - lastAt) : float.MaxValue;
            if (ShouldSendThrottledDamageSync(isFirstHitFromPlayer, forceFlush: false, elapsed, DamageContributionSyncIntervalSeconds))
            {
                int totalInt = Mathf.Max(1, Mathf.RoundToInt(updatedTotal));
                _lastDamageContribSyncAt[player] = now;
                _lastSyncedDamageContribValue[player] = totalInt;
                RPC_SyncDamageContribution(player, totalInt);
            }

            // หากเป็นบอส: อัปเดตตารางฝั่ง Authority ทันที และส่ง RPC 260B แบบหน่วงทุก 0.40 วิ (ฮิตแรกส่งทันที)
            if (IsBoss)
            {
                if (isFirstHitFromPlayer || now >= _nextBossBoardSyncAt)
                {
                    _bossBoardSyncDirty = false;
                    _nextBossBoardSyncAt = now + BossDamageBoardSyncIntervalSeconds;
                    BroadcastBossDamageBoard();
                }
                else
                {
                    _bossBoardSyncDirty = true;
                    RebuildBossDamageBoardFromMap();
                }
            }
        }
    }

    /// <summary>
    /// ฮุกสำหรับคลาสลูก (เช่น MonsterEnemyNPC) เพื่อซิงก์ดาเมจสะสมรายโซนบนทุกเครื่องแบบเรียลไทม์
    /// </summary>
    protected virtual void OnRemoteDamageContributionSynced(PlayerRef attacker, float delta) { }

    /// <summary>
    /// ซิงก์ยอดดาเมจสะสมรายบุคคลของมอนสเตอร์/บอสตัวนี้ไปยังทุกเครื่อง (เก็บสำรองไว้รองรับกรณี Host หลุดกลางไฟต์)
    /// </summary>
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_SyncDamageContribution(PlayerRef attacker, int cumulativeDamage)
    {
        if (attacker == PlayerRef.None || cumulativeDamage <= 0) return;
        if (Object != null && Object.IsValid && Object.HasStateAuthority) return;

        float prev = _damageDealtMap.TryGetValue(attacker, out float existing) ? existing : 0f;
        if (cumulativeDamage > prev)
        {
            float delta = cumulativeDamage - prev;
            _damageDealtMap[attacker] = cumulativeDamage;
            SandboxWorldSpawner.Instance?.RecordCampDamage(CampId, IsBoss, attacker, delta);
            OnRemoteDamageContributionSynced(attacker, delta);

            // อัปเดตตาราง Damage Meter ของบอสบนเครื่อง Remote ทันทีจากแพ็กเก็ต 8 ไบต์นี้เป็นระบบสำรองอีกชั้น
            if (IsBoss)
            {
                RebuildBossDamageBoardFromMap();
            }
        }
    }

    /// <summary>
    /// ตัวช่วยทดสอบสำหรับ Play Mode: จำลองผู้เล่นคนที่ 2 ทำดาเมจใส่บอสพร้อมชื่อแสดงผลเพื่อตรวจสอบ Damage Meter หลายผู้เล่น
    /// </summary>
    public void RecordSimulatedBossDamageForTest(PlayerRef simulatedPlayer, string displayName, float amount)
    {
        if (!IsBoss || simulatedPlayer == PlayerRef.None || amount <= 0f) return;
        if (!string.IsNullOrEmpty(displayName))
            _simulatedNameOverrides[simulatedPlayer.RawEncoded] = displayName;
        RecordPlayerDamage(simulatedPlayer, amount);
    }

    /// <summary>
    /// สร้างตารางอันดับดาเมจบอสจาก _damageDealtMap ฝั่งเครื่องนี้โดยตรง (ทำงานทันทีโดยไม่ต้องรอ RPC ย้อนกลับ)
    /// </summary>
    private void RebuildBossDamageBoardFromMap()
    {
        _syncedBossDamageBoard.Clear();
        if (_damageDealtMap.Count == 0) return;

        var list = new List<KeyValuePair<PlayerRef, float>>(_damageDealtMap);
        list.Sort((a, b) => b.Value.CompareTo(a.Value));

        float totalDamage = 0f;
        for (int i = 0; i < list.Count; i++)
            if (list[i].Value > 0f) totalDamage += list[i].Value;

        if (totalDamage <= 0f) return;

        int localRaw = (Runner != null && Runner.IsRunning && Runner.LocalPlayer != PlayerRef.None)
            ? Runner.LocalPlayer.RawEncoded
            : -1;

        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].Value <= 0f) continue;
            int rawEnc = list[i].Key.RawEncoded;
            int dmg = Mathf.Max(1, Mathf.RoundToInt(list[i].Value));
            _syncedBossDamageBoard.Add(new BossDamageEntry
            {
                playerRawEncoded = rawEnc,
                playerName = ResolvePlayerDisplayName(rawEnc),
                damageDealt = dmg,
                damageShare = Mathf.Clamp01(list[i].Value / totalDamage),
                isLocalPlayer = rawEnc == localRaw
            });
        }
    }

    /// <summary>
    /// บีบอัดตารางดาเมจบอสเป็นข้อความกะทัดรัด ("raw:dmg;...") ภายใน NetworkString&lt;_64&gt; (260 ไบต์ ต่ำกว่าขีดจำกัด 512 ไบต์ของ Photon Fusion 2 RPC)
    /// พร้อมอัปเดตฝั่ง Authority ทันทีและกระจายไปยังทุกเครื่อง
    /// </summary>
    private void BroadcastBossDamageBoard()
    {
        RebuildBossDamageBoardFromMap();

        if (_damageDealtMap.Count == 0)
        {
            RPC_SyncBossDamageBoard(default, default);
            return;
        }

        var list = new List<KeyValuePair<PlayerRef, float>>(_damageDealtMap);
        list.Sort((a, b) => b.Value.CompareTo(a.Value));

        var sb = new StringBuilder(96);
        for (int i = 0; i < list.Count; i++)
        {
            int dmgInt = Mathf.Max(1, Mathf.RoundToInt(list[i].Value));
            string token = $"{list[i].Key.RawEncoded.ToString(CultureInfo.InvariantCulture)}:{dmgInt.ToString(CultureInfo.InvariantCulture)}";
            int needed = (sb.Length > 0 ? 1 : 0) + token.Length;
            if (sb.Length + needed > 92) break;
            if (sb.Length > 0) sb.Append(';');
            sb.Append(token);
        }

        SandboxWorldSpawner.SplitPayload64_32(sb.ToString(), out var p1, out var p2);
        RPC_SyncBossDamageBoard(p1, p2);
    }

    /// <summary>
    /// รับข้อมูลตารางอันดับดาเมจของบอสบนทุกเครื่อง (Host และ Client) และแปลงเป็นรายการพร้อมชื่อผู้เล่น + % ดาเมจ
    /// ใช้ NetworkString&lt;_64&gt; + NetworkString&lt;_32&gt; (392 ไบต์ &lt; 512 ไบต์) เพื่อรองรับครบ 8 คนโดยไม่ตัดชื่อคนที่ 7–8
    /// </summary>
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_SyncBossDamageBoard(NetworkString<_64> payloadPart1, NetworkString<_32> payloadPart2)
    {
        if (Object != null && Object.IsValid && Object.HasStateAuthority) return;
        _syncedBossDamageBoard.Clear();
        string rawStr = payloadPart1.ToString() + payloadPart2.ToString();
        if (string.IsNullOrEmpty(rawStr)) return;

        var parsed = new List<(int rawEncoded, int dmg)>(8);
        int totalDamage = 0;

        string[] tokens = rawStr.Split(';');
        for (int i = 0; i < tokens.Length; i++)
        {
            if (string.IsNullOrEmpty(tokens[i])) continue;
            string[] parts = tokens[i].Split(':');
            if (parts.Length < 2) continue;
            if (int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int rawEnc) &&
                int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int dmg) &&
                dmg > 0)
            {
                parsed.Add((rawEnc, dmg));
                totalDamage += dmg;
            }
        }

        if (totalDamage <= 0) return;

        parsed.Sort((a, b) => b.dmg.CompareTo(a.dmg));
        int localRaw = (Runner != null && Runner.IsRunning && Runner.LocalPlayer != PlayerRef.None)
            ? Runner.LocalPlayer.RawEncoded
            : -1;

        for (int i = 0; i < parsed.Count; i++)
        {
            int rawEnc = parsed[i].rawEncoded;
            int dmg = parsed[i].dmg;
            _syncedBossDamageBoard.Add(new BossDamageEntry
            {
                playerRawEncoded = rawEnc,
                playerName = ResolvePlayerDisplayName(rawEnc),
                damageDealt = dmg,
                damageShare = Mathf.Clamp01(dmg / (float)totalDamage),
                isLocalPlayer = rawEnc == localRaw
            });
        }
    }

    /// <summary>
    /// ค้นหาชื่อจริง (Nickname) ของผู้เล่นจาก PlayerRef RawEncoded เพื่อแสดงใน Damage Meter ของบอส
    /// </summary>
    private string ResolvePlayerDisplayName(int rawEncoded)
    {
        if (_simulatedNameOverrides.TryGetValue(rawEncoded, out string simName) && !string.IsNullOrEmpty(simName))
            return simName;

        PlayerRef pRef = PlayerRef.FromEncoded(rawEncoded);
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var pc = PlayerCombat.All[i];
            if (pc == null || !pc.IsSpawned || pc.Object == null || !pc.Object.IsValid) continue;
            if (pc.Object.StateAuthority == pRef || pc.Object.InputAuthority == pRef)
            {
                var cap = pc.GetComponent<PlayerCapsule>();
                if (cap != null && !string.IsNullOrEmpty(cap.Nick.Value))
                    return cap.Nick.Value;
            }
        }
        return $"Player {pRef.PlayerId}";
    }

    /// <summary>
    /// คืนค่าสัดส่วนดาเมจ (0..1) ของผู้เล่นที่ระบุเมื่อเทียบกับดาเมจรวมทั้งหมด
    /// </summary>
    public float GetPlayerDamageShare(PlayerRef player)
    {
        if (player == PlayerRef.None || !_damageDealtMap.TryGetValue(player, out float dmg) || dmg <= 0f)
            return 0f;

        float total = 0f;
        foreach (var kv in _damageDealtMap) total += Mathf.Max(0f, kv.Value);
        return total > 0f ? Mathf.Clamp01(dmg / total) : 0f;
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_TakeDamage(int damage, RpcInfo info = default)
    {
        Vector3 fallbackPoint = LockPoint != null ? LockPoint.position : transform.position + Vector3.up * 1.2f;
        ApplyIncomingDamage(damage, isCrit: false, comboStep: 1, fallbackPoint, -transform.forward, info);
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_TakeDamageWithCrit(int damage, NetworkBool isCrit, int comboStep, Vector3 hitPoint, Vector3 hitDir, RpcInfo info = default)
    {
        ApplyIncomingDamage(damage, isCrit, comboStep, hitPoint, hitDir, info);
    }

    /// <summary>GM: สังหารมอนสเตอร์/บอสทันทีผ่าน StateAuthority (เปิดใช้เฉพาะ Editor / Development Build เท่านั้น — ถูกปิดถาวรใน Release Build!)</summary>
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_GmInstantKill(RpcInfo info = default)
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (!IsSpawned || !Object.HasStateAuthority || !IsAlive) return;

        // อนุญาตเฉพาะ Local Editor/Host เท่านั้น (ป้องกัน Client อื่นยิงแพ็กเก็ต 1-Shot บอสข้ามเครื่อง)
        if (info.Source != PlayerRef.None && Runner != null && info.Source != Runner.LocalPlayer)
            return;

        PlayerRef sourceRef = info.Source;
        if (sourceRef == PlayerRef.None && Runner != null)
            sourceRef = Runner.LocalPlayer;

        if (IsBoss && sourceRef != PlayerRef.None)
            RegisterBossAttackerOnHit(sourceRef);

        int before = Mathf.Max(1, CurrentHealth);
        RecordPlayerDamage(sourceRef, before);
        Vector3 hitPoint = LockPoint != null ? LockPoint.position : transform.position + Vector3.up * 1.2f;
        CurrentHealth = 0;
        RPC_HitFeedback(before, true, 3, sourceRef, hitPoint, -transform.forward);
        Die(sourceRef);
#endif
    }

    /// <summary>
    /// คืนระยะสูงสุดที่ยอมรับดาเมจ/ดีบัฟฝั่ง Authority โดยรองรับระยะยิงไกลของจอมเวท Elara (Arcane Bolt / Arcane Comet)
    /// แทนการใช้ระยะดาบ 6.5m ซึ่งเคยทำให้ Elara ยิงไกลเกิน 6.5–9m แล้วดาเมจหายเป็น 0!
    /// </summary>
    private float GetAuthoritativeHitDistanceLimit(PlayerCombat attacker, bool isSkill)
    {
        if (attacker != null && attacker.IsMageCaster)
        {
            float baseRange = isSkill
                ? (ElaraSkillCatalog.Skill2AutoLockRange + ElaraSkillCatalog.ArcaneComet.EmpoweredRadius + 5.5f)
                : (ElaraSkillCatalog.BasicBoltRange + 6.5f);
            return IsBoss ? baseRange + 4.5f : baseRange;
        }
        if (isSkill)
            return IsBoss ? maxHitDistance + 3.2f : maxHitDistance + 2.0f;
        return IsBoss ? maxHitDistance + 2.2f : maxHitDistance;
    }

    private float GetPlanarDistanceToAttackerEdge(PlayerCombat attacker)
    {
        if (attacker == null) return float.MaxValue;
        Vector3 attackerPos = attacker.transform.position;
        Vector3 closest = BodyCollider != null ? BodyCollider.ClosestPoint(attackerPos) : transform.position;
        return PlanarDistance(closest, attackerPos);
    }

    /// <summary>Hook ให้ MonsterEnemyNPC แสดงคำเตือน "ENTER ARENA!" เมื่อผู้เล่นพยายามโจมตีบอสจากนอกกำแพงหมอก</summary>
    protected virtual void OnBossOutsideArenaBlocked(PlayerCombat attacker) { }

    /// <summary>
    /// รับดาเมจจากสกิลประจำตัวละคร (เช่น Aurelia Crimson Cyclone [Q] / Sovereign Breaker [X]) บนฝั่ง StateAuthority:
    ///   - ตรวจ SafeZone, อาวุธที่ชักอยู่, กำแพงหมอกบอส (ก่อนหัก HP!), ระยะ, และอัตราการส่งแพ็กเก็ตแยกจากตีปกติ
    ///   - คุมเพดานตัวคูณสกิล (ปกติ ≤ 2.30x, Empowered ≤ 3.70x พร้อมคูลดาวน์ขั้นต่ำ 4.0 วิ/ผู้เล่น กันปลอม Empowered รัวๆ)
    ///   - ใช้โบนัส Sundered (+15% Refresh ไม่ Stack) ร่วมกับเพื่อนทั้งปาร์ตี้โดยอัตโนมัติ
    ///   - ผลักศัตรูถอยหลังแบบปลอดภัย (NavMesh + Obstacle Guard) และกระจายจุดสัมผัสจริงให้ทุกเครื่อง
    /// </summary>
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_TakeSkillDamage(int damage, NetworkBool isCrit, byte skillSlotByte, NetworkBool isEmpowered, Vector3 hitPoint, Vector3 hitDir, RpcInfo info = default)
    {
        if (!IsSpawned || !Object.HasStateAuthority || !IsAlive) return;

        PlayerRef sourceRef = info.Source;
        if (sourceRef == PlayerRef.None && Runner != null)
            sourceRef = Runner.LocalPlayer;

        PlayerCombat attacker = FindPlayerBySource(sourceRef);
        if (attacker == null || attacker.IsDead) return;
        if (SafeZone.IsPlayerInAnySafeZone(attacker)) return;
        if (!attacker.IsWeaponDrawn && !attacker.IsMageCaster) return;

        // Anti-Cheese Boss Arena Barrier: ตรวจก่อนหักเลือดและก่อนตาย โดยอ้างอิง attacker จริงจาก info.Source!
        if (IsBoss && BossArenaBarrier.IsAttackerOutsideBossArena(this, attacker))
        {
            OnBossOutsideArenaBlocked(attacker);
            return;
        }

        float dist = GetPlanarDistanceToAttackerEdge(attacker);
        float limit = GetAuthoritativeHitDistanceLimit(attacker, isSkill: true);
        if (dist > limit) return;

        float now = Time.time;
        if (_lastSkillDamageTime.TryGetValue(sourceRef, out float lastSkillHit) && now - lastSkillHit < 0.06f)
            return;
        _lastSkillDamageTime[sourceRef] = now;

        // ป้องกันการปลอมแพ็กเก็ต isEmpowered = true รัวทุกวินาที (ยอมรับ Empowered สูงสุด 1 ชุดทุก 4.0 วิ ต่อผู้เล่น; 1.85s รองรับ multi-hit Comet Aftershock)
        bool allowEmpoweredCeiling = false;
        if (isEmpowered)
        {
            if (!_lastEmpoweredSkillTime.TryGetValue(sourceRef, out float lastEmp) || (now - lastEmp >= 4.0f) || (now - lastEmp <= 1.85f))
            {
                allowEmpoweredCeiling = true;
                if (!_lastEmpoweredSkillTime.TryGetValue(sourceRef, out float prevEmp) || now - prevEmp >= 4.0f)
                    _lastEmpoweredSkillTime[sourceRef] = now;
            }
        }

        if (IsBoss)
        {
            RegisterBossAttackerOnHit(sourceRef);
        }

        // ใช้ TotalAttackDamage ที่รวม NetworkAttackBuffBonus จริงจากทุกเครื่องแล้ว (ไม่บวก +12 แบบเดา!)
        int attackerCeilingAtk = attacker.TotalAttackDamage;
        // รองรับ Combo Overcharge + Empowered [X] ของ Elara (สูงสุด ~4.8x) และ Sovereign Breaker ของ Aurelia (~3.7x)
        float maxSkillMult = allowEmpoweredCeiling ? 4.90f : 3.15f;
        int authoritativeMaxDamage = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(1, attackerCeilingAtk) * maxSkillMult) + 8, 1, maxDamagePerHit);

        bool legitCrit = isCrit && (allowEmpoweredCeiling || skillSlotByte == (byte)SkillSlotIndex.Skill2);
        int raw = Mathf.Clamp(damage, 1, authoritativeMaxDamage);
        int applied = Defense > 0 ? Mathf.Max(1, raw - Defense) : raw;

        // หากเป้าหมายติดสถานะ Sundered (เกราะแตก) จะโดนดาเมจแรงขึ้น +15% คงที่ (ไม่ Stack ซ้อน)
        if (Time.time < _sunderedUntilTime)
        {
            applied = Mathf.Max(1, Mathf.RoundToInt(applied * (1f + AureliaSkillCatalog.Skill2SunderDamageBonus)));
        }

        // ประสานสกิลข้ามคลาส Aurelia <-> Elara (Co-op Resonance Burst)
        applied += EvaluateCoopElementalSynergy(attacker, applied, sourceRef);

        RecordPlayerDamage(sourceRef, applied);

        Vector3 resolvedHitPoint = ResolveValidatedHitPoint(hitPoint);
        Vector3 resolvedHitDir = ResolveValidatedHitDir(attacker.transform.position, hitDir);

        int before = CurrentHealth;
        CurrentHealth = Mathf.Max(0, before - applied);
        int visualStep = skillSlotByte == (byte)SkillSlotIndex.Skill2 ? 4 : 3;
        GameDebug.Log($"[EnemyNPC] {name} takes SKILL(slot={skillSlotByte}, emp={allowEmpoweredCeiling}) {applied}{(legitCrit ? " (CRIT!)" : "")}{(Time.time < _sunderedUntilTime ? " [SUNDERED]" : "")} from {attacker.name}: {before} -> {CurrentHealth}/{MaxHealth}.");

        if (CurrentHealth > 0)
        {
            float customKnockback = 0f;
            if (attacker.IsMageCaster && skillSlotByte == (byte)SkillSlotIndex.Skill1)
                customKnockback = IsBoss ? 1.2f : ElaraSkillCatalog.Skill1KnockbackDistance;
            ApplySafeHitKnockback(resolvedHitDir, legitCrit || isEmpowered, visualStep, customKnockback);
            CheckBossPhase2Transition();
        }

        RPC_HitFeedback(applied, legitCrit, visualStep, sourceRef, resolvedHitPoint, resolvedHitDir);

        if (CurrentHealth <= 0)
        {
            Die(sourceRef);
            return;
        }

        if (State == NpcState.Returning)
        {
            if (!IsBoss) return;
            SetTarget(attacker);
            ChangeState(NpcState.Chasing, "boss re-engaged by skill while returning");
            return;
        }

        if (!TargetId.IsValid) SetTarget(attacker);
        if (State == NpcState.Idle || State == NpcState.Patrol)
        {
            ChangeState(NpcState.Chasing, "attacked by skill");
            BroadcastCampAggro(attacker);
        }
    }

    /// <summary>
    /// แปะสถานะ Sundered (เกราะแตก +15% ดาเมจขาเข้าให้ทั้งปาร์ตี้) บนฝั่ง StateAuthority — รีเฟรชเวลาเท่านั้น ไม่ Stack %
    /// </summary>
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_ApplySunder(float durationSeconds, RpcInfo info = default)
    {
        if (!IsSpawned || !Object.HasStateAuthority || !IsAlive) return;

        PlayerRef sourceRef = info.Source;
        if (sourceRef == PlayerRef.None && Runner != null)
            sourceRef = Runner.LocalPlayer;

        PlayerCombat attacker = FindPlayerBySource(sourceRef);
        if (attacker == null || attacker.IsDead || (!attacker.IsWeaponDrawn && !attacker.IsMageCaster)) return;
        if (SafeZone.IsPlayerInAnySafeZone(attacker)) return;
        if (IsBoss && BossArenaBarrier.IsAttackerOutsideBossArena(this, attacker)) return;

        float limit = GetAuthoritativeHitDistanceLimit(attacker, isSkill: true);
        if (GetPlanarDistanceToAttackerEdge(attacker) > limit) return;

        float dur = Mathf.Clamp(durationSeconds, 1.0f, 5.5f);
        // รีเฟรชเวลาให้ไม่สั้นลง แต่ไม่มีวันบวก % ทับซ้อนแม้มีผู้เล่น 10 คนกดพร้อมกัน
        _sunderedUntilTime = Mathf.Max(_sunderedUntilTime, Time.time + dur);
        RPC_PlaySunderFx(dur);
    }

    private int EvaluateCoopElementalSynergy(PlayerCombat attacker, int baseAppliedDamage, PlayerRef attackerRef)
    {
        if (attacker == null || !IsAlive) return 0;

        float now = Time.time;
        bool isElara = attacker.IsMageCaster;
        bool triggered = false;

        if (isElara)
        {
            _arcaneMarkedUntilTime = now + 5.5f;
            if ((now < _vanguardMarkedUntilTime || now < _sunderedUntilTime) && now >= _nextCoopResonanceAt)
                triggered = true;
        }
        else
        {
            _vanguardMarkedUntilTime = now + 5.5f;
            if (now < _arcaneMarkedUntilTime && now >= _nextCoopResonanceAt)
                triggered = true;
        }

        if (!triggered) return 0;

        _nextCoopResonanceAt = now + 5.0f;
        _arcaneMarkedUntilTime = -100f;
        _vanguardMarkedUntilTime = -100f;

        int resonanceBonus = Mathf.Clamp(Mathf.RoundToInt(baseAppliedDamage * 0.25f), 18, IsBoss ? 260 : 120);
        RPC_PlayCoopResonanceFx(resonanceBonus, attackerRef);
        return resonanceBonus;
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_PlayCoopResonanceFx(int bonusDamage, PlayerRef triggerPlayer)
    {
        Vector3 popupPos = LockPoint != null ? LockPoint.position + Vector3.up * 1.15f : transform.position + Vector3.up * 2.45f;
        FloatingDamagePopup.SpawnWarning(
            popupPos,
            $"★ CO-OP RESONANCE +{bonusDamage}! ★",
            new Color(0.45f, 0.94f, 1.0f, 1f),
            isBoss: true);

        float ringRadius = IsBoss ? 3.2f : 2.1f;
        var burstRing = UrpMaterialHelper.CreateGroundCircleRing(
            null,
            "CoopResonanceRing",
            transform.position,
            ringRadius,
            0.22f,
            new Color(0.42f, 0.92f, 1f, 0.90f),
            segments: 40,
            yHeight: 0.14f);
        if (burstRing != null) Destroy(burstRing.gameObject, 0.45f);

        // ฟื้นฟู Stamina +10 ให้ผู้เล่นที่อยู่ในระยะต่อสู้ใกล้เป้าหมายและสร้างผลจริงบนฝั่ง Local
        var local = PlayerCombat.Local;
        if (local != null && local.IsSpawned && !local.IsDead && PlanarDistance(transform.position, local.transform.position) <= 20f)
        {
            if (local.Object.HasStateAuthority)
                local.RestoreStamina(10f);
            PlayerStatusHud.Instance?.ShowToast(
                GameLocalization.Tf("★ Vanguard + Arcane Resonance! (+{0} Burst DMG, +10 STA)", "★ ผสานพลังดาบ+เวท! (+{0} ดาเมจ, +10 STA)", bonusDamage),
                new Color(0.45f, 0.94f, 1f),
                2.0f);
            GameAudioManager.Play(GameSfxCue.SkillEmpoweredCast);
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_PlaySunderFx(float durationSeconds)
    {
        _localSunderFxUntil = Mathf.Max(_localSunderFxUntil, Time.time + Mathf.Clamp(durationSeconds, 1.0f, 5.5f));
        Vector3 popupPos = LockPoint != null ? LockPoint.position + Vector3.up * 0.95f : transform.position + Vector3.up * 2.25f;
        FloatingDamagePopup.SpawnWarning(popupPos, "SUNDERED +15% DMG", new Color(1f, 0.56f, 0.16f, 1f), isBoss: IsBoss);
    }

    /// <summary>
    /// สั่งชะงักจากสกิล (มอนทั่วไปชะงักได้ทันทีพร้อมคูลดาวน์กัน Stunlock 2.5 วิ, บอสชะงักได้เฉพาะ Empowered Skill 2 พร้อมคูลดาวน์ 6.0 วิ)
    /// </summary>
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_ApplySkillStagger(float durationSeconds, NetworkBool allowBossStagger, RpcInfo info = default)
    {
        if (!IsSpawned || !Object.HasStateAuthority || !IsAlive) return;
        if (IsBoss && !allowBossStagger) return;
        if (State == NpcState.Staggered || State == NpcState.Dead || State == NpcState.Returning) return;
        if (Time.time < _nextSkillStaggerAllowedTime) return;

        PlayerRef sourceRef = info.Source;
        if (sourceRef == PlayerRef.None && Runner != null)
            sourceRef = Runner.LocalPlayer;

        PlayerCombat attacker = FindPlayerBySource(sourceRef);
        if (attacker == null || attacker.IsDead || (!attacker.IsWeaponDrawn && !attacker.IsMageCaster)) return;
        if (SafeZone.IsPlayerInAnySafeZone(attacker)) return;
        if (IsBoss && BossArenaBarrier.IsAttackerOutsideBossArena(this, attacker)) return;

        float limit = GetAuthoritativeHitDistanceLimit(attacker, isSkill: true);
        if (GetPlanarDistanceToAttackerEdge(attacker) > limit) return;

        float maxDur = IsBoss ? 0.90f : 1.0f;
        float dur = Mathf.Clamp(durationSeconds, 0.25f, maxDur);
        _nextSkillStaggerAllowedTime = Time.time + dur + (IsBoss ? 6.0f : 2.5f);

        if (_bossAttackRoutine != null)
        {
            StopCoroutine(_bossAttackRoutine);
            _bossAttackRoutine = null;
        }
        _isTelegraphing = false;
        StopNavAgent();

        _staggerEndTime = Time.time + dur;
        _nextAttackTime = Mathf.Max(_nextAttackTime, _staggerEndTime + 0.30f);
        ChangeState(NpcState.Staggered, $"skill staggered ({dur:0.00}s)");
        RPC_PlayStaggerFx(dur);
    }

    private void ApplyIncomingDamage(int damage, bool isCrit, int comboStep, Vector3 hitPoint, Vector3 hitDir, RpcInfo info)
    {
        if (!IsSpawned || !Object.HasStateAuthority || !IsAlive) return;

        PlayerRef sourceRef = info.Source;
        if (sourceRef == PlayerRef.None && Runner != null)
            sourceRef = Runner.LocalPlayer;

        PlayerCombat attacker = FindPlayerBySource(sourceRef);
        if (attacker == null || attacker.IsDead) return;
        if (SafeZone.IsPlayerInAnySafeZone(attacker)) return;
        // ป้องกันการส่ง RPC โจมตีปลอมขณะเก็บอาวุธอยู่ (ต้องชักดาบอยู่ในโหมดต่อสู้จริง หรือเป็นจอมเวท Elara)
        if (!attacker.IsWeaponDrawn && !attacker.IsMageCaster) return;

        // Anti-Cheese Boss Arena Barrier: ปฏิเสธดาเมจจากนอกกำแพงหมอกทันทีก่อนหัก HP หรือเรียก Die()!
        if (IsBoss && BossArenaBarrier.IsAttackerOutsideBossArena(this, attacker))
        {
            OnBossOutsideArenaBlocked(attacker);
            return;
        }

        float dist = GetPlanarDistanceToAttackerEdge(attacker);
        float limit = GetAuthoritativeHitDistanceLimit(attacker, isSkill: false);
        if (dist > limit) return;

        float now = Time.time;
        if (_lastDamageTime.TryGetValue(sourceRef, out float last) && now - last < minSecondsBetweenHitsPerPlayer)
            return;
        _lastDamageTime[sourceRef] = now;

        // สำหรับบอส: ลงทะเบียน On-Hit Co-op Scaling (+1x ต่อผู้เล่นคนใหม่ที่ตีโดนจริง)
        // และยกเลิกคูลดาวน์ 10 วินาที / การฟื้นฟูเลือดทีละ 25% ทันทีเมื่อถูกโจมตี
        if (IsBoss)
        {
            RegisterBossAttackerOnHit(sourceRef);
        }

        // คำนวณเพดานดาเมจสูงสุดตามจังหวะ comboStep จริง + NetworkAttackBuffBonus ที่ซิงก์ข้ามเครื่องแล้ว (กันโกงส่ง Max Crit ทุกรอบ!)
        int attackerCeilingAtk = attacker.TotalAttackDamage;
        bool parryCritActive = attacker.IsParryCounterReady;
        bool targetStaggered = State == NpcState.Staggered;
        bool stealthEligible = !IsBoss && !IsAlerted;
        float stepCeilingMult = comboStep <= 1
            ? (stealthEligible ? 2.55f : (parryCritActive ? 2.35f : 2.25f)) // รองรับ Light 1 + Heavy 1 (1.95x-2.15x) / Stealth (2.50x) / Parry Counter
            : (comboStep == 2
                ? (parryCritActive ? 2.20f : 1.75f)
                : (IsBoss ? 2.30f : 2.65f));
        bool legitCrit = isCrit && (comboStep >= 3 || parryCritActive || targetStaggered || stealthEligible);
        int authoritativeMaxDamage = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(1, attackerCeilingAtk) * stepCeilingMult) + 5, 1, maxDamagePerHit);

        int raw = Mathf.Clamp(damage, 1, authoritativeMaxDamage);
        int applied = Defense > 0 ? Mathf.Max(1, raw - Defense) : raw;

        // หากเป้าหมายติดสถานะ Sundered (เกราะแตก) เพื่อนทั้งปาร์ตี้จะตีแรงขึ้น +15% คงที่ (ไม่ Stack ทับซ้อน)
        if (Time.time < _sunderedUntilTime)
        {
            applied = Mathf.Max(1, Mathf.RoundToInt(applied * (1f + AureliaSkillCatalog.Skill2SunderDamageBonus)));
        }

        // ประสานสกิลข้ามคลาส Aurelia <-> Elara (Co-op Resonance Burst)
        applied += EvaluateCoopElementalSynergy(attacker, applied, sourceRef);

        // บันทึกดาเมจของผู้เล่นคนนี้ลงในตารางเพื่อคำนวณโอกาสได้ของตอนตาย
        RecordPlayerDamage(sourceRef, applied);

        Vector3 resolvedHitPoint = ResolveValidatedHitPoint(hitPoint);
        Vector3 resolvedHitDir = ResolveValidatedHitDir(attacker.transform.position, hitDir);

        int before = CurrentHealth;
        CurrentHealth = Mathf.Max(0, before - applied);
        GameDebug.Log($"[EnemyNPC] {name} (Lv.{ScaledLevel}, DEF={Defense}) takes {applied}{(legitCrit ? " (CRIT!)" : "")} from {attacker.name} ({sourceRef}): {before} -> {CurrentHealth}/{MaxHealth}.");

        if (CurrentHealth > 0)
        {
            ApplySafeHitKnockback(resolvedHitDir, legitCrit, comboStep);
            CheckBossPhase2Transition();
        }

        RPC_HitFeedback(applied, legitCrit, comboStep, sourceRef, resolvedHitPoint, resolvedHitDir);

        if (CurrentHealth <= 0)
        {
            Die(sourceRef);
            return;
        }

        // สำหรับบอส: หากถูกตีระหว่างเดินกลับจุดเกิด (Returning) ให้ยกเลิกการเดินกลับและหันกลับมาสู้ต่อทันที
        if (State == NpcState.Returning)
        {
            if (!IsBoss) return;
            SetTarget(attacker);
            ChangeState(NpcState.Chasing, "boss re-engaged while returning");
            return;
        }

        if (!TargetId.IsValid) SetTarget(attacker);
        if (State == NpcState.Idle || State == NpcState.Patrol)
        {
            ChangeState(NpcState.Chasing, "attacked");
            BroadcastCampAggro(attacker);
        }
    }

    /// <summary>
    /// ค้นหาผู้เล่นเจ้าของ Source PlayerRef อย่างปลอดภัย (ป้องกันการปัดสิทธิ์ข้ามไปยัง Local Player หากผู้เล่นเดิมหลุดออก)
    /// </summary>
    private PlayerCombat FindPlayerBySource(PlayerRef source)
    {
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var p = PlayerCombat.All[i];
            if (p != null && p.IsSpawned && (p.Object.StateAuthority == source || p.Object.InputAuthority == source))
                return p;
        }
        return (source == PlayerRef.None || (Runner != null && source == Runner.LocalPlayer)) ? PlayerCombat.Local : null;
    }

    /// <summary>
    /// รับคำสั่งชะงัก/เสียหลัก (Stagger) จากผู้เล่นที่ทำ Perfect Parry สำเร็จ (ส่งข้ามเครื่องไปยัง State Authority ของศัตรู)
    /// ตรวจสอบสิทธิ์ผู้ส่ง ระยะประชิด สถานะการต่อสู้ และคูลดาวน์ฝั่ง Authority เพื่อป้องกันการสแปมแช่แข็งบอสจากระยะไกล
    /// </summary>
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_ApplyParryStagger(float durationSeconds, RpcInfo info = default)
    {
        if (!IsSpawned || !Object.HasStateAuthority || !IsAlive) return;
        if (State == NpcState.Staggered) return;
        if (Time.time < _nextParryStaggerAllowedTime) return;
        // ยอมรับการ Stagger เฉพาะเมื่อมอนสเตอร์/บอสกำลังอยู่ในสถานะต่อสู้ (ไล่ล่าหรือกำลังโจมตี) เท่านั้น
        if (State != NpcState.Chasing && State != NpcState.Attacking) return;

        PlayerRef sourceRef = info.Source;
        if (sourceRef == PlayerRef.None && Runner != null)
            sourceRef = Runner.LocalPlayer;

        PlayerCombat defender = FindPlayerBySource(sourceRef);
        if (defender == null || defender.IsDead || SafeZone.IsPlayerInAnySafeZone(defender)) return;

        // ตรวจสอบระยะห่างระหว่างผู้ตั้งการ์ดกับมอนสเตอร์/บอส (กันการยิง RPC Stagger ข้ามแมป)
        float maxParryDist = IsBoss ? Mathf.Max(8.5f, AttackRange + 4.5f) : (maxHitDistance + 2.0f);
        if (PlanarDistance(transform.position, defender.transform.position) > maxParryDist)
            return;

        // จำกัดระยะเวลาชะงักสูงสุด (บอสสูงสุด 1.0 วิ, มอนสเตอร์ทั่วไปสูงสุด 2.2 วิ) พร้อมคูลดาวน์ป้องกัน Stunlock
        float maxDur = IsBoss ? 1.0f : 2.2f;
        float dur = Mathf.Clamp(durationSeconds, 0.25f, maxDur);
        _nextParryStaggerAllowedTime = Time.time + dur + (IsBoss ? 2.0f : 1.0f);

        if (_bossAttackRoutine != null)
        {
            StopCoroutine(_bossAttackRoutine);
            _bossAttackRoutine = null;
        }
        _isTelegraphing = false;
        StopNavAgent();

        _staggerEndTime = Time.time + dur;
        _nextAttackTime = Mathf.Max(_nextAttackTime, _staggerEndTime + 0.35f);
        ChangeState(NpcState.Staggered, $"parried ({dur:0.00}s)");
        RPC_PlayStaggerFx(dur);
    }

    /// <summary>
    /// ซิงก์อนิเมชันและป้ายแจ้งเตือนเมื่อศัตรูติดสถานะ Stagger บนทุกเครื่อง
    /// </summary>
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_PlayStaggerFx(float durationSeconds)
    {
        ClearBossTelegraphVisuals();
        if (animator != null)
        {
            if (_hasStaggerParam) animator.SetTrigger(StaggerTrigger);
            if (_hasIsStaggeredParam) animator.SetBool(IsStaggeredParam, true);
        }
        Vector3 popupPos = LockPoint != null ? LockPoint.position + Vector3.up * 0.75f : transform.position + Vector3.up * 2.1f;
        FloatingDamagePopup.SpawnWarning(popupPos, "STAGGERED!", new Color(1f, 0.84f, 0.18f, 1f), isBoss: IsBoss);
        Staggered?.Invoke(this, durationSeconds);
    }

    private void Die(PlayerRef killer)
    {
        TargetId = default;
        _sunderedUntilTime = -100f;
        _localSunderFxUntil = -100f;
        _arcaneMarkedUntilTime = -100f;
        _vanguardMarkedUntilTime = -100f;
        ClearBossTelegraphVisuals();
        if (_bossAttackRoutine != null) { StopCoroutine(_bossAttackRoutine); _bossAttackRoutine = null; }
        _isTelegraphing = false;
        if (_navAgent != null) _navAgent.enabled = false;
        _deathTime = Time.time;
        ChangeState(NpcState.Dead, $"killed by {killer}");

        // 0. Flush ยอดดาเมจสะสมและตารางบอสที่ค้าง throttle ให้ทุกเครื่องตรง 100% ก่อนแจกของและสรุป MVP
        FlushPendingDamageContributionSyncs();

        // 1. ส่ง Targeted RPC สร้างไอเทมดรอปส่วนตัวแบบ Client-Local เฉพาะผู้ที่มีส่วนร่วมทำดาเมจ (damage > 0)
        SpawnPersonalInstancedLoot(killer);

        // 2. ตรวจสอบฝั่ง State Authority ว่าการตายครั้งนี้ทำให้แคมป์หรือบอสถูกเคลียร์สมบูรณ์หรือไม่ เพื่อซิงก์สิทธิ์หีบสมบัติให้ทุกเครื่อง
        NotifyCampClearIfLastSurvivor();
    }

    /// <summary>
    /// ตรวจสอบว่าเป็นมอนสเตอร์ตัวสุดท้ายของแคมป์/บอสหรือไม่ หากใช่จะส่งรายชื่อผู้มีส่วนร่วมทำดาเมจทั้งหมดไปยังทุกเครื่องเพื่อสร้างหีบสมบัติแบบล็อกสิทธิ์
    /// </summary>
    private void NotifyCampClearIfLastSurvivor()
    {
        if (!Object.HasStateAuthority || SandboxWorldSpawner.Instance == null) return;

        for (int i = 0; i < All.Count; i++)
        {
            EnemyNPC other = All[i];
            if (other == null || other == this || !other.IsSpawned || !other.IsAlive) continue;
            if (IsBoss)
            {
                if (other.IsBoss || other.CampId == SandboxWorldSpawner.BossCampId) return;
            }
            else if (!other.IsBoss && other.CampId == CampId)
            {
                return;
            }
        }

        string payload = SandboxWorldSpawner.Instance.BuildCampContributorPayload(CampId, IsBoss);
        Vector3 chestPos = IsBoss
            ? SandboxWorldSpawner.Instance.BossArenaCenter + new Vector3(0f, 0f, 2.2f)
            : SandboxWorldSpawner.Instance.GetCampCenter(CampId);

        SandboxWorldSpawner.SplitPayload64_32(payload, out var p1, out var p2);
        RPC_NotifyCampCleared(CampId, IsBoss, chestPos, p1, p2);
    }

    /// <summary>
    /// ส่ง Targeted RPC (Rpc_SpawnLocalLoot) ไปยังผู้เล่นแต่ละคนที่มีส่วนร่วมทำดาเมจ (damage > 0) เท่านั้น
    /// เพื่อให้แต่ละเครื่องสร้างไอเทมตกแบบ Client-Local บนจอตัวเอง 100% (ไม่มี Ghost Object บนจอคนอื่น)
    /// </summary>
    private void SpawnPersonalInstancedLoot(PlayerRef fallbackKiller)
    {
        LootDropSystem.AnalyzeDamageContribution(
            _damageDealtMap,
            fallbackKiller,
            IsBoss,
            out float totalDamage,
            out PlayerRef topDpsPlayer,
            out List<PlayerRef> participants);

        if (Runner == null || !Runner.IsRunning) return;

        for (int i = 0; i < participants.Count; i++)
        {
            PlayerRef participant = participants[i];
            if (participant == PlayerRef.None) continue;

            float dealt = _damageDealtMap.TryGetValue(participant, out float d) ? d : totalDamage;
            if (dealt <= 0f) continue;

            float share = totalDamage > 0f ? Mathf.Clamp01(dealt / totalDamage) : 1f;
            bool isTopDps = participant == topDpsPlayer;

            // ตรวจสอบโอกาสดรอปไอเทมสำหรับมอนสเตอร์ทั่วไป (~26%–34% ตามสัดส่วนดาเมจ ส่วนบอสการันตีดรอปเสมอ)
            // แม้ไม่ดรอปไอเทม ผู้เล่นทุกคนที่ร่วมสู้ยังคงได้รับ EXP ตามปกติ
            ItemData rolledItem = null;
            ItemTier rolledTier = ItemTier.Normal;
            LootDropSystem.WeightedTierOdds odds = default;
            bool shouldDropItem = IsBoss || LootDropSystem.RollNormalEnemyShouldDrop(share, isTopDps);

            if (shouldDropItem)
            {
                int diffTier = this is MonsterEnemyNPC mNpc && mNpc.IsSpawned ? mNpc.BossDifficultyTierNet : 0;
                PlayerCombat participantCombat = PartyManager.FindCombatByRef(participant);
                int pLevel = (participantCombat != null && participantCombat.IsSpawned) ? participantCombat.NetworkLevel : 0;
                rolledItem = LootDropSystem.RollDamageWeightedLoot(
                    IsBoss,
                    share,
                    isTopDps,
                    out rolledTier,
                    out odds,
                    isChest: false,
                    bossDifficultyTier: diffTier,
                    looterLevel: pLevel);
            }

            Vector2 offset2D = UnityEngine.Random.insideUnitCircle * 1.15f;
            Vector3 dropXZ = new Vector3(transform.position.x + offset2D.x, transform.position.y, transform.position.z + offset2D.y);
            float dropGroundY = SandboxWorldSpawner.SampleGroundY(dropXZ, transform.position.y);
            Vector3 dropPos = new Vector3(dropXZ.x, dropGroundY + 0.4f, dropXZ.z);
            int expShare = Mathf.Max(10, Mathf.RoundToInt(experienceReward * Mathf.Lerp(0.6f, 1.0f, share)));
            string itemId = rolledItem != null ? rolledItem.itemId : "";

            // ส่ง Targeted RPC เฉพาะเจาะจงไปยัง PlayerRef เจ้าของสิทธิ์เท่านั้น
            Rpc_SpawnLocalLoot(participant, itemId, 1, 0, dropPos, expShare, share, isTopDps);

            if (rolledItem != null)
            {
                Debug.Log($"[PersonalLoot] Sent targeted client-local drop [{ItemData.GetTierDisplayName(rolledTier)}] '{rolledItem.displayName}' to {participant} (Share={share * 100f:0}%, TopDPS={isTopDps}, EpicOdds={odds.epicChance * 100f:0.0}%, LegOdds={odds.legendaryChance * 100f:0.0}%).");
            }
            else
            {
                Debug.Log($"[PersonalLoot] Normal enemy no-item roll (DropRate={LootDropSystem.GetNormalEnemyDropChance(share, isTopDps) * 100f:0}%) -> Granted +{expShare} EXP only to {participant} (Share={share * 100f:0}%).");
            }
        }

        // แชร์ Assist EXP ให้สมาชิกปาร์ตี้ที่อยู่ร่วมในระยะต่อสู้ (32m) แม้ศัตรูตายก่อนตีโดน (เฉพาะคนในปาร์ตี้เดียวกันเท่านั้น — คนนอกปาร์ตี้ไม่ได้)
        int assistExp = Mathf.Max(8, Mathf.RoundToInt(experienceReward * 0.55f));
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var ally = PlayerCombat.All[i];
            if (ally == null || !ally.IsSpawned || ally.IsDead) continue;
            if (SafeZone.IsPlayerInAnySafeZone(ally)) continue;

            PlayerRef allyRef = PartyManager.GetPlayerRef(ally);
            if (allyRef == PlayerRef.None || participants.Contains(allyRef)) continue;
            if (PlanarDistance(transform.position, ally.transform.position) > 32f) continue;

            bool sharesPartyWithAttacker = false;
            int allyPartyId = ally.NetworkPartyId;
            for (int pIdx = 0; pIdx < participants.Count; pIdx++)
            {
                PlayerRef pRef = participants[pIdx];
                if (allyPartyId != 0)
                {
                    var attCombat = PartyManager.FindCombatByRef(pRef);
                    if (attCombat != null && attCombat.NetworkPartyId == allyPartyId)
                    {
                        sharesPartyWithAttacker = true;
                        break;
                    }
                }
                if (PartyManager.Instance != null && PartyManager.Instance.IsInParty &&
                    PartyManager.Instance.IsMember(allyRef) && PartyManager.Instance.IsMember(pRef))
                {
                    sharesPartyWithAttacker = true;
                    break;
                }
            }

            if (sharesPartyWithAttacker)
            {
                Rpc_SpawnLocalLoot(allyRef, "", 0, 0, transform.position, assistExp, 0f, false);
            }
        }
    }
}
