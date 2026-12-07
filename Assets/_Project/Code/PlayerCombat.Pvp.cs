using System.Collections.Generic;
using Fusion;
using UnityEngine;

/// <summary>
/// ส่วนย่อยของ PlayerCombat ที่แยกความรับผิดชอบเฉพาะระบบ PvP (Equalizer + Anti-Spoof RPC) และการซิงก์แท่นบูชาบอส Co-op
/// แยกด้วย partial class เพื่อคง Prefab/Scene Serialization GUID เดิม 100% และลดการชนโค้ดในทีม
/// </summary>
public partial class PlayerCombat
{
    // ------------------------------------------------------------------ Action-MMORPG PvP Flag, Combat & Kill Feed

    /// <summary>
    /// กฎ PvP มาตรฐานเกม MMORPG:
    ///   1) ห้ามโจมตีผู้เล่นใน Safe Zone (ยกเว้นในวงลานฝึกซ้อม TrainingArenaZone ที่เปิดให้ประลองได้!)
    ///   2) ต้องเปิดธง PvP (IsPvpFlagged) ทั้งผู้โจมตีและผู้รับ (กันเกรียนไล่ฆ่าสายฟาร์ม PvE!)
    ///   3) ห้ามทำดาเมจเพื่อนในปาร์ตี้เดียวกันนอกลานฝึกซ้อม (Party Friendly-Fire Off)
    /// </summary>
    public static bool CanPvpDamage(PlayerCombat attacker, PlayerCombat victim)
    {
        if (attacker == null || victim == null || attacker == victim) return false;
        if (!attacker.IsSpawned || !victim.IsSpawned || attacker.IsDead || victim.IsDead) return false;
        if (!attacker.IsPvpFlagged || !victim.IsPvpFlagged) return false;
        if (SafeZone.IsPlayerInAnySafeZone(attacker) || SafeZone.IsPlayerInAnySafeZone(victim)) return false;

        bool inTrainingSpar = TrainingArenaZone.IsPointInTrainingArena(attacker.transform.position) &&
                              TrainingArenaZone.IsPointInTrainingArena(victim.transform.position);
        if (!inTrainingSpar && attacker.NetworkPartyId != 0 && attacker.NetworkPartyId == victim.NetworkPartyId)
            return false;

        if (!inTrainingSpar && PartyManager.Instance != null && PartyManager.Instance.IsInParty)
        {
            PlayerRef aRef = PartyManager.GetPlayerRef(attacker);
            PlayerRef vRef = PartyManager.GetPlayerRef(victim);
            bool aIn = false, vIn = false;
            var members = PartyManager.Instance.Members;
            for (int i = 0; i < members.Count; i++)
            {
                if (members[i] == aRef) aIn = true;
                if (members[i] == vRef) vIn = true;
            }
            if (aIn && vIn) return false;
        }
        return true;
    }

    /// <summary>กดสลับโหมด PvP (เปิดได้ทันที / ปิดใช้เวลานับถอยหลัง 5 วินาทีนอกเขตปลอดภัยเพื่อกันปิดหนีกลางไฟต์)</summary>
    public void RequestTogglePvpFlag()
    {
        if (!_isSpawned || !IsLocallyControlled || IsDead) return;
        if (!Object.HasStateAuthority) return;

        if (!IsPvpFlagged)
        {
            IsPvpFlagged = true;
            PvpDisableReadyAt = 0f;
            if (TrainingArenaZone.IsPointInTrainingArena(transform.position))
            {
                if (_cachedSkillCtrl == null) _cachedSkillCtrl = GetComponent<PlayerSkillController>();
                _cachedSkillCtrl?.ResetValorForFairPvp();
            }
            GameAudioManager.Play(GameSfxCue.UiClick);
            PlayerStatusHud.Instance?.ShowToast(
                GameLocalization.T("⚔ PvP Mode ENABLED! You can fight other PvP players (Safe Zone still protects).",
                                   "⚔ เปิดโหมด PvP แล้ว! สามารถประลองกับผู้เล่นที่เปิด PvP ได้ (ในเมืองยังปลอดภัย)"),
                new Color(1.0f, 0.34f, 0.24f), 3.4f);
            FloatingDamagePopup.SpawnWarning(transform.position + Vector3.up * 2.2f,
                GameLocalization.T("PVP ON!", "เปิด PVP!"), new Color(1.0f, 0.24f, 0.18f, 1f), isBoss: false);
        }
        else if (PvpDisableReadyAt > 0.1f)
        {
            PvpDisableReadyAt = 0f;
            PlayerStatusHud.Instance?.ShowToast(
                GameLocalization.T("PvP Disable Cancelled — Staying Flagged!", "ยกเลิกการปิด PvP — ยังอยู่ในโหมด PvP ต่อ"),
                new Color(1.0f, 0.56f, 0.22f), 2.2f);
        }
        else if ((IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position)) && (Time.time - LastPvpCombatTime >= 5.0f))
        {
            IsPvpFlagged = false;
            PvpDisableReadyAt = 0f;
            GameAudioManager.Play(GameSfxCue.UiClick);
            PlayerStatusHud.Instance?.ShowToast(
                GameLocalization.T("PvP Mode DISABLED", "ปิดโหมด PvP แล้ว"), UITheme.JadeAccent, 2.4f);
        }
        else
        {
            float sincePvp = Time.time - LastPvpCombatTime;
            float waitSec = sincePvp < 5.0f ? (5.0f + (5.0f - sincePvp)) : 5.0f;
            PvpDisableReadyAt = CurrentSyncedTime + waitSec;
            GameAudioManager.Play(GameSfxCue.UiClick);
            PlayerStatusHud.Instance?.ShowToast(
                GameLocalization.Tf("Disabling PvP in {0}s... (Avoid PvP combat)", "กำลังปิดโหมด PvP ในอีก {0} วินาที...", Mathf.CeilToInt(waitSec)),
                GrimoireTheme.BrassGoldBright, 2.6f);
        }
    }

    private void PollPvpMeleeHitsAuthority()
    {
        if (!_isSpawned || !Object.HasStateAuthority || IsDead || !IsPvpFlagged) return;
        Vector3 origin = transform.position;
        Vector3 fwd = transform.forward; fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
        fwd.Normalize();
        float reach = Mathf.Max(3.65f, maxHitDistance * 0.78f);

        for (int i = 0; i < All.Count; i++)
        {
            PlayerCombat victim = All[i];
            if (!CanPvpDamage(this, victim) || victim.Object == null || !victim.Object.IsValid) continue;

            // วัดระยะจากขอบ Collider จริง (เหมือนการตีมอนสเตอร์) + เช็กจุดปะทะให้ฟัน PvP ลื่นและแม่นยำขึ้น
            Collider victimCol = victim.GetComponent<Collider>();
            Vector3 probeRef = weaponHitbox != null ? weaponHitbox.bounds.center : (origin + fwd * 1.3f + Vector3.up * 1.1f);
            Vector3 closest = victimCol != null ? victimCol.ClosestPoint(probeRef) : (victim.transform.position + Vector3.up * 1.15f);
            Vector3 toVictim = closest - origin;
            if (Mathf.Abs(victim.transform.position.y - origin.y) > 2.8f) continue;
            Vector3 flat = new Vector3(toVictim.x, 0f, toVictim.z);
            float dist = flat.magnitude;
            if (dist > reach) continue;
            Vector3 centerFlat = victim.transform.position - origin; centerFlat.y = 0f;
            float centerDist = centerFlat.magnitude;
            if (centerDist > 1.15f && Vector3.Angle(fwd, centerFlat / centerDist) > 88f) continue;

            NetworkId vid = victim.Object.Id;
            if (_lastPvpSwingHitSeq.TryGetValue(vid, out int lastSeq) && lastSeq == CurrentSequence) continue;
            _lastPvpSwingHitSeq[vid] = CurrentSequence;

            int raw = EvaluateSkillBasedStrike(TotalAttackDamage, CurrentAttackKind, ComboStep, false, false,
                Time.time <= _parryCounterReadyUntil, out bool isCrit, out _, out _);
            int pvpDmg = Mathf.Max(1, Mathf.RoundToInt(raw * 0.60f));
            Vector3 hitDir = centerDist > 0.01f ? (centerFlat / centerDist) : fwd;
            Vector3 hitPt = new Vector3(closest.x, Mathf.Clamp(closest.y, victim.transform.position.y + 0.65f, victim.transform.position.y + 1.65f), closest.z);

            LastPvpCombatTime = Time.time;
            if (PvpDisableReadyAt > 0.1f) PvpDisableReadyAt = 0f;
            _lastCombatActivityTime = Time.time;

            victim.RPC_ReceivePvpDamage(Object.Id, pvpDmg, isCrit, hitPt, hitDir);
            if (IsLocallyControlled)
            {
                GameAudioManager.Play(GameSfxCue.SwordHit);
                CombatHud.NotifyPvpHitFeedback(isCrit);
                TriggerLocalDirectionalHitFeedback(hitDir, isCrit ? 0.055f : 0.036f, isCrit ? 0.26f : 0.15f, 0.12f, isCrit ? -1.6f : 0f);
            }
        }
    }

    private void ApplyArcaneBoltPvpHit(PlayerCombat victim, Vector3 hitPoint, Vector3 hitDir, int sequence, int comboStep, PlayerAttackKind kind)
    {
        if (!_isSpawned || !Object.HasStateAuthority || !CanPvpDamage(this, victim) || victim.Object == null) return;
        NetworkId vid = victim.Object.Id;
        if (_lastPvpSwingHitSeq.TryGetValue(vid, out int lastSeq) && lastSeq == sequence) return;
        _lastPvpSwingHitSeq[vid] = sequence;

        bool isHeavyCast = IsHeavyMageCastKind(kind);
        bool isFinisher = !isHeavyCast && comboStep >= 3;
        float mult = isHeavyCast
            ? ElaraSkillCatalog.HeavyBoltDamageMultiplier
            : (isFinisher ? ElaraSkillCatalog.BasicBoltFinisherMultiplier :
              (comboStep == 2 ? ElaraSkillCatalog.BasicBoltStep2Multiplier : ElaraSkillCatalog.BasicBoltDamageMultiplier));
        int pvpDmg = Mathf.Max(1, Mathf.RoundToInt(TotalAttackDamage * mult * 0.44f));

        LastPvpCombatTime = Time.time;
        if (PvpDisableReadyAt > 0.1f) PvpDisableReadyAt = 0f;
        _lastCombatActivityTime = Time.time;

        bool boltCrit = isFinisher || isHeavyCast;
        victim.RPC_ReceivePvpDamage(Object.Id, pvpDmg, boltCrit, hitPoint, hitDir);
        if (IsLocallyControlled)
        {
            GameAudioManager.Play(GameSfxCue.MageBoltHit);
            CombatHud.NotifyPvpHitFeedback(boltCrit);
            TriggerLocalDirectionalHitFeedback(hitDir, 0f, boltCrit ? 0.14f : 0.08f, 0.09f, 0f);
        }
    }

    private readonly Dictionary<NetworkId, float> _lastPvpDamageTimeByAttacker = new Dictionary<NetworkId, float>();

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_ReceivePvpDamage(NetworkId attackerId, int rawDamage, NetworkBool isCrit, Vector3 hitPoint, Vector3 hitDir, RpcInfo info = default)
    {
        if (!Object.HasStateAuthority || IsDead || Runner == null) return;
        if (!Runner.TryFindObject(attackerId, out NetworkObject atkObj) || atkObj == null) return;
        var attacker = atkObj.GetComponent<PlayerCombat>();
        if (!CanPvpDamage(attacker, this)) return;

        if (info.Source != PlayerRef.None && atkObj.StateAuthority != PlayerRef.None && info.Source != atkObj.StateAuthority)
            return;

        // ป้องกันการยิง Multi-hit PvP รัวเกินจริง (0.10s รองรับสกิลหลายฮิต แต่ยังกันสแปมเฟรมเดียว)
        float now = Time.time;
        if (_lastPvpDamageTimeByAttacker.TryGetValue(attackerId, out float lastPvpHit) && now - lastPvpHit < 0.10f)
            return;
        _lastPvpDamageTimeByAttacker[attackerId] = now;

        Vector3 delta = transform.position - attacker.transform.position;
        if (Mathf.Abs(delta.y) > 6.5f) return;
        delta.y = 0f;
        float maxAllowedDist = attacker.IsMageCaster
            ? (ElaraSkillCatalog.BasicBoltRange + 6.5f)
            : Mathf.Max(7.0f, AureliaSkillCatalog.Skill2MaxLeapDistance + 2.5f);
        if (delta.magnitude > maxAllowedDist) return;

        LastPvpCombatTime = Time.time;
        if (PvpDisableReadyAt > 0.1f) PvpDisableReadyAt = 0f;

        int beforeHp = NetworkHealth;
        int safeDmg = Mathf.Clamp(rawDamage, 1, Mathf.Max(15, Mathf.RoundToInt(attacker.TotalAttackDamage * 2.25f)));
        // PvP Equalizer: ป้องกัน Lv.80 กดตีผู้เล่นเลเวลต่ำกว่าตายในฮิตเดียว (จำกัดเพดานฮิตละไม่เกิน 38% MaxHP + สเกลตามสัดส่วน ATK)
        safeDmg = ComputeEqualizedPvpDamage(safeDmg, attacker.ClampedLevel, ClampedLevel, attacker.TotalAttackDamage, TotalAttackDamage, MaxHealth);
        ApplyIncomingDamageAuthority(safeDmg, attackerNpc: null, allowParryAndBlock: true, explicitAttackerPos: attacker.transform.position);
        int dealt = Mathf.Max(0, beforeHp - NetworkHealth);

        if (dealt > 0)
        {
            // แรงกระแทกเบาๆ ฝั่งเหยื่อให้การปะทะ PvP มีน้ำหนักสมูทใกล้เคียงการตีศัตรู
            var rb = GetComponent<Rigidbody>();
            if (rb != null && !rb.isKinematic)
            {
                Vector3 push = new Vector3(hitDir.x, 0f, hitDir.z);
                if (push.sqrMagnitude > 0.001f)
                    rb.AddForce(push.normalized * (isCrit ? 4.4f : 2.6f), ForceMode.VelocityChange);
            }
            RPC_BroadcastPvpHitVfx(hitPoint, dealt, isCrit);
        }
        else
        {
            // แสดงประกายไฟตอนบล็อก/แพรี่ PvP สำเร็จด้วย (0 ดาเมจแต่รู้สึกถึงการปะทะชัดเจน)
            RPC_BroadcastPvpHitVfx(hitPoint, 0, false);
        }

        if (IsDead && beforeHp > 0)
        {
            PvpDeaths++;
            string killerName = PartyManager.GetDisplayName(attacker);
            string victimName = PartyManager.GetDisplayName(this);
            attacker.RPC_NotifyPvpKill(Object.Id, victimName);
            RPC_BroadcastPvpKillFeed(killerName, victimName);
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BroadcastPvpHitVfx(Vector3 hitPoint, int dealtDamage, NetworkBool isCrit)
    {
        if (dealtDamage <= 0)
        {
            BossVfxFactory.SpawnWeaponClashSparks(hitPoint, new Color(0.92f, 0.96f, 1.0f, 1f), 14);
            FloatingDamagePopup.SpawnWarning(hitPoint + Vector3.up * 0.45f,
                GameLocalization.T("BLOCKED", "บล็อก!"),
                new Color(0.82f, 0.92f, 1.0f, 1f), isBoss: false);
            return;
        }
        BossVfxFactory.SpawnWeaponClashSparks(hitPoint, isCrit ? new Color(1.0f, 0.84f, 0.22f, 1f) : new Color(1.0f, 0.35f, 0.25f, 1f), isCrit ? 26 : 16);
        FloatingDamagePopup.SpawnWarning(hitPoint + Vector3.up * 0.45f,
            isCrit ? $"CRIT -{dealtDamage}" : $"-{dealtDamage}",
            isCrit ? new Color(1.0f, 0.85f, 0.20f, 1f) : new Color(1.0f, 0.32f, 0.25f, 1f), isBoss: false);
    }

    public const float PvpKillCreditCooldownSeconds = 4.0f;
    private readonly Dictionary<int, (float lastAt, int lastDeathCount)> _pvpKillCreditGuard = new Dictionary<int, (float, int)>();

    public bool TryRegisterPvpKillCredit(int victimKey, int victimDeathCount, float nowSeconds)
    {
        if (_pvpKillCreditGuard.TryGetValue(victimKey, out var prev))
        {
            if (victimDeathCount > 0 && victimDeathCount == prev.lastDeathCount)
                return false;
            if (nowSeconds - prev.lastAt < PvpKillCreditCooldownSeconds)
                return false;
        }
        _pvpKillCreditGuard[victimKey] = (nowSeconds, victimDeathCount);
        return true;
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_NotifyPvpKill(NetworkId victimId, NetworkString<_32> victimName, RpcInfo info = default)
    {
        if (!Object.HasStateAuthority || Runner == null) return;
        if (!Runner.TryFindObject(victimId, out NetworkObject vicObj) || vicObj == null) return;
        if (info.Source != PlayerRef.None && vicObj.StateAuthority != PlayerRef.None && info.Source != vicObj.StateAuthority)
            return;
        var victim = vicObj.GetComponent<PlayerCombat>();
        if (victim == null || !victim.IsDead) return;
        if (!TryRegisterPvpKillCredit(victimId.GetHashCode(), victim.PvpDeaths, Time.unscaledTime))
            return;

        PvpKills++;
        if (IsLocallyControlled)
        {
            FloatingDamagePopup.SpawnWarning(transform.position + Vector3.up * 2.4f,
                GameLocalization.Tf("PVP VICTORY! ({0})", "ชนะ PvP! ({0})", victimName.ToString()),
                GrimoireTheme.BrassGoldBright, isBoss: true);
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BroadcastPvpKillFeed(NetworkString<_32> killerName, NetworkString<_32> victimName)
    {
        PlayerStatusHud.Instance?.ShowToast(
            GameLocalization.Tf("⚔ PvP: {0} defeated {1}!", "⚔ PvP: {0} เอาชนะ {1}!", killerName.ToString(), victimName.ToString()),
            new Color(1.0f, 0.38f, 0.24f), 3.6f);
    }

    /// <summary>ซิงก์สถานะโหมด Heroic ของแท่นบูชาบอสจาก Host ไปยังเพื่อนทุกคนในห้อง Co-op</summary>
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BroadcastBossZoneHeroicState(int zoneSignature, NetworkBool heroicEnabled, NetworkString<_32> bossName)
    {
        RPC_BroadcastBossZoneDifficultyTier(zoneSignature, (byte)(heroicEnabled ? 1 : 0), bossName);
    }

    /// <summary>ซิงก์ระดับความยากบอส 3 ขั้น (0=Normal, 1=Heroic, 2=Mythic+ Lv.65-80) จาก Host ไปยังเพื่อนทุกคนในห้อง Co-op</summary>
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BroadcastBossZoneDifficultyTier(int zoneSignature, byte tier, NetworkString<_32> bossName, RpcInfo info = default)
    {
        if (Runner != null && info.Source != PlayerRef.None && Runner.GetMasterClient() != PlayerRef.None && info.Source != Runner.GetMasterClient())
            return;
        int clampedTier = Mathf.Clamp(tier, 0, 2);
        MonsterSpawnZone.ApplyNetworkedDifficultyTier(zoneSignature, clampedTier);
        string nameStr = bossName.ToString();
        string msg = clampedTier switch
        {
            2 => GameLocalization.Tf("{0}: MYTHIC+ ENDGAME (Lv.65-80) ACTIVATED! (x3.05 HP, +120% Gold, 2x Drops)", "{0}: เปิดโหมด MYTHIC+ (Lv.65-80) แล้ว! (เลือด x3.05, ทอง +120%, ดรอป x2)", nameStr),
            1 => GameLocalization.Tf("{0}: HEROIC MODE ACTIVATED! (x1.95 HP, +50% Loot)", "{0}: เปิดโหมด HEROIC แล้ว! (เลือด x1.95, รางวัล +50%)", nameStr),
            _ => GameLocalization.Tf("{0}: Normal Mode Restored.", "{0}: กลับสู่โหมดปกติแล้ว", nameStr)
        };
        Color col = clampedTier == 2 ? new Color(0.86f, 0.36f, 1.0f) : (clampedTier == 1 ? new Color(1.0f, 0.52f, 0.20f) : new Color(0.35f, 0.92f, 0.68f));
        PlayerStatusHud.Instance?.ShowToast(msg, col, 3.0f);
    }

    /// <summary>ซิงก์การอัญเชิญบอสด่วน (150G) จาก Host ไปยังเพื่อนทุกคนในห้อง Co-op พร้อมรีเซ็ตตัวนับเวลาและแสดง VFX</summary>
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BroadcastBossZoneInstantSummon(int zoneSignature, NetworkString<_32> bossName, Vector3 arenaCenter, RpcInfo info = default)
    {
        if (Runner != null && info.Source != PlayerRef.None && Runner.GetMasterClient() != PlayerRef.None && info.Source != Runner.GetMasterClient())
            return;
        MonsterSpawnZone.ApplyNetworkedInstantSummon(zoneSignature);
        if (!IsLocallyControlled && MultiplayerPerformanceManager.ShouldSpawnWorldVfx(arenaCenter, false, isBoss: true))
            BossVfxFactory.SpawnImpactBurst(arenaCenter, 6.5f, new Color(1.0f, 0.64f, 0.20f, 1f), Color.white, 32);
        PlayerStatusHud.Instance?.ShowToast(
            GameLocalization.Tf("{0} has been summoned into the Arena!", "อัญเชิญ {0} เข้าสู่ลานประลองแล้ว!", bossName.ToString()),
            GrimoireTheme.BrassGoldBright, 3.0f);
    }
}
