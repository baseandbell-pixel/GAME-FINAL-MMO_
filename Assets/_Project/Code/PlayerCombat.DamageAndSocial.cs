using System;
using System.Collections;
using System.Collections.Generic;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

/// <summary>
/// Partial class of PlayerCombat: health, defense, timed parry, block stamina drain, co-op revive, party, shared potions and gizmos. Pure cut-and-move preserving GUID 100%.
/// </summary>
public partial class PlayerCombat
{
    // ------------------------------------------------------------------ 5. health, defense, timed parry & block stamina drain

    [Rpc(RpcSources.StateAuthority, RpcTargets.StateAuthority)]
    public void RPC_TakeDamage(int damage)
    {
        ApplyIncomingDamageAuthority(damage, attackerNpc: null);
    }

    // (ระบบ PvP Flag, PvP Equalizer, Kill Feed และ Boss Altar RPCs ถูกแยกไปไว้ที่ PlayerCombat.Pvp.cs เพื่อความเป็นระเบียบ)

    private float _lastStatusDotDamageAt = -100f;

    /// <summary>รับดาเมจต่อเนื่องจากสถานะผิดปกติ (Burn / Curse DoT) โดยตรวจแหล่งที่มา + ระยะ + คูลดาวน์ และไม่ให้กด Parry/Block กันพิษ/ไฟของตัวเอง</summary>
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_ReceiveStatusDotDamage(NetworkId sourceNpcId, int damage, RpcInfo info = default)
    {
        if (!Object.HasStateAuthority || IsDead || damage <= 0) return;
        if (Time.time - _lastStatusDotDamageAt < 0.65f) return;

        // ตรวจสอบว่า sourceNpcId เป็นศัตรูที่ยังมีชีวิตอยู่ เจ้าของถูกต้อง และอยู่ในระยะต่อสู้จริง (กันการยิง RPC หลอกข้ามแมปหรือแกล้งเพื่อน)
        if (!sourceNpcId.IsValid || Runner == null || !Runner.TryFindObject(sourceNpcId, out NetworkObject npcObj) || npcObj == null)
            return;
        if (!IsValidNpcDamageSource(info.Source, npcObj.StateAuthority, Object.StateAuthority))
            return;
        var npc = npcObj.GetComponent<EnemyNPC>();
        if (npc == null || !npc.IsSpawned || !npc.IsAlive) return;
        Vector3 delta = npc.transform.position - transform.position;
        delta.y = 0f;
        float maxRange = npc.IsBoss ? 42f : 22f;
        if (delta.magnitude > maxRange) return;

        int cappedDot = Mathf.Clamp(damage, 1, Mathf.Max(15, Mathf.RoundToInt(npc.AttackDamage * 0.55f)));
        _lastStatusDotDamageAt = Time.time;
        ApplyIncomingDamageAuthority(cappedDot, attackerNpc: null, allowParryAndBlock: false);
    }

    /// <summary>
    /// ประมวลผลดาเมจขาเข้าฝั่ง State Authority: ตรวจสอบ i-frame, Perfect Parry (ด้านหน้าเท่านั้น), Sustained Block, Defense และสถานะตาย
    /// </summary>
    private void ApplyIncomingDamageAuthority(int damage, EnemyNPC attackerNpc, bool allowParryAndBlock = true, Vector3? explicitAttackerPos = null)
    {
        if (!Object.HasStateAuthority) return;
        if (GmGodMode) return;
        if (IsDead || IsDodging || IsSkillInvulnerable || Time.time < _reviveInvulnerableUntil) return;
        if (IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position)) return;

        _lastCombatActivityTime = Time.time;
        damage = Mathf.Clamp(damage, 0, maxDamagePerHit);
        int rawIncomingForGuard = damage;

        bool facingAttackerForGuard = true;
        Vector3? attackerPos = attackerNpc != null ? (Vector3?)attackerNpc.transform.position : explicitAttackerPos;
        if (allowParryAndBlock && attackerPos.HasValue)
        {
            Vector3 toAtk = attackerPos.Value - transform.position;
            toAtk.y = 0f;
            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            if (toAtk.sqrMagnitude > 0.25f && fwd.sqrMagnitude > 0.001f)
                facingAttackerForGuard = Vector3.Angle(fwd.normalized, toAtk.normalized) <= 95f;
        }

        // 1. ตรวจสอบ Perfect Parry ก่อน (กด [F] ปัดป้องด้านหน้าทันเวลา -> ดาเมจ 0 + ฟื้นโล่ +25% + Stagger ศัตรู! ห้าม Parry ดาเมจ DoT)
        if (allowParryAndBlock && facingAttackerForGuard && IsBlocking && !IsGuardBroken && NetworkGuardDurability > 0.5f && (Time.time - _blockStartedTime <= parryWindowSeconds))
        {
            // ฟื้นฟูความคงทนโล่ +25% และโบนัส Stamina เล็กน้อยเมื่อปัดป้องสมบูรณ์!
            NetworkGuardDurability = Mathf.Min(MaxGuardDurability, NetworkGuardDurability + MaxGuardDurability * 0.25f);
            if (parryStaminaReward > 0f)
            {
                NetworkStamina = Mathf.Min(MaxStamina, NetworkStamina + parryStaminaReward);
                IsStaminaExhausted = false;
                _sprintExhaustedCooldown = false;
            }
            // รีเซ็ตคูลดาวน์ Parry สั้นลงเมื่อปัดป้องสำเร็จ และเปิดหน้าต่าง Counter-Slash CRIT (3.5 วินาที)
            _nextParryReadyTime = Time.time + 0.15f;
            _parryCounterReadyUntil = Time.time + parryCounterWindowSeconds;

            NetworkId attackerNetId = (attackerNpc != null && attackerNpc.Object != null && attackerNpc.Object.IsValid)
                ? attackerNpc.Object.Id
                : default;
            RPC_BroadcastParrySuccess(attackerNetId);

            if (attackerNpc != null && attackerNpc.IsAlive)
            {
                float distToAttacker = Vector3.Distance(transform.position, attackerNpc.transform.position);
                bool canStagger = !attackerNpc.IsBoss || distToAttacker <= 7.5f;
                if (canStagger)
                {
                    float staggerDur = attackerNpc.IsBoss ? parryBossStaggerDuration : parryEnemyStaggerDuration;
                    attackerNpc.RPC_ApplyParryStagger(staggerDur);
                }
            }

            Debug.Log($"[PlayerCombat] PERFECT PARRY! Blocked {damage} dmg cleanly (0 Guard Durability lost) from {(attackerNpc != null ? attackerNpc.name : "attacker")}.");
            return;
        }

        // 2. หักค่าป้องกันจากอุปกรณ์สวมใส่ (Armor / Shield / Pants) และบัฟ Solar Bastion [C] (-35% DMG)
        if (TotalDefense > 0)
            damage = Mathf.Max(1, damage - TotalDefense);
        if (IsSolarBastionActive)
            damage = Mathf.Max(1, Mathf.RoundToInt(damage * 0.65f));

        // 3. ตั้งการ์ดป้องกันปกติสไตล์ Where Winds Meet (ใช้ความคงทนโล่แยกตาม Tier — ป้องกันเฉพาะด้านหน้าและไม่ใช่ดาเมจ DoT)
        if (allowParryAndBlock && facingAttackerForGuard && IsBlocking && !IsGuardBroken && NetworkGuardDurability > 0.5f)
        {
            float mitigation = EffectiveBlockDamageReduction;
            damage = Mathf.Max(1, Mathf.RoundToInt(damage * (1f - mitigation)));

            // คำนวณแรงกระแทกที่หักความคงทนโล่ตามความแรงท่าโจมตี (บอสตีหนักกว่ามอนปกติ 1.30x)
            float bossImpactMult = (attackerNpc != null && attackerNpc.IsSpawned && attackerNpc.Object != null && attackerNpc.Object.IsValid && attackerNpc.IsBoss) ? 1.30f : 1.0f;
            float blockSkillMult = Mathf.Clamp(SkillBlockStaminaMultiplier, 0.5f, 1f);
            float guardCost = Mathf.Clamp(rawIncomingForGuard * 1.15f, 14f, 68f) * bossImpactMult * EndStaminaCostMultiplier * blockSkillMult;

            NetworkGuardDurability = Mathf.Max(0f, NetworkGuardDurability - guardCost);
            _nextGuardRegenTime = Time.time + 1.15f;

            if (NetworkGuardDurability <= 0.01f)
            {
                IsGuardBroken = true;
                _nextGuardRegenTime = Time.time + 2.20f;
                IsBlocking = false;
                _blockStartedTime = -100f;
                _localBlockingSent = false;
                if (_capsule != null) _capsule.SpeedMultiplier = 1f;
                UpdateBlockVfxVisual(false);
                RPC_BroadcastBlocking(false);
                RPC_BroadcastGuardBreak();
                Debug.Log($"[PlayerCombat] Guard BROKEN! Shield Tier {NetworkShieldTier} durability depleted ({guardCost:0.0} impact).");
            }
            else
            {
                // เล่นอนิเมชันรับแรงปะทะขณะตั้งการ์ด (Block Hit) บนทุกเครื่อง
                RPC_BroadcastBlockHit(damage);
            }
        }
        if (damage <= 0) return;

        NetworkHealth = Mathf.Max(0, NetworkHealth - damage);

        if (NetworkHealth <= 0 && respawnDelaySeconds > 0f && _respawnRoutine == null)
            _respawnRoutine = StartCoroutine(RespawnRoutine());
    }

    private float _reviveInvulnerableUntil = -100f;
    private const float CoopDownedReviveWindowSeconds = 15f;

    private bool HasLivingAllyInRoom()
    {
        for (int i = 0; i < All.Count; i++)
        {
            var other = All[i];
            if (other != null && other != this && other.IsSpawned && !other.IsDead &&
                (PartyManager.AreSamePartyAllies(this, other) || !(IsPvpFlagged && other.IsPvpFlagged)))
                return true;
        }
        return false;
    }

    private IEnumerator RespawnRoutine()
    {
        bool coopMode = HasLivingAllyInRoom();
        float waitDur = coopMode ? CoopDownedReviveWindowSeconds : respawnDelaySeconds;

        if (IsLocallyControlled && coopMode)
        {
            PlayerStatusHud.Instance?.ShowToast(
                $"DOWNED! Allies can [Hold G] to Revive you ({waitDur:0}s)  |  Press [R] to Respawn now",
                new Color(1f, 0.42f, 0.30f),
                5.0f);
        }

        float elapsed = 0f;
        while (elapsed < waitDur)
        {
            // หากเพื่อนชุบชีวิตสำเร็จระหว่างรอ ให้หยุดการเกิดใหม่ทันที
            if (!_isSpawned || !IsDead)
            {
                _respawnRoutine = null;
                yield break;
            }
            if (IsLocallyControlled && coopMode && elapsed >= 1.5f)
            {
                var kb = Keyboard.current;
                if (kb != null && kb.rKey.wasPressedThisFrame && !GameplayInput.IsBlocked)
                    break;
            }
            elapsed += Time.deltaTime;
            yield return null;
        }

        _respawnRoutine = null;
        if (!_isSpawned || !Object.HasStateAuthority || !IsDead) yield break;

        TeleportToSpawn();
        _lastHitSequenceByAttacker.Clear();
        NetworkStamina = MaxStamina;
        IsStaminaExhausted = false;
        _sprintExhaustedCooldown = false;
        NetworkGuardDurability = MaxGuardDurability;
        IsGuardBroken = false;
        _attackActionLockUntil = -100f;
        NetworkBastionUntil = -100f;
        IsPvpFlagged = false;
        PvpDisableReadyAt = 0f;
        _reviveInvulnerableUntil = Time.time + 3.5f;
        NetworkHealth = MaxHealth;
    }

    private void TeleportToSpawn()
    {
        Vector3 fallbackSafe = SafeZone.Instance != null ? SafeZone.Instance.ReconnectSpawnPosition : _spawnPosition;
        // หากผู้เล่นปลดล็อกหินเทเลพอร์ตใกล้จุดตายไว้แล้ว ให้เกิดที่หินใกล้สุดแทนการเดินไกลจากเมือง
        Vector3 dest = TeleportWaystone.ResolveBestRespawnPosition(transform.position, fallbackSafe);
        TeleportTo(dest, bypassCooldown: true);
    }

    /// <summary>
    /// รับคำสั่งชุบชีวิตกลางไฟต์จากเพื่อนร่วมห้อง (กด [G] ค้าง 2.5 วินาที) -> ฟื้นตรงจุดเดิม 50% HP + 100% Stamina + อมตะสั้น 2.5 วิ
    /// ตรวจสอบระยะประชิดและสถานะมีชีวิตของผู้ชุบฝั่ง Authority เพื่อป้องกันการยิง RPC ชุบข้ามแมป
    /// </summary>
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_ReviveByAlly(NetworkString<_32> rescuerName, RpcInfo info = default)
    {
        if (!_isSpawned || !Object.HasStateAuthority || !IsDead) return;

        // ตรวจสอบว่าผู้ส่งคำสั่งชุบยังมีชีวิต อยู่ใกล้ตัวจริง (เผื่อ Lag 7.0m) และไม่ใช่ศัตรู PvP
        if (info.Source != PlayerRef.None)
        {
            PlayerCombat rescuer = PartyManager.FindCombatByRef(info.Source);
            if (!CanAllyRevive(rescuer, this)) return;
            Vector3 diff = rescuer.transform.position - transform.position;
            diff.y = 0f;
            if (diff.magnitude > 7.0f) return;
        }

        if (_respawnRoutine != null)
        {
            StopCoroutine(_respawnRoutine);
            _respawnRoutine = null;
        }

        _lastHitSequenceByAttacker.Clear();
        NetworkStamina = MaxStamina;
        IsStaminaExhausted = false;
        _sprintExhaustedCooldown = false;
        NetworkGuardDurability = MaxGuardDurability;
        IsGuardBroken = false;
        _attackActionLockUntil = -100f;
        NetworkBastionUntil = -100f;
        _reviveInvulnerableUntil = Time.time + 2.5f;
        NetworkHealth = Mathf.Max(1, Mathf.RoundToInt(MaxHealth * 0.50f));

        string helper = rescuerName.ToString();
        if (IsLocallyControlled)
        {
            PlayerStatusHud.Instance?.ShowToast(
                $"Revived by {(string.IsNullOrEmpty(helper) ? "Ally" : helper)}! (50% HP restored)",
                new Color(0.32f, 0.98f, 0.72f),
                3.0f);
        }
        Debug.Log($"[PlayerCombat] {name} revived on-spot by '{helper}' at {NetworkHealth}/{MaxHealth} HP.");
    }

    /// <summary>
    /// ส่งสัญญาณระบบปาร์ตี้ (Invite / Accept / Decline / Leave / SyncMember / Kick / Promote) ข้ามเครื่องผ่าน Photon Fusion Shared Mode
    /// </summary>
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_PartySignal(int actionType, int partyId, PlayerRef senderRef, NetworkString<_32> senderName, RpcInfo info = default)
    {
        if (!_isSpawned || !Object.HasStateAuthority) return;
        var action = (PartySignalAction)actionType;
        if (info.Source != PlayerRef.None)
        {
            if (action == PartySignalAction.Kick ||
                action == PartySignalAction.PromoteLeader ||
                action == PartySignalAction.SyncMember)
            {
                if (PartyManager.Instance != null && PartyManager.Instance.IsInParty &&
                    PartyManager.Instance.PartyLeader != PlayerRef.None &&
                    info.Source != PartyManager.Instance.PartyLeader)
                    return;
            }
            else if (senderRef != PlayerRef.None && info.Source != senderRef)
            {
                return;
            }
        }
        PartyManager.EnsureExists().HandleNetworkSignal(action, partyId, senderRef, senderName.ToString());
    }

    /// <summary>
    /// ส่งข้อความแชทหรือ Quick Ping ถึงผู้เล่นทุกคนในห้องผ่าน Photon Fusion Shared Mode
    /// (ใช้ NetworkString&lt;_64&gt; ขนาด 264 ไบต์ เพื่อให้ต่ำกว่าเพดาน RPC 512 ไบต์ของ Fusion 2 เสมอ)
    /// </summary>
    [Rpc(RpcSources.InputAuthority, RpcTargets.All)]
    public void RPC_BroadcastCoopChat(NetworkString<_64> message, int channelType)
    {
        if (!_isSpawned) return;
        string sender = PartyManager.GetDisplayName(this);
        CoopChatUI.ReceiveNetworkMessage(sender, message.ToString(), channelType, Object.StateAuthority);
    }

    /// <summary>
    /// ประกาศโชว์ความสำเร็จให้เพื่อนทุกคนในห้อง Co-op เห็นเมื่อจับปลาหายาก (Rare / Epic / Legendary)
    /// </summary>
    [Rpc(RpcSources.InputAuthority | RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BroadcastFishingCatch(NetworkString<_64> fishTitle, float weightKg, int rarityIdx)
    {
        if (!_isSpawned) return;
        string angler = PartyManager.GetDisplayName(this);
        string rawIdOrTitle = fishTitle.ToString();
        FishSpeciesDef def = FishingCatalog.GetFish(rawIdOrTitle);
        string fishName = def != null ? GameLocalization.T(def.nameEn, def.nameTh) : rawIdOrTitle;
        FishRarity rar = (FishRarity)Mathf.Clamp(rarityIdx, 0, 4);
        Color col = FishingCatalog.GetRarityColor(rar);
        string rLbl = FishingCatalog.GetRarityLabel(rar);

        string line = GameLocalization.Tf(
            "[{0}] Caught {1} ({2:0.00} kg)!",
            "[{0}] ตกได้ {1} ({2:0.00} กก.)!",
            rLbl, fishName, weightKg);

        CoopChatUI.ReceiveNetworkMessage(angler, line, 0, Object.StateAuthority);
        FishingController.RecordCoopRoomCatch(angler, fishName, weightKg, rar, def != null ? def.fishId : null);
        if (!IsLocallyControlled)
        {
            PlayerStatusHud.Instance?.ShowToast($"★ {angler}: {line}", col, 3.6f);
        }
    }

    public enum SharedPotionRejectReason : byte
    {
        None = 0,
        TargetDead = 1,
        TargetFullHp = 2,
        OutOfRange = 3,
        NotInParty = 4,
        SenderDead = 5
    }

    /// <summary>
    /// รับยาฟื้นพลังชีวิต (Healing Potion) ที่เพื่อนร่วมปาร์ตี้แบ่งปันให้จากระยะใกล้ (<= 20m) บนฝั่ง StateAuthority
    /// หากรับไม่สำเร็จ (เลือดเต็ม / ล้ม / เกินระยะ / หลุดปาร์ตี้) จะยิง RPC คืนยาให้ผู้ส่งอัตโนมัติ
    /// </summary>
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_ReceiveSharedPotion(NetworkString<_32> senderName, int healAmount, RpcInfo info = default)
    {
        if (!_isSpawned || !Object.HasStateAuthority) return;

        PlayerCombat sender = info.Source != PlayerRef.None ? PartyManager.FindCombatByRef(info.Source) : null;
        if (Runner != null && Runner.IsRunning && sender == null) return;

        if (IsDead)
        {
            SendSharedPotionRefund(sender, SharedPotionRejectReason.TargetDead);
            return;
        }
        if (NetworkHealth >= MaxHealth)
        {
            SendSharedPotionRefund(sender, SharedPotionRejectReason.TargetFullHp);
            return;
        }
        if (sender != null)
        {
            if (sender.IsDead)
            {
                SendSharedPotionRefund(sender, SharedPotionRejectReason.SenderDead);
                return;
            }
            Vector3 delta = sender.transform.position - transform.position;
            delta.y = 0f;
            if (delta.magnitude > 20f)
            {
                SendSharedPotionRefund(sender, SharedPotionRejectReason.OutOfRange);
                return;
            }
            bool sameParty = (NetworkPartyId != 0 && sender.NetworkPartyId == NetworkPartyId) ||
                             (PartyManager.Instance != null && PartyManager.Instance.IsInParty && PartyManager.Instance.IsPartyMember(info.Source));
            if (!sameParty)
            {
                SendSharedPotionRefund(sender, SharedPotionRejectReason.NotInParty);
                return;
            }
        }

        int healed = Mathf.Clamp(healAmount, 15, Mathf.Max(40, MaxHealth));
        HealSelf(healed);
        GameAudioManager.Play(GameSfxCue.ShopBuy);
        string from = string.IsNullOrWhiteSpace(senderName.ToString()) ? "Ally" : senderName.ToString();
        PlayerStatusHud.Instance?.ShowToast(
            GameLocalization.Tf("♥ {0} shared a Healing Potion with you! (+{1} HP)", "♥ {0} แบ่งยาฟื้นพลังให้คุณ! (+{1} HP)", from, healed),
            new Color(0.35f, 0.96f, 0.65f), 2.8f);
    }

    private void SendSharedPotionRefund(PlayerCombat sender, SharedPotionRejectReason reason)
    {
        if (sender == null || !sender.IsSpawned) return;
        sender.RPC_RefundSharedPotion(PartyManager.GetDisplayName(this), (byte)reason);
    }

    /// <summary>
    /// คืน Healing Potion 1 ขวดให้ผู้ส่งเมื่อเพื่อนรับยาไม่สำเร็จ (ตรวจตั๋ว pending share เพื่อกันการปั๊มยา)
    /// </summary>
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_RefundSharedPotion(NetworkString<_32> allyName, byte reasonCode, RpcInfo info = default)
    {
        if (!_isSpawned || !Object.HasStateAuthority || !IsLocallyControlled) return;
        if (info.Source == PlayerRef.None) return;

        var inv = InventoryManager.Local;
        if (inv == null || !inv.TryRefundSharedPotionFromAlly(info.Source.RawEncoded))
            return;
        RecordLocalSupportAction(-1);

        string who = string.IsNullOrWhiteSpace(allyName.ToString()) ? GameLocalization.T("your ally", "เพื่อน") : allyName.ToString();
        string reasonText = (SharedPotionRejectReason)reasonCode switch
        {
            SharedPotionRejectReason.TargetFullHp => GameLocalization.Tf("↩ Returned Healing Potion — {0}'s HP is already full.", "↩ คืนยาฟื้นพลังแล้ว — เลือดของ {0} เต็มอยู่แล้ว", who),
            SharedPotionRejectReason.TargetDead => GameLocalization.Tf("↩ Returned Healing Potion — {0} went down.", "↩ คืนยาฟื้นพลังแล้ว — {0} ล้มลงก่อนได้รับยา", who),
            SharedPotionRejectReason.OutOfRange => GameLocalization.Tf("↩ Returned Healing Potion — {0} moved out of range (20m).", "↩ คืนยาฟื้นพลังแล้ว — {0} อยู่นอกระยะ 20 ม.", who),
            SharedPotionRejectReason.NotInParty => GameLocalization.T("↩ Returned Healing Potion — no longer in the same party.", "↩ คืนยาฟื้นพลังแล้ว — ไม่ได้อยู่ในปาร์ตี้เดียวกัน"),
            _ => GameLocalization.T("↩ Returned Healing Potion — share could not complete.", "↩ คืนยาฟื้นพลังแล้ว — ไม่สามารถส่งยาให้เพื่อนได้")
        };
        PlayerStatusHud.Instance?.ShowToast(reasonText, new Color(0.95f, 0.82f, 0.42f), 2.8f);
    }

    public bool TeleportTo(Vector3 targetPosition, bool bypassCooldown = false)
    {
        if (_capsule != null)
        {
            return _capsule.TeleportCharacter(targetPosition, bypassCooldown);
        }
        if (_rb != null && !_rb.isKinematic)
        {
            _rb.position = targetPosition;
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
        }
        transform.position = targetPosition;
        Physics.SyncTransforms();
        if (_networkTransform != null) _networkTransform.Teleport(targetPosition, transform.rotation);
        return true;
    }

    private void OnHealthChanged()
    {
        ApplyHealthState(forceNotify: false);
    }

    private void ApplyHealthState(bool forceNotify)
    {
        if (!_isSpawned) return;

        int health = NetworkHealth;
        bool dead = health <= 0;

        if (!forceNotify && health < _lastHealthValue && !dead)
        {
            if (!(IsSkillCasting && HasSkillLightPoise))
                _animationDriver?.PlayHitReaction();
            if (enableCameraShake && IsLocallyControlled)
                PlayerFollowCamera.ShakeActive(0.13f, 0.11f);
        }
        _lastHealthValue = health;

        HealthChanged?.Invoke(health, MaxHealth);

        if (!forceNotify && dead == _lastDeadState) return;
        _lastDeadState = dead;

        if (_capsule != null)
        {
            _capsule.MovementLocked = dead;
            if (dead) _capsule.SpeedMultiplier = 1f;
        }

        if (dead)
        {
            if (Object.HasStateAuthority)
            {
                if (IsBlocking) IsBlocking = false;
                if (IsWeaponDrawn) IsWeaponDrawn = false;
            }
            _parryCounterReadyUntil = -100f;
            UpdateBlockVfxVisual(false);
            if (_hitWindowRoutine != null) { StopCoroutine(_hitWindowRoutine); _hitWindowRoutine = null; }
            CloseHitWindow();
            _bufferedUntil = -1f;
            GetComponent<PlayerSkillController>()?.ForceCancelActiveCast("Player Died");
        }

        // ในโหมด Co-op คงการมองเห็นตัวละครที่ล้มอยู่กับพื้นไว้เพื่อให้เพื่อนมองเห็นและเดินมากด [G] ค้างชุบชีวิตได้
        if (_capsule != null) _capsule.SetBodyVisible(!dead || HasLivingAllyInRoom());
        _animationDriver?.SetDead(dead);

        DeathStateChanged?.Invoke(dead);
    }

    // ------------------------------------------------------------------ debug

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    private void OnGUI()
    {
        if (!showDebugHud || !_isSpawned || !IsLocallyControlled) return;

        float cd = Mathf.Max(0f, _nextLocalAttackTime - Time.time);
        GUI.Box(new Rect(10f, 10f, 310f, 96f), GUIContent.none);
        string lvDisplay = IsMaxLevel
            ? $"Lv.{MaxLevel} (MAX)"
            : $"Lv.{NetworkLevel} (EXP {NetworkExperience}/{ExpToNextLevel})";
        GUI.Label(new Rect(18f, 14f, 296f, 88f),
            $"{lvDisplay}  StatPts: {NetworkUnspentStatPoints}\n" +
            $"HP {NetworkHealth}/{MaxHealth}   STA {NetworkStamina:0}/{MaxStamina:0}   ATK {TotalAttackDamage}   DEF {TotalDefense}\n" +
            $"STR {StatPointsSTR}  VIT {StatPointsVIT}  END {StatPointsEND}  AGI {StatPointsAGI}  |  {(IsInCombat ? "IN COMBAT" : "COMBAT READY")}\n" +
            $"Cooldown {cd:0.00}s   Combo {ComboStep}   Block {(IsBlocking ? "ON" : "off")}");
    }

    private void OnDrawGizmosSelected()
    {
        if (weaponHitbox == null) return;
        Gizmos.color = IsHitWindowOpen ? Color.red : new Color(1f, 0.6f, 0f, 0.6f);
        Gizmos.matrix = weaponHitbox.transform.localToWorldMatrix;
        if (weaponHitbox is SphereCollider s) Gizmos.DrawWireSphere(s.center, s.radius);
        else if (weaponHitbox is BoxCollider bx) Gizmos.DrawWireCube(bx.center, bx.size);
    }
#endif
}
