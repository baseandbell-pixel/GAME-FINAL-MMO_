using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Fusion;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Partial class of MonsterEnemyNPC: shared-material combat VFX, optional 3D audio, targeting/movement grounding and arena gimmicks. Pure cut-and-move preserving GUID 100%.
/// </summary>
public partial class MonsterEnemyNPC
{
    // ------------------------------------------------------------------ Shared-Material Combat VFX (Guard + Stun + Parry + Boss Slam)

    private static void EnsureSharedVfxMaterials()
    {
        if (s_guardBarrierMat != null && s_guardRingMat != null && s_stunOrbMat != null &&
            s_parryGlintMat != null && s_bruteTelegraphMat != null &&
            s_slamOuterRingMat != null && s_slamInnerFillMat != null) return;

        // Use teammate's Resources-backed URP Transparent Material so Unity NEVER strips the shader in Standalone (.exe) Builds!
        Material urpTransparentTemplate = UrpMaterialHelper.GetUnlitTransparentMaterial();
        Shader fallbackShader = urpTransparentTemplate == null
            ? (Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color"))
            : null;
        if (urpTransparentTemplate == null && fallbackShader == null) return;

        if (s_guardBarrierMat == null)
            s_guardBarrierMat = CreateSharedTransparentVfxMaterial(urpTransparentTemplate, fallbackShader, "Mat_MonsterGuardBarrier_Shared", new Color(1.0f, 0.68f, 0.16f, 0.30f));
        if (s_guardRingMat == null)
            s_guardRingMat = CreateSharedTransparentVfxMaterial(urpTransparentTemplate, fallbackShader, "Mat_MonsterGuardRing_Shared", new Color(1.0f, 0.78f, 0.22f, 0.55f));
        if (s_stunOrbMat == null)
            s_stunOrbMat = CreateSharedTransparentVfxMaterial(urpTransparentTemplate, fallbackShader, "Mat_MonsterStunOrb_Shared", new Color(1.0f, 0.90f, 0.25f, 0.95f));
        if (s_parryGlintMat == null)
            s_parryGlintMat = CreateSharedTransparentVfxMaterial(urpTransparentTemplate, fallbackShader, "Mat_MonsterParryGlint_Shared", new Color(1.0f, 0.34f, 0.12f, 0.92f));
        if (s_bruteTelegraphMat == null)
            s_bruteTelegraphMat = CreateSharedTransparentVfxMaterial(urpTransparentTemplate, fallbackShader, "Mat_MonsterBruteRing_Shared", new Color(0.95f, 0.16f, 0.10f, 0.45f));
        if (s_slamOuterRingMat == null)
            s_slamOuterRingMat = CreateSharedTransparentVfxMaterial(urpTransparentTemplate, fallbackShader, "Mat_BossSlamOuter_Shared", new Color(1.0f, 0.15f, 0.10f, 0.42f));
        if (s_slamInnerFillMat == null)
            s_slamInnerFillMat = CreateSharedTransparentVfxMaterial(urpTransparentTemplate, fallbackShader, "Mat_BossSlamInner_Shared", new Color(1.0f, 0.32f, 0.10f, 0.55f));
    }

    private static Material CreateSharedTransparentVfxMaterial(Material urpTemplate, Shader fallbackShader, string matName, Color col)
    {
        Material mat = urpTemplate != null ? new Material(urpTemplate) : new Material(fallbackShader);
        mat.name = matName;
        if (urpTemplate != null)
            UrpMaterialHelper.ConfigureUrpTransparent(mat);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", col);
        return mat;
    }

    private readonly List<GameObject> _trackedTransientVfx = new List<GameObject>(8);

    /// <summary>
    /// Tracks every world-space transient boss VFX GameObject AND schedules an unconditional
    /// Destroy(go, maxLifetimeSeconds) fail-safe at creation time so StopCoroutine / boss death /
    /// stagger / despawn / OnDisable can NEVER leave frozen pillars, rings, or waves in the arena.
    /// </summary>
    private void RegisterTransientBossVfx(GameObject go, float maxLifetimeSeconds)
    {
        if (go == null) return;
        Destroy(go, Mathf.Max(0.25f, maxLifetimeSeconds));
        for (int i = _trackedTransientVfx.Count - 1; i >= 0; i--)
        {
            if (_trackedTransientVfx[i] == null)
                _trackedTransientVfx.RemoveAt(i);
        }
        _trackedTransientVfx.Add(go);
    }

    private void ClearAllTrackedTransientBossVfx()
    {
        for (int i = _trackedTransientVfx.Count - 1; i >= 0; i--)
        {
            if (_trackedTransientVfx[i] != null)
                Destroy(_trackedTransientVfx[i]);
        }
        _trackedTransientVfx.Clear();
    }

    private void ClearActiveSlamTelegraph()
    {
        if (_activeSlamTelegraphGo != null)
        {
            _trackedTransientVfx.Remove(_activeSlamTelegraphGo);
            Destroy(_activeSlamTelegraphGo);
            _activeSlamTelegraphGo = null;
        }
    }

    private IEnumerator BossSlamTelegraphRoutine(Vector3 groundCenter, float radius, float duration)
    {
        EnsureSharedVfxMaterials();
        ClearActiveSlamTelegraph();

        GameObject root = new GameObject("BossSlamTelegraphVFX");
        root.transform.position = new Vector3(groundCenter.x, groundCenter.y + 0.06f, groundCenter.z);
        _activeSlamTelegraphGo = root;
        RegisterTransientBossVfx(root, Mathf.Max(0.1f, duration) + 0.35f);

        GameObject outerDisc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        outerDisc.name = "OuterBoundary";
        var oc = outerDisc.GetComponent<Collider>();
        if (oc != null) Destroy(oc);
        outerDisc.transform.SetParent(root.transform, false);
        outerDisc.transform.localScale = new Vector3(radius * 2f, 0.015f, radius * 2f);
        var or = outerDisc.GetComponent<Renderer>();
        if (or != null)
        {
            or.shadowCastingMode = ShadowCastingMode.Off;
            or.receiveShadows = false;
            if (s_slamOuterRingMat != null) or.sharedMaterial = s_slamOuterRingMat;
        }

        GameObject innerFill = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        innerFill.name = "InnerFill";
        var ic = innerFill.GetComponent<Collider>();
        if (ic != null) Destroy(ic);
        innerFill.transform.SetParent(root.transform, false);
        innerFill.transform.localPosition = new Vector3(0f, 0.02f, 0f);
        innerFill.transform.localScale = new Vector3(0.2f, 0.02f, 0.2f);
        var ir = innerFill.GetComponent<Renderer>();
        if (ir != null)
        {
            ir.shadowCastingMode = ShadowCastingMode.Off;
            ir.receiveShadows = false;
            if (s_slamInnerFillMat != null) ir.sharedMaterial = s_slamInnerFillMat;
        }
        AttachRedDangerRingOutline(root.transform, Vector3.zero, radius, 0.24f);
        BossVfxFactory.NotifyLegacyBossVfxCreated(root);

        float start = Time.time;
        float safeDur = Mathf.Max(0.1f, duration);
        while (Time.time - start < safeDur && _activeSlamTelegraphGo != null && IsAlive)
        {
            float t = Mathf.Clamp01((Time.time - start) / safeDur);
            float d = Mathf.Lerp(0.3f, radius * 2f, t);
            innerFill.transform.localScale = new Vector3(d, 0.02f, d);
            yield return null;
        }

        ClearActiveSlamTelegraph();
        _slamVfxRoutine = null;
    }

    private IEnumerator BossSlamShockwaveRoutine(Vector3 groundCenter, float radius)
    {
        EnsureSharedVfxMaterials();
        GameObject wave = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        wave.name = "BossSlamShockwaveVFX";
        const float waveDur = 0.28f;
        RegisterTransientBossVfx(wave, waveDur + 0.30f);
        var wc = wave.GetComponent<Collider>();
        if (wc != null) Destroy(wc);
        wave.transform.position = new Vector3(groundCenter.x, groundCenter.y + 0.12f, groundCenter.z);
        var wr = wave.GetComponent<Renderer>();
        if (wr != null)
        {
            wr.shadowCastingMode = ShadowCastingMode.Off;
            wr.receiveShadows = false;
            if (s_slamInnerFillMat != null) wr.sharedMaterial = s_slamInnerFillMat;
        }
        BossVfxFactory.NotifyLegacyBossVfxCreated(wave);

        float start = Time.time;
        while (Time.time - start < waveDur && wave != null)
        {
            float t = (Time.time - start) / waveDur;
            float diam = Mathf.Lerp(radius * 0.6f, radius * 2.25f, t);
            float h = Mathf.Lerp(0.28f, 0.01f, t);
            wave.transform.localScale = new Vector3(diam, h, diam);
            yield return null;
        }

        if (wave != null) Destroy(wave);
        _slamVfxRoutine = null;
    }

    private void BuildCombatVfx()
    {
        EnsureSharedVfxMaterials();

        // Dynamically calibrate VFX height & size to this monster's real world height (Slime 1.1m .. BossOgre 3.2m!)
        float modelHeight = animatorBridge?.Config != null ? Mathf.Max(0.8f, animatorBridge.Config.targetWorldHeight) : 2.15f;
        float rootScaleY = Mathf.Max(0.1f, transform.localScale.y);
        float groundLocalY = -GetGroundPivotHeight() / rootScaleY;
        float heightScale = Mathf.Clamp(modelHeight / 2.15f, 0.55f, 1.45f);
        _vfxHeightScale = heightScale;
        float chestLocalY = groundLocalY + (modelHeight * 0.50f / rootScaleY);
        float headLocalY = groundLocalY + (modelHeight / rootScaleY) + (0.22f / rootScaleY);

        // 1. Guard Shield VFX
        if (_guardVfxRoot == null)
        {
            Transform existing = transform.Find("MonsterGuardVFX");
            if (existing != null)
            {
                _guardVfxRoot = existing.gameObject;
                _guardShieldMesh = existing.Find("GuardBarrier");
                _guardRingMesh = existing.Find("GuardRing");
                _guardVfxRoot.SetActive(false);
            }
            else
            {
                // ปิดลูกกลมสีส้ม GuardBarrier ตามฟีดแบ็ก (#14) — คงโครง _guardVfxRoot เปล่าไว้ไม่ให้ NullRef
                _guardVfxRoot = new GameObject("MonsterGuardVFX");
                _guardVfxRoot.transform.SetParent(transform, false);
                _guardVfxRoot.transform.localPosition = Vector3.zero;
                _guardVfxRoot.SetActive(false);
            }
        }

        // 2. Orbiting Stun Halo VFX (ปิดลูกกลมสีเหลือง StunStar_0..2 บนหัวมอนตามฟีดแบ็ก #14)
        if (_stunVfxRoot == null)
        {
            Transform existingStun = transform.Find("MonsterStunVFX");
            if (existingStun != null)
            {
                _stunVfxRoot = existingStun.gameObject;
                _stunOrbitPivot = existingStun.Find("OrbitPivot") ?? existingStun;
                _stunVfxRoot.SetActive(false);
            }
            else
            {
                _stunVfxRoot = new GameObject("MonsterStunVFX");
                _stunVfxRoot.transform.SetParent(transform, false);
                _stunVfxRoot.transform.localPosition = new Vector3(0f, headLocalY, 0f);
                _stunOrbitPivot = _stunVfxRoot.transform;
                _stunVfxRoot.SetActive(false);
            }
        }

        // 3. Parry Telegraph Glint VFX (bright flash 0.22s before swing lands -> tells player "PARRY NOW!")
        if (_parryGlintRoot == null)
        {
            Transform existingGlint = transform.Find("MonsterParryGlintVFX");
            if (existingGlint != null)
            {
                _parryGlintRoot = existingGlint.gameObject;
                _parryGlintRoot.SetActive(false);
            }
            else
            {
                GameObject glint = GameObject.CreatePrimitive(PrimitiveType.Cube);
                glint.name = "MonsterParryGlintVFX";
                var gcol = glint.GetComponent<Collider>();
                if (gcol != null) Destroy(gcol);
                glint.transform.SetParent(transform, false);
                glint.transform.localPosition = new Vector3(0.15f * heightScale, chestLocalY + 0.20f, 0.65f * heightScale);
                glint.transform.localRotation = Quaternion.Euler(45f, 45f, 0f);
                glint.transform.localScale = Vector3.one * (0.30f * heightScale);
                var gr = glint.GetComponent<Renderer>();
                if (gr != null)
                {
                    gr.shadowCastingMode = ShadowCastingMode.Off;
                    gr.receiveShadows = false;
                    if (s_parryGlintMat != null) gr.sharedMaterial = s_parryGlintMat;
                }
                _parryGlintRoot = glint;
                _parryGlintRoot.SetActive(false);
            }
        }

        // 4. Brute Ground Telegraph Ring (only activated for Brute archetype heavy slams)
        if (_bruteRingRoot == null)
        {
            Transform existingBrute = transform.Find("MonsterBruteRingVFX");
            if (existingBrute != null)
            {
                _bruteRingRoot = existingBrute.gameObject;
                _bruteRingRoot.SetActive(false);
            }
            else
            {
                GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                ring.name = "MonsterBruteRingVFX";
                var bcol = ring.GetComponent<Collider>();
                if (bcol != null) Destroy(bcol);
                ring.transform.SetParent(transform, false);
                ring.transform.localPosition = new Vector3(0f, groundLocalY + 0.05f, 0.65f * heightScale);
                ring.transform.localScale = new Vector3(1.5f * heightScale, 0.02f, 1.5f * heightScale);
                var br = ring.GetComponent<Renderer>();
                if (br != null)
                {
                    br.shadowCastingMode = ShadowCastingMode.Off;
                    br.receiveShadows = false;
                    if (s_bruteTelegraphMat != null) br.sharedMaterial = s_bruteTelegraphMat;
                }
                _bruteRingRoot = ring;
                _bruteRingRoot.SetActive(false);
            }
        }
    }

    private void SetGuardVfxVisible(bool visible)
    {
        if (_guardVfxRoot != null && _guardVfxRoot.activeSelf != visible)
            _guardVfxRoot.SetActive(visible);
    }

    private void SetStunVfxVisible(bool visible)
    {
        if (_stunVfxRoot != null && _stunVfxRoot.activeSelf != visible)
            _stunVfxRoot.SetActive(visible);
    }

    private void SetParryGlintVisible(bool visible)
    {
        if (_parryGlintRoot != null && _parryGlintRoot.activeSelf != visible)
            _parryGlintRoot.SetActive(visible);
    }

    private void SetBruteRingVisible(bool visible)
    {
        if (_bruteRingRoot != null && _bruteRingRoot.activeSelf != visible)
            _bruteRingRoot.SetActive(visible);
    }

    // ------------------------------------------------------------------ Optional 3D Spatial Audio

    private void EnsureAudioSource()
    {
        if (_audioSource != null) return;
        _audioSource = GetComponent<AudioSource>();
        if (_audioSource == null)
        {
            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 1.0f;
            _audioSource.minDistance = 3.0f;
            _audioSource.maxDistance = 22.0f;
            _audioSource.rolloffMode = AudioRolloffMode.Linear;
        }
    }

    private void PlayClip(AudioClip clip)
    {
        if (clip == null || _audioSource == null) return;
        float baseVol = animatorBridge?.Config != null ? animatorBridge.Config.audioVolume : 0.85f;
        float vol = Mathf.Clamp01(baseVol * GameAudioManager.GetChannelSfxGain());
        if (vol <= 0.001f) return;
        _audioSource.pitch = Random.Range(0.94f, 1.06f);
        _audioSource.PlayOneShot(clip, vol);
    }

    private void PlayRandomClip(AudioClip[] clips)
    {
        if (clips == null || clips.Length == 0) return;
        AudioClip pick = clips[Random.Range(0, clips.Length)];
        PlayClip(pick);
    }

    // ------------------------------------------------------------------ Targeting, Movement & Terrain-Safe Grounding

    private bool TryAcquireSoloTarget()
    {
        PlayerCombat best = null;
        float bestDist = personalAggroRadius;
        float cosHalfCone = Mathf.Cos(Mathf.Clamp(hybridVisionConeAngle, 45f, 180f) * 0.5f * Mathf.Deg2Rad);

        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var p = PlayerCombat.All[i];
            if (p == null || !p.IsSpawned || p.IsDead) continue;
            if (SafeZone.IsPlayerInAnySafeZone(p)) continue;

            Vector3 toPlayer = p.transform.position - transform.position;
            toPlayer.y = 0f;
            float d = toPlayer.magnitude;
            if (d > bestDist) continue;

            // Stealth Vision Cone (110° front) + Back Hearing Radius (1.15m) so players can Stealth Assassinate (3.0x) from behind!
            bool heardBehind = d <= hybridBackHearingRadius;
            bool seenInFront = d < 0.05f || Vector3.Dot(transform.forward, toPlayer / d) >= cosHalfCone;
            if (!heardBehind && !seenInFront) continue;

            bestDist = d;
            best = p;
        }
        if (best == null) return false;

        TargetId = best.Object.Id;
        State = NpcState.Chasing;
        return true;
    }

    private PlayerCombat ResolveCurrentTarget()
    {
        if (!TargetId.IsValid) return null;
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var p = PlayerCombat.All[i];
            if (p != null && p.IsSpawned && p.Object.Id == TargetId) return p;
        }
        return null;
    }

    /// <summary>
    /// Co-op accurate attacker resolver: prioritizes players currently in their active melee hit window
    /// or facing this monster with a chained combo, falling back to nearest living player.
    /// </summary>
    private PlayerCombat FindLikelyAttacker(float maxDist)
    {
        PlayerCombat bestSwing = null;
        float bestSwingScore = float.MinValue;

        PlayerCombat nearest = null;
        float nearestDist = maxDist;

        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var p = PlayerCombat.All[i];
            if (p == null || !p.IsSpawned || p.IsDead) continue;

            float d = PlanarDistance(transform.position, p.transform.position);
            if (d > maxDist) continue;

            if (d < nearestDist)
            {
                nearestDist = d;
                nearest = p;
            }

            Vector3 toMe = transform.position - p.transform.position;
            toMe.y = 0f;
            float facingDot = toMe.sqrMagnitude > 0.01f ? Vector3.Dot(p.transform.forward, toMe.normalized) : 1f;

            float score = 0f;
            if (p.IsHitWindowOpen) score += 100f;
            if (p.ComboStep >= 3) score += 25f;
            else if (p.ComboStep == 2) score += 10f;
            if (facingDot > 0.25f) score += 15f * facingDot;
            score -= d * 2f;

            if (p.IsHitWindowOpen && score > bestSwingScore)
            {
                bestSwingScore = score;
                bestSwing = p;
            }
        }

        if (bestSwing != null) return bestSwing;
        return nearest ?? ResolveCurrentTarget();
    }

    private float MoveTowardsLocal(Vector3 destination, float speed, float dt)
    {
        Vector3 pos = transform.position;
        Vector3 navTarget = destination;

        // Zero-Sink NavMesh A* Pathfinding (used automatically on arenas with baked NavMeshSurface like Arena 5 Swamp & Arena 3 Colosseum!)
        // Routes intelligently around ponds, ribcages, bridges, and pillars WITHOUT enabling NavMeshAgent (zero Y-pivot sinking!).
        float straightDist = PlanarDistance(pos, destination);
        if (straightDist > 2.2f)
        {
            if (Time.time >= _nextNavPathAt)
            {
                _nextNavPathAt = Time.time + 0.38f;
                if (_navPath == null) _navPath = new UnityEngine.AI.NavMeshPath();
                float pivotH = GetGroundPivotHeight();
                Vector3 startFloor = new Vector3(pos.x, pos.y - pivotH, pos.z);
                Vector3 endFloor = new Vector3(destination.x, destination.y - pivotH, destination.z);
                if (UnityEngine.AI.NavMesh.SamplePosition(startFloor, out UnityEngine.AI.NavMeshHit sHit, 3.0f, UnityEngine.AI.NavMesh.AllAreas) &&
                    UnityEngine.AI.NavMesh.SamplePosition(endFloor, out UnityEngine.AI.NavMeshHit eHit, 4.5f, UnityEngine.AI.NavMesh.AllAreas) &&
                    UnityEngine.AI.NavMesh.CalculatePath(sHit.position, eHit.position, UnityEngine.AI.NavMesh.AllAreas, _navPath) &&
                    _navPath.corners != null && _navPath.corners.Length >= 2)
                {
                    _navNextCorner = _navPath.corners[1];
                    _hasNavCorner = true;
                }
                else
                {
                    _hasNavCorner = false;
                }
            }
            if (_hasNavCorner && PlanarDistance(pos, _navNextCorner) > 0.65f)
                navTarget = _navNextCorner;
        }
        else
        {
            _hasNavCorner = false;
        }

        Vector3 delta = navTarget - pos;
        delta.y = 0f;
        float dist = delta.magnitude;
        if (dist < 0.0001f) return 0f;

        Vector3 desiredDir = delta / dist;
        Vector3 steered = ComputeAvoidanceDir(pos, desiredDir, Mathf.Min(dist, obstacleProbeDist));
        Vector3 sep = ComputeSeparation(pos);
        Vector3 finalDir = steered + sep * 0.55f;
        finalDir.y = 0f;
        finalDir = finalDir.sqrMagnitude > 0.0001f ? finalDir.normalized : steered;

        float step = Mathf.Min(speed * dt, dist);
        Vector3 nextPos = pos + finalDir * step;

        // Anti-Cheese Boss Arena Boundary Clamp: keep active bosses cleanly inside their arena Fog Barrier!
        if (IsBoss && (State == NpcState.Chasing || State == NpcState.Attacking) && HomePosition != Vector3.zero)
        {
            float maxArenaRad = Mathf.Max(14f, personalLeashRadius * 0.85f);
            Vector3 fromHome = nextPos - HomePosition;
            fromHome.y = 0f;
            if (fromHome.magnitude > maxArenaRad)
            {
                Vector3 clamped = HomePosition + fromHome.normalized * maxArenaRad;
                nextPos.x = clamped.x;
                nextPos.z = clamped.z;
            }
        }

        // Dense-obstacle stuck recovery (Swamp ribcages / Colosseum pillars): flip sidestep bias if pinned > 0.75s
        if (PlanarDistance(pos, _moveStuckRefPos) < 0.25f && step > 0.02f)
        {
            _moveStuckAccum += dt;
            if (_moveStuckAccum >= 0.75f)
            {
                _avoidDirSign = _avoidDirSign == 0 ? 1 : -_avoidDirSign;
                _monsterAvoidSignUntil = Time.time + 1.4f;
                Vector3 sidestep = new Vector3(-finalDir.z, 0f, finalDir.x) * (_avoidDirSign * step * 1.15f);
                nextPos = pos + sidestep;
                _moveStuckAccum = 0f;
            }
        }
        else
        {
            _moveStuckRefPos = pos;
            _moveStuckAccum = 0f;
        }

        ResolveObstaclePenetrationLocal(ref nextPos);
        EnforceSafeZoneLocal(ref nextPos);
        nextPos.y = pos.y;
        SnapToGround(ref nextPos, searchUp: 3.0f, searchDown: 12.0f);

        transform.position = nextPos;
        if (dt > 0.0001f)
            _currentMoveSpeed = PlanarDistance(pos, nextPos) / dt;

        FaceDirection(finalDir, dt);
        return PlanarDistance(nextPos, destination);
    }

    private float GetGroundPivotHeight()
    {
        if (BodyCollider is CapsuleCollider cap)
            return Mathf.Max(0.2f, (cap.height * 0.5f - cap.center.y) * Mathf.Abs(transform.lossyScale.y));
        return Mathf.Max(0.2f, 1.0f * Mathf.Abs(transform.lossyScale.y));
    }

    private bool SnapToGround(ref Vector3 pos, float searchUp = 3.0f, float searchDown = 12.0f, bool preferHighestDeck = false)
    {
        // บอส (preferHighestDeck) เลือกพื้นผิวลานหินที่สูงที่สุด (เช่น โคลอสเซียม Minotaur เหนือหญ้าข้างใต้)
        // มอนสเตอร์ทั่วไป (เช่น Troll ในแคมป์) เลือกพื้นเดินได้ (Terrain / DirtPad / Ground) ที่ใกล้เท้าที่สุด และข้ามพร็อพ/รั้ว/เต็นท์/หิน เพื่อไม่ให้บางตัวลอยกลางอากาศ!
        float pivotH = GetGroundPivotHeight();
        float currentFootY = pos.y - pivotH;
        float effectiveSearchUp = Mathf.Max(searchUp, pivotH * 0.55f + 3.0f);
        float effectiveSearchDown = Mathf.Max(searchDown, pivotH + 6.5f);
        float maxStepUp = preferHighestDeck
            ? Mathf.Max(3.2f, pivotH * 0.8f)
            : (IsBoss ? Mathf.Max(2.15f, pivotH * 0.45f) : Mathf.Clamp(walkableStepHeight + 0.40f, 0.75f, 1.15f));
        float maxStepDown = preferHighestDeck ? Mathf.Max(8.0f, pivotH + 4.0f) : (searchDown < 18f ? Mathf.Max(2.6f, pivotH * 0.65f) : Mathf.Max(12.0f, pivotH + 6.0f));

        Vector3 origin = new Vector3(pos.x, pos.y + effectiveSearchUp, pos.z);
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, s_monsterCastBuf, effectiveSearchUp + effectiveSearchDown, ~0, QueryTriggerInteraction.Ignore);

        bool foundWalkableBand = false;
        float bestWalkableBandY = currentFootY;
        float bestWalkableBandDelta = float.MaxValue;

        bool foundBand = false;
        float highestBandY = float.MinValue;
        float closestBandY = currentFootY;
        float closestBandDelta = float.MaxValue;

        bool foundFallback = false;
        float bestFallbackY = currentFootY;
        float bestFallbackDelta = float.MaxValue;

        bool foundRescueAbove = false;
        float rescueAboveY = float.MinValue;

        for (int i = 0; i < count; i++)
        {
            RaycastHit h = s_monsterCastBuf[i];
            if (h.collider == null || h.collider == BodyCollider || h.normal.y < 0.45f) continue;
            if (h.collider.gameObject.layer == 4) continue;
            if (h.collider.attachedRigidbody != null) continue;
            if (h.collider.GetComponentInParent<EnemyNPC>() != null) continue;
            if (h.collider.GetComponentInParent<PlayerCombat>() != null) continue;
            if (h.collider.GetComponentInParent<TeleportWaystone>() != null) continue;
            string colName = h.collider.name;
            if (colName.IndexOf("Water", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (colName.IndexOf("NoCol", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;

            // ข้ามพร็อพ/โครงสร้าง/รั้ว/โครงกระดูก/เสาวาร์ปในแคมป์สำหรับมอนธรรมดา เพื่อไม่ให้ดีดขึ้นไปยืนลอยเหนือพื้น
            bool isCampPropOrObstacle = !IsBoss && (
                colName.IndexOf("_Props_", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                colName.IndexOf("_Structures_", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                colName.IndexOf("_Palisade_", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                colName.IndexOf("_Skeletons_", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                colName.IndexOf("Waypoint_", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                colName.IndexOf("Tent", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                colName.IndexOf("Fence", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                colName.IndexOf("Tree", System.StringComparison.OrdinalIgnoreCase) >= 0);
            if (isCampPropOrObstacle) continue;

            bool isWalkableGround = h.collider is TerrainCollider || IsWalkableGroundMeshName(colName);
            float y = h.point.y;
            float delta = Mathf.Abs(y - currentFootY);

            if (y >= currentFootY - maxStepDown && y <= currentFootY + maxStepUp)
            {
                if (isWalkableGround)
                {
                    if (preferHighestDeck)
                    {
                        if (!foundWalkableBand || y > bestWalkableBandY)
                        {
                            bestWalkableBandY = y;
                            foundWalkableBand = true;
                        }
                    }
                    else if (!foundWalkableBand || delta < bestWalkableBandDelta)
                    {
                        bestWalkableBandDelta = delta;
                        bestWalkableBandY = y;
                        foundWalkableBand = true;
                    }
                }

                if (!foundBand || y > highestBandY)
                {
                    highestBandY = y;
                    foundBand = true;
                }
                if (delta < closestBandDelta)
                {
                    closestBandDelta = delta;
                    closestBandY = y;
                }
            }
            else if (preferHighestDeck || searchDown >= 18f)
            {
                if (preferHighestDeck && y > currentFootY && y <= currentFootY + Mathf.Max(10.0f, pivotH * 2.5f))
                {
                    if (!foundRescueAbove || y > rescueAboveY)
                    {
                        rescueAboveY = y;
                        foundRescueAbove = true;
                    }
                }
                if (isWalkableGround || !foundFallback)
                {
                    if (!foundFallback || delta < bestFallbackDelta)
                    {
                        bestFallbackDelta = delta;
                        bestFallbackY = y;
                        foundFallback = true;
                    }
                }
            }
            else if (y > currentFootY + maxStepUp && y <= currentFootY + Mathf.Max(8.5f, pivotH * 2.2f) && isWalkableGround)
            {
                // Safety net: หากบอสหรือมอนเกิดจมอยู่ใต้พื้นเดินได้ (เช่น 1_Terrain_Base / ลานบอส) ให้ดึงกลับขึ้นมาด้านบนทันที
                if (!foundRescueAbove || y > rescueAboveY)
                {
                    rescueAboveY = y;
                    foundRescueAbove = true;
                }
            }
        }

        if (foundWalkableBand)
        {
            pos.y = bestWalkableBandY + pivotH;
            return true;
        }
        if (foundBand)
        {
            pos.y = (preferHighestDeck ? highestBandY : closestBandY) + pivotH;
            return true;
        }
        if (foundRescueAbove)
        {
            pos.y = rescueAboveY + pivotH;
            return true;
        }
        if (foundFallback)
        {
            pos.y = bestFallbackY + pivotH;
            return true;
        }
        return false;
    }

    private static void EnforceSafeZoneLocal(ref Vector3 candidatePos)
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

    private Vector3 ComputeAvoidanceDir(Vector3 pos, Vector3 desiredDir, float checkDist)
    {
        if (!ProbeObstacleLocal(pos, desiredDir, checkDist, out RaycastHit directHit))
            return desiredDir;

        if (Time.time > _monsterAvoidSignUntil || _avoidDirSign == 0)
        {
            Vector3 right = new Vector3(desiredDir.z, 0f, -desiredDir.x);
            _avoidDirSign = Vector3.Dot(directHit.normal, right) >= 0f ? 1 : -1;
            _monsterAvoidSignUntil = Time.time + 1.15f;
        }

        float[] angles = { 22f, 45f, 70f, 98f, 130f };
        int[] signs = { _avoidDirSign, -_avoidDirSign };

        for (int s = 0; s < signs.Length; s++)
        {
            for (int a = 0; a < angles.Length; a++)
            {
                Vector3 candidate = Quaternion.Euler(0f, angles[a] * signs[s], 0f) * desiredDir;
                candidate.y = 0f;
                candidate.Normalize();
                if (!ProbeObstacleLocal(pos, candidate, checkDist, out _))
                {
                    _avoidDirSign = signs[s];
                    _monsterAvoidSignUntil = Time.time + 0.9f;
                    return candidate;
                }
            }
        }
        return desiredDir;
    }

    private bool ProbeObstacleLocal(Vector3 pos, Vector3 dir, float distance, out RaycastHit closest, float probeHeightOffset = 0.95f)
    {
        closest = default;
        float footY = pos.y - GetGroundPivotHeight();
        Vector3 origin = new Vector3(pos.x, footY + probeHeightOffset, pos.z);
        int count = Physics.SphereCastNonAlloc(origin, obstacleProbeRad, dir, s_monsterCastBuf, distance, ~0, QueryTriggerInteraction.Ignore);
        float bestDist = float.MaxValue;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            RaycastHit h = s_monsterCastBuf[i];
            // CRITICAL: NEVER treat walkable floors, hills, ramps, or arena discs (normal.y >= 0.45) as a solid wall!
            if (h.normal.y >= 0.45f) continue;
            if (!IsObstacleCollider(h.collider, footY)) continue;
            if (h.distance < bestDist) { bestDist = h.distance; closest = h; found = true; }
        }
        return found;
    }

    private bool HasClearLineLocal(Vector3 targetPos)
    {
        float footY = transform.position.y - GetGroundPivotHeight();
        Vector3 origin = new Vector3(transform.position.x, footY + 1.0f, transform.position.z);
        Vector3 end = new Vector3(targetPos.x, targetPos.y + 0.1f, targetPos.z);
        Vector3 delta = end - origin;
        float dist = delta.magnitude;
        if (dist < 0.05f) return true;

        int count = Physics.RaycastNonAlloc(origin, delta / dist, s_monsterCastBuf, dist, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (s_monsterCastBuf[i].normal.y >= 0.45f) continue;
            if (IsObstacleCollider(s_monsterCastBuf[i].collider, footY))
                return false;
        }
        return true;
    }

    private Vector3 ComputeSeparation(Vector3 pos)
    {
        Vector3 push = Vector3.zero;
        for (int i = 0; i < All.Count; i++)
        {
            EnemyNPC other = All[i];
            if (other == null || other == this || !other.IsAlive) continue;
            Vector3 diff = pos - other.transform.position;
            diff.y = 0f;
            float d = diff.magnitude;
            if (d > 0.001f && d < allySepRadius)
                push += (diff / d) * ((allySepRadius - d) / allySepRadius);
        }
        return push;
    }

    private bool ResolveObstaclePenetrationLocal(ref Vector3 candidatePos)
    {
        if (BodyCollider == null) return false;
        float footY = candidatePos.y - GetGroundPivotHeight();
        Vector3 center = new Vector3(candidatePos.x, footY + 1.0f, candidatePos.z);
        int count = Physics.OverlapSphereNonAlloc(center, 1.4f, s_monsterOverlapBuf, ~0, QueryTriggerInteraction.Ignore);
        bool pushed = false;

        for (int i = 0; i < count; i++)
        {
            Collider col = s_monsterOverlapBuf[i];
            if (!IsObstacleCollider(col, footY)) continue;

            if (Physics.ComputePenetration(
                BodyCollider, candidatePos, transform.rotation,
                col, col.transform.position, col.transform.rotation,
                out Vector3 penDir, out float penDist))
            {
                // แรงดันชี้ขึ้นด้านบน (normal.y >= 0.45) คือเนิน/พื้นเดินได้ — ห้ามผลักมอนถอยหลังตกเนิน!
                if (ShouldIgnoreSlopePenetration(penDir)) continue;
                penDir.y = 0f;
                if (penDir.sqrMagnitude > 0.0001f)
                {
                    candidatePos += penDir.normalized * (penDist + 0.02f);
                    pushed = true;
                }
            }
        }
        return pushed;
    }

    private static readonly string[] WalkableGroundNameTokens =
    {
        "Terrain", "Road", "DirtPad", "Bandit_Camps", "Plaza",
        "Bridge", "Arena", "Stair", "Ramp", "Ground", "Floor"
    };

    public static bool IsWalkableGroundMeshName(string colliderName)
    {
        if (string.IsNullOrEmpty(colliderName)) return false;
        for (int i = 0; i < WalkableGroundNameTokens.Length; i++)
        {
            if (colliderName.IndexOf(WalkableGroundNameTokens[i], System.StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return false;
    }

    public static bool ShouldIgnoreSlopePenetration(Vector3 penetrationDir)
    {
        return penetrationDir.y >= 0.45f;
    }

    public static bool ShouldTreatColliderAsHorizontalObstacle(
        string colliderName, int layer, bool isTrigger, bool isTerrainCollider,
        float boundsMaxY, float referenceFootY, float stepHeight)
    {
        if (isTrigger || isTerrainCollider || layer == 4) return false;
        if (!string.IsNullOrEmpty(colliderName))
        {
            if (colliderName.IndexOf("Water", System.StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (colliderName.IndexOf("NoCol", System.StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (IsWalkableGroundMeshName(colliderName)) return false;
        }
        return boundsMaxY > referenceFootY + stepHeight;
    }

    /// <summary>
    /// Elevation-safe obstacle check: ignores TerrainCollider, MeshCollider พื้นแมพ (เช่น 1_Terrain_Base),
    /// น้ำ, *_NoCol_* และแผ่นพื้นเดินได้ที่ต่ำกว่าระยะก้าว เพื่อไม่ให้มอนติดเนินบนแมพ V4
    /// </summary>
    private bool IsObstacleCollider(Collider col, float referenceFootY)
    {
        if (col == null || col == BodyCollider) return false;
        if (col.GetComponentInParent<EnemyNPC>() != null) return false;
        if (col.GetComponentInParent<PlayerCombat>() != null) return false;
        return ShouldTreatColliderAsHorizontalObstacle(
            col.name,
            col.gameObject.layer,
            col.isTrigger,
            col is TerrainCollider,
            col.bounds.max.y,
            referenceFootY,
            walkableStepHeight);
    }

    private void FaceTowards(Vector3 worldPoint, float dt)
    {
        Vector3 d = worldPoint - transform.position;
        d.y = 0f;
        if (d.sqrMagnitude > 0.0001f) FaceDirection(d.normalized, dt);
    }

    private void FaceInstant(Vector3 worldPoint)
    {
        Vector3 d = worldPoint - transform.position;
        d.y = 0f;
        if (d.sqrMagnitude > 0.0001f)
            transform.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
    }

    private void FaceDirection(Vector3 dir, float dt)
    {
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir, Vector3.up), 1f - Mathf.Exp(-rotationSpeed * dt));
    }

    private static float PlanarDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f; b.y = 0f;
        return Vector3.Distance(a, b);
    }

    private void EnsureBridgeAndListeners()
    {
        if (animatorBridge == null) animatorBridge = GetComponent<MonsterAnimatorBridge>();
        if (animatorBridge == null) animatorBridge = GetComponentInChildren<MonsterAnimatorBridge>();

        if (!_listenersWired)
        {
            _listenersWired = true;
            onHit.RemoveListener(HandleBaseOnHit);
            onHit.AddListener(HandleBaseOnHit);
            onDeath.RemoveListener(HandleBaseOnDeath);
            onDeath.AddListener(HandleBaseOnDeath);
        }
    }

    private void RemoveListeners()
    {
        if (!_listenersWired) return;
        _listenersWired = false;
        onHit.RemoveListener(HandleBaseOnHit);
        onDeath.RemoveListener(HandleBaseOnDeath);
    }

    // ------------------------------------------------------------------ Group 1/2/4: Arena Gimmicks, Champion Visuals & Weapon Trails

    private string GetBossIntroSubtitleHint()
    {
        return GetBossSkillKit() switch
        {
            BossSkillKit.MinotaurWarbull => GameLocalization.T(
                "Colosseum Warbull  •  Bait Charge into Pillars to STUN!  •  Weak: Heavy/Parry",
                "กระทิงยักษ์โคลอสเซียม  •  ล่อพุ่งชนเสาเพื่อ Stun!  •  แพ้ทาง: ตีหนัก/Parry"),
            BossSkillKit.UnknownFrostVoid => GameLocalization.T(
                "Frost Void Trio  •  Killing 1 Enrages Siblings!  •  Weak: Magic",
                "บอสปริศนา 3 ร่าง  •  ฆ่า 1 ตัวปลุกความโกรธร่างที่เหลือ!  •  แพ้ทาง: เวทมนตร์"),
            BossSkillKit.SoulEaterDragon => GameLocalization.T(
                "Soul-Devouring Dragon  •  Step in Violet Crystal Ring to Stop Heal!  •  Weak: Combo 3+",
                "มังกรกินวิญญาณ  •  เหยียบวงคริสตัลม่วงเพื่อหยุดฮีล!  •  แพ้ทาง: คอมโบ 3+"),
            BossSkillKit.DragonFlyInferno => GameLocalization.T(
                "Inferno Sky Dragon  •  Roll 2x to Extinguish Burn • Avoid Lava!  •  Weak: Magic",
                "มังกรเพลิงเวหา  •  กลิ้ง 2 ครั้งดับไฟ • หลบบ่อลาวา!  •  แพ้ทาง: เวท/ระยะไกล"),
            BossSkillKit.LordOfDeathNecro => GameLocalization.T(
                "Sovereign of the Boneyard  •  Purify Emerald Totem to Execute Undead!  •  Weak: Heavy",
                "จ้าวแห่งความตาย  •  เหยียบวงเสาเขียวทำลายสมุน!  •  แพ้ทาง: ตีหนัก/Purify"),
            _ => BossDisplayTitle
        };
    }

    private void PulseWeaponTrailBrief(float duration)
    {
        if (_weaponTrail == null || !gameObject.activeInHierarchy) return;
        StartCoroutine(WeaponTrailPulseRoutine(duration));
    }

    private IEnumerator WeaponTrailPulseRoutine(float duration)
    {
        if (_weaponTrail != null) _weaponTrail.emitting = true;
        yield return new WaitForSeconds(Mathf.Clamp(duration, 0.15f, 0.8f));
        if (_weaponTrail != null) _weaponTrail.emitting = false;
    }

    private void OnChampionVisualChanged()
    {
        RefreshChampionVisual();
    }

    private void RefreshChampionVisual()
    {
        if (IsBoss) return;
        if (IsChampionNet)
        {
            if (_capturedInitialScale)
                transform.localScale = _initialPrefabScale * 1.24f;
            if (!gameObject.name.Contains("[CHAMPION]"))
                gameObject.name = "[CHAMPION] " + gameObject.name;
            if (_championAuraPs == null)
                _championAuraPs = BossVfxFactory.AttachChampionGoldenAura(transform, 0.65f);
        }
        else
        {
            if (_capturedInitialScale)
                transform.localScale = _initialPrefabScale;
            if (_championAuraPs != null)
            {
                Destroy(_championAuraPs.gameObject);
                _championAuraPs = null;
            }
        }

        // อัปเดตความสูงเท้าอ้างอิงทุกครั้งที่ Scale เปลี่ยน (ทั้ง Host และ Remote Proxy) เพื่อไม่ให้ Foot Anti-Sink ดัน Champion ลอยกลางอากาศ!
        animatorBridge?.SetExpectedGroundPivotHeight(GetGroundPivotHeight());
    }

    private void ClearActiveArenaGimmick()
    {
        if (_arenaGimmickRoutine != null) { StopCoroutine(_arenaGimmickRoutine); _arenaGimmickRoutine = null; }
        if (_activeArenaGimmickGo != null) { Destroy(_activeArenaGimmickGo); _activeArenaGimmickGo = null; }
        if (Object != null && Object.IsValid && Object.HasStateAuthority)
            RPC_BossArenaGimmickState(0, Vector3.zero, 0f);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_MinotaurPillarWallSlam(Vector3 wallPos)
    {
        ClearActiveSlamTelegraph();
        animatorBridge?.ReleaseSkill();
        animatorBridge?.SetStunned(true);
        animatorBridge?.TriggerVisualHitStop(0.07f);
        BossVfxFactory.SpawnWeaponClashSparks(wallPos + Vector3.up * 1.2f, new Color(1.0f, 0.78f, 0.22f, 1f), 46);
        BossVfxFactory.SpawnFootstepDust(wallPos, 1.8f, new Color(0.95f, 0.82f, 0.65f, 0.85f));
        BossVfxFactory.SpawnGroundDecal(wallPos, 3.8f, new Color(1.0f, 0.56f, 0.18f, 0.9f), 5.0f);
        TriggerLocalBossCameraShake(0.48f, 0.42f, 2.8f);
        FloatingDamagePopup.SpawnWarning(GetOverheadPopupPosition() + Vector3.up * 0.7f,
            GameLocalization.T("WALL SLAM! STUNNED!", "ชนเสามึนงง!"), new Color(1.0f, 0.88f, 0.20f, 1f), isBoss: true);
    }

    private void TriggerUnknownSiblingEnrageLinkAuthority()
    {
        for (int i = 0; i < All.Count; i++)
        {
            if (All[i] is MonsterEnemyNPC sib && sib != this && sib.IsSpawned && sib.IsAlive && sib.IsBoss &&
                sib.GetBossSkillKit() == BossSkillKit.UnknownFrostVoid &&
                PlanarDistance(transform.position, sib.transform.position) <= 55f)
            {
                if (sib.Object != null && sib.Object.HasStateAuthority)
                {
                    sib.IsEnragedNet = true;
                    sib.AttackDamage = Mathf.RoundToInt(sib.AttackDamage * 1.15f);
                    sib._nextBossSlamAt = Mathf.Min(sib._nextBossSlamAt, Time.time + 2.0f);
                    sib.RPC_BossEnrageFeedback();
                    sib.RPC_MonsterSpeciesCallout(GameLocalization.T("SIBLING ENRAGE LINK!", "บอสเชื่อมพลังคลั่ง!"), new Color(0.28f, 0.92f, 1.0f, 1f));
                }
            }
        }
    }

    private IEnumerator PurpleEaterSoulCrystalGimmickRoutine(Vector3 crystalFloor)
    {
        const float disruptRadius = 2.9f;
        RPC_BossArenaGimmickState(1, crystalFloor, disruptRadius);
        float endAt = Time.time + 9.0f;
        float nextHealAt = Time.time + 2.4f;
        float disruptAccum = 0f;

        while (Time.time < endAt && IsAlive && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            bool playerInside = false;
            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p != null && p.IsSpawned && !p.IsDead && PlanarDistance(crystalFloor, p.transform.position) <= disruptRadius)
                {
                    playerInside = true;
                    break;
                }
            }

            if (playerInside)
            {
                disruptAccum += Time.deltaTime;
                if (disruptAccum >= 1.15f)
                {
                    RPC_BossArenaGimmickState(0, crystalFloor, 0f);
                    BossPoiseCurrent = Mathf.Max(1f, BossPoiseCurrent - 30f);
                    RPC_WeaponClashSparkAndHitStop(crystalFloor + Vector3.up * 1.3f, true);
                    RPC_MonsterSpeciesCallout("CRYSTAL SHATTERED!", new Color(0.85f, 0.45f, 1.0f, 1f));
                    _arenaGimmickRoutine = null;
                    yield break;
                }
            }
            else
            {
                disruptAccum = Mathf.Max(0f, disruptAccum - Time.deltaTime * 0.5f);
            }

            if (Time.time >= nextHealAt)
            {
                nextHealAt = Time.time + 2.4f;
                int heal = Mathf.Max(30, Mathf.RoundToInt(MaxHealth * 0.03f));
                CurrentHealth = Mathf.Min(MaxHealth, CurrentHealth + heal);
                RPC_BossHealPopup(heal);
            }
            yield return null;
        }

        RPC_BossArenaGimmickState(0, crystalFloor, 0f);
        _arenaGimmickRoutine = null;
    }

    private IEnumerator LordOfDeathNecroTotemGimmickRoutine(Vector3 totemFloor)
    {
        const float disruptRadius = 2.9f;
        RPC_BossArenaGimmickState(2, totemFloor, disruptRadius);
        float endAt = Time.time + 11.0f;
        float disruptAccum = 0f;

        while (Time.time < endAt && IsAlive && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            bool playerInside = false;
            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p != null && p.IsSpawned && !p.IsDead && PlanarDistance(totemFloor, p.transform.position) <= disruptRadius)
                {
                    playerInside = true;
                    break;
                }
            }

            if (playerInside)
            {
                disruptAccum += Time.deltaTime;
                if (disruptAccum >= 1.25f)
                {
                    RPC_BossArenaGimmickState(0, totemFloor, 0f);
                    DespawnSummonedMinionsAuthority();
                    BossPoiseCurrent = Mathf.Max(1f, BossPoiseCurrent - 38f);
                    RPC_WeaponClashSparkAndHitStop(totemFloor + Vector3.up * 1.4f, true);
                    RPC_MonsterSpeciesCallout("TOTEM PURIFIED! UNDEAD BANISHED!", new Color(0.32f, 1.0f, 0.68f, 1f));
                    _arenaGimmickRoutine = null;
                    yield break;
                }
            }
            else
            {
                disruptAccum = Mathf.Max(0f, disruptAccum - Time.deltaTime * 0.5f);
            }
            yield return null;
        }

        RPC_BossArenaGimmickState(0, totemFloor, 0f);
        _arenaGimmickRoutine = null;
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossArenaGimmickState(byte kind, Vector3 floorPos, float radius)
    {
        if (_activeArenaGimmickGo != null) { Destroy(_activeArenaGimmickGo); _activeArenaGimmickGo = null; }
        if (kind == 0) return;

        Color c = kind == 1 ? new Color(0.76f, 0.24f, 1.0f, 1f) : new Color(0.24f, 0.96f, 0.56f, 1f);
        string tag = kind == 1
            ? GameLocalization.T("STAND IN CRYSTAL RING TO SHATTER!", "เหยียบวงคริสตัลม่วงเพื่อทำลาย!")
            : GameLocalization.T("PURIFY EMERALD TOTEM!", "เหยียบวงเสาเขียวทำลายสมุน!");
        _activeArenaGimmickGo = BossVfxFactory.SpawnArenaGimmickObject(floorPos, Mathf.Max(2.2f, radius), c, kind == 1 ? "SoulSiphonCrystal" : "NecroSummonTotem");
        FloatingDamagePopup.SpawnWarning(floorPos + Vector3.up * 2.5f, tag, c, isBoss: true);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossPersistentHazardPool(Vector3 poolFloor, float radius, float duration, NetworkBool isLava)
    {
        if (!CombatHud.IsWithinCombatVisualRange(poolFloor, true)) return;
        Color col = isLava ? new Color(1.0f, 0.32f, 0.06f, 0.94f) : new Color(0.24f, 0.84f, 1.0f, 0.90f);
        BossVfxFactory.SpawnGroundDecal(poolFloor, radius, col, duration);
        BossVfxFactory.SpawnImpactBurst(poolFloor, radius * 0.65f, col, new Color(1.0f, 0.85f, 0.20f, 1f), 26);
    }

    private IEnumerator BossLavaPoolDamageAuthorityRoutine(Vector3 poolFloor, float radius, float duration)
    {
        float endAt = Time.time + duration;
        int tickDmg = Mathf.Max(10, Mathf.RoundToInt(AttackDamage * 0.32f));
        while (Time.time < endAt && IsAlive && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                if (PlanarDistance(poolFloor, p.transform.position) <= radius && IsPlayerGroundedForWave(poolFloor.y, p.transform.position.y))
                {
                    p.RPC_ReceiveNpcDamage(Object.Id, tickDmg);
                    SendPlayerStatusOrImpulseAuthority(p, BossStatusType.Burn, 2.5f, Mathf.Max(6, AttackDamage / 5), Vector3.zero, 0f, 0);
                }
            }
            yield return new WaitForSeconds(0.95f);
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.35f, 0.15f, 0.7f);
        Gizmos.DrawWireSphere(transform.position, personalAggroRadius);
        Gizmos.color = new Color(1f, 0.85f, 0.15f, 0.65f);
        Gizmos.DrawWireSphere(transform.position, AttackRange);
    }
}
