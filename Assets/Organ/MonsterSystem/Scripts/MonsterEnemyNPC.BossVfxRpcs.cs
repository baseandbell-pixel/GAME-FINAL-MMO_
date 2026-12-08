using System.Collections;
using Fusion;
using UnityEngine;

/// <summary>
/// ส่วนย่อยของ MonsterEnemyNPC สำหรับ Boss Awakening / Intro / Signature Status &amp; Support RPCs
/// แยกด้วย partial class เพื่อคง Prefab/Scene GUID เดิม 100%
/// </summary>
public partial class MonsterEnemyNPC
{
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossEnrageFeedback()
    {
        animatorBridge?.SetPersistentEnrageGlow(true);
        animatorBridge?.SetSpeedScale(1.18f);
        Color accent = GetBossSkillVfxColor();
        FloatingDamagePopup.SpawnWarning(GetOverheadPopupPosition(), "PHASE II — AWAKENED!", accent, isBoss: IsBoss);
        Vector3 floorPos = new Vector3(transform.position.x, transform.position.y - GetGroundPivotHeight(), transform.position.z);
        float h = animatorBridge?.Config != null ? animatorBridge.Config.targetWorldHeight : 4.0f;
        BossVfxFactory.SpawnPhase2AwakeningBurst(floorPos, accent, h);
        TriggerLocalBossCameraShake(0.45f, 0.42f, 3.2f);
        if (CombatHud.IsWithinCombatVisualRange(transform.position, true))
        {
            string bName = animatorBridge?.Config != null && !string.IsNullOrWhiteSpace(animatorBridge.Config.monsterName)
                ? animatorBridge.Config.monsterName : gameObject.name;
            BossStatusEffectController.ShowCinematicBannerLocal(
                GameLocalization.T("PHASE II  —  AWAKENED", "เฟส 2  —  ปลดปล่อยพลัง!"),
                bName, accent, 2.8f);
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossIntroRoar()
    {
        animatorBridge?.StartSkillCast(0);
        Color accent = GetBossSkillVfxColor();
        Vector3 floorPos = new Vector3(transform.position.x, transform.position.y - GetGroundPivotHeight(), transform.position.z);
        BossVfxFactory.SpawnIntroRoarRipple(floorPos, accent, 7.5f);
        BossVfxFactory.SpawnFootstepDust(floorPos, 1.5f, accent);
        TriggerLocalBossCameraShake(0.32f, 0.34f, 2.0f);
        if (CombatHud.IsWithinCombatVisualRange(transform.position, true))
        {
            string title = string.IsNullOrWhiteSpace(BossDisplayTitle) ? gameObject.name : BossDisplayTitle;
            int bTier = Mathf.Max(BossDifficultyTierNet, IsHeroicNet ? 1 : 0);
            if (bTier >= 2) title = "[MYTHIC+] " + title;
            else if (bTier == 1) title = "[HEROIC] " + title;
            BossStatusEffectController.ShowBossIntroBanner(title, GetBossIntroSubtitleHint(), accent);
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossSingularityPullVfx(Vector3 floorCenter, float radius, float duration)
    {
        animatorBridge?.StartSkillCast(0);
        Color accent = GetBossSkillVfxColor();
        PushBossCastBarUi("SOUL SINGULARITY (PHASE II)", duration);
        FloatingDamagePopup.SpawnWarning(GetOverheadPopupPosition() + Vector3.up * 0.6f, "SOUL VORTEX!", accent, isBoss: IsBoss);
        BossVfxFactory.SpawnSoulSingularityVortex(floorCenter, radius, accent, duration);
        if (_slamVfxRoutine != null) StopCoroutine(_slamVfxRoutine);
        _slamVfxRoutine = StartCoroutine(BossColoredDiscTelegraphVfxRoutine(floorCenter, 9.5f, duration, accent));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossSkyDiveVisual(Vector3 dropCenter, float radius, float hoverDuration)
    {
        animatorBridge?.StartSkillCast(0);
        Color accent = GetBossSkillVfxColor();
        PushBossCastBarUi("SKYFIRE DIVE BOMB (PHASE II)", hoverDuration);
        FloatingDamagePopup.SpawnWarning(GetOverheadPopupPosition() + Vector3.up * 0.7f, "SKYFIRE DIVE!", accent, isBoss: IsBoss);
        if (_slamVfxRoutine != null) StopCoroutine(_slamVfxRoutine);
        _slamVfxRoutine = StartCoroutine(BossSkyDiveAnimationRoutine(dropCenter, radius, hoverDuration, accent));
    }

    private IEnumerator BossSkyDiveAnimationRoutine(Vector3 dropCenter, float radius, float hoverDuration, Color accent)
    {
        StartCoroutine(BossColoredDiscTelegraphVfxRoutine(dropCenter, radius, hoverDuration, accent, clearRoutineHandle: false));
        Transform vis = animatorBridge != null ? animatorBridge.VisualRoot : null;
        if (vis == null) yield break;

        Vector3 startLocal = _hasSkyDiveVisualStart ? _skyDiveVisualStartLocalPos : vis.localPosition;
        _skyDiveVisualStartLocalPos = startLocal;
        _hasSkyDiveVisualStart = true;
        float liftLocal = 5.2f / Mathf.Max(0.01f, Mathf.Abs(transform.lossyScale.y));
        float ascendDur = hoverDuration * 0.42f;
        float diveDur = hoverDuration * 0.22f;
        float holdDur = Mathf.Max(0.05f, hoverDuration - ascendDur - diveDur);

        float t = 0f;
        while (t < ascendDur && vis != null)
        {
            t += Time.deltaTime;
            float u = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / ascendDur));
            vis.localPosition = startLocal + Vector3.up * (liftLocal * u);
            yield return null;
        }
        yield return new WaitForSeconds(holdDur);
        t = 0f;
        while (t < diveDur && vis != null)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / diveDur);
            vis.localPosition = startLocal + Vector3.up * (liftLocal * (1f - u * u));
            yield return null;
        }
        if (vis != null) vis.localPosition = startLocal;
        _hasSkyDiveVisualStart = false;
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_ApplyBossStatusOrImpulse(
        [RpcTarget] PlayerRef targetPlayer, byte statusType, float duration, int dmgPerTick,
        Vector3 impulseVec, float impulseStrength, byte impulseMode)
    {
        if (Runner == null) return;
        if (targetPlayer != PlayerRef.None && Runner.LocalPlayer != targetPlayer) return;
        var local = PlayerCombat.Local;
        if (local == null || !local.IsSpawned || local.IsDead) return;
        var ctrl = BossStatusEffectController.EnsureFor(local);
        if (ctrl == null) return;

        if (statusType != 0 && duration > 0.1f)
            ctrl.ApplyStatus((BossStatusType)statusType, duration, dmgPerTick, Object.Id);

        if (impulseMode == 1 && impulseStrength > 0.1f)
            ctrl.ApplySafeKnockback(impulseVec, impulseStrength);
        else if (impulseMode == 2 && impulseStrength > 0.1f)
            ctrl.ApplyGentleVortexPull(impulseVec, impulseStrength, 1.35f);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_MonsterRangedShot(Vector3 origin, Vector3 aimPos, Color color)
    {
        animatorBridge?.TriggerAttack(0);
        if (CombatHud.IsWithinCombatVisualRange(transform.position, false))
            StartCoroutine(BossVfxFactory.FlyTrailProjectileRoutine(origin, aimPos, color, 13.5f, 0.75f));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_MonsterSupportHealBeam(NetworkId allyId, float duration)
    {
        animatorBridge?.StartSkillCast(0);
        FloatingDamagePopup.SpawnWarning(GetOverheadPopupPosition(), "HEALING ALLY!", new Color(0.28f, 1.0f, 0.56f, 1f), isBoss: false);
        if (!CombatHud.IsWithinCombatVisualRange(transform.position, false)) return;

        Transform allyTr = null;
        for (int i = 0; i < All.Count; i++)
        {
            if (All[i] != null && All[i].Object != null && All[i].Object.Id == allyId)
            {
                allyTr = All[i].transform;
                break;
            }
        }
        if (allyTr != null)
            StartCoroutine(BossVfxFactory.SupportHealBeamRoutine(transform, allyTr, duration));
    }
}
