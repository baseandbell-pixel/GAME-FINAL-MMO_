using UnityEngine;

/// <summary>
/// Connects the 3-Point Pure White Wuxia Wind Slash ('Point1_SwordTip', 'Point2_SwordMid', 'Point3_Scabbard_Hilt')
/// and the Frame-Locked Crescent Wave directly to the character's weapon bone ('Sword_Hand' &amp; 'Sword_Back').
/// Enforces:
///   1) 3-Point Sword &amp; Scabbard Attachment (Tip, Mid, Hilt/Scabbard).
///   2) Pure White Sheer Wind (R=1, G=1, B=1, Alpha 0.15..0.65, zero green/blue/blobs).
///   3) 100% Frame-Locked 3-Phase Animation Sync with the character's Animator attack states.
/// </summary>
[AddComponentMenu("yeen VFX/01. [Player] ฟันดาบสายลม (Sword Wind Slash)")]
[DisallowMultipleComponent]
public class SwordWindSlashVFX : MonoBehaviour
{
    [Header("Pure White Synced Crescent Prefab")]
    public GameObject windSlashPrefab;

    [Header("Frame-Locked Animation Sync (Normalized Time 0..1)")]
    [Tooltip("Phase 1 (0.00 -> activeSlashStartNormalized): Wind-up only; blade trails & wave stay OFF.")]
    [Range(0.08f, 0.38f)] public float activeSlashStartNormalized = 0.19f;

    [Tooltip("Phase 2 (activeSlashStartNormalized -> activeSlashEndNormalized): Blade whips forward; 3-Point Trails ON + Crescent Wave fires.")]
    [Range(0.30f, 0.75f)] public float activeSlashEndNormalized = 0.48f;

    public Vector3 waveSpawnOffset = new Vector3(0f, 1.15f, 0.75f);

    private Animator _anim;
    private PlayerCombat _combat;
    private Transform _swordHand;
    private TrailRenderer _tipTrail;
    private TrailRenderer _midTrail;
    private TrailRenderer _hiltTrail;

    private int _lastAttackStateHash;
    private int _lastAttackLoopCount = -1;
    private bool _waveFiredThisSwing;
    private MysticVisualTheme _appliedTrailTheme = (MysticVisualTheme)(-1);

    // Shared resources & Object Pool (eliminates per-player Material creation & per-swing Resources.Load/Instantiate/Destroy)
    private static Material _sharedWhiteTrailMaterial;
    private static GameObject _cachedWindSlashPrefab;
    private sealed class PooledSlashWave
    {
        public GameObject root;
        public ParticleSystem[] systems;
        public float availableAt;
    }
    private static readonly System.Collections.Generic.List<PooledSlashWave> _slashPool =
        new System.Collections.Generic.List<PooledSlashWave>(12);
    private const int MaxPooledSlashWaves = 12;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticPool()
    {
        _sharedWhiteTrailMaterial = null;
        _cachedWindSlashPrefab = null;
        _slashPool.Clear();
    }

    private static readonly int HashLight1 = Animator.StringToHash("Light Attack 1");
    private static readonly int HashLight2 = Animator.StringToHash("Light Attack 2");
    private static readonly int HashLight3 = Animator.StringToHash("Light Attack 3");
    private static readonly int HashHeavy = Animator.StringToHash("Heavy Attack");
    private static readonly int HashRunAttack = Animator.StringToHash("Run Attack");
    private static readonly int HashRunHeavy = Animator.StringToHash("Run Heavy Attack");
    private static readonly int HashJumpAttack = Animator.StringToHash("Jump Attack");
    private static readonly int HashJumpHeavy = Animator.StringToHash("Jump Heavy Attack");
    private static readonly int HashRunJumpHeavy = Animator.StringToHash("Run Jump Heavy Attack");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoHookPlayersInScene()
    {
        var monitorGo = new GameObject("VFX_AutoPlayerBinder");
        DontDestroyOnLoad(monitorGo);
        monitorGo.AddComponent<VfxPlayerAutoBinder>();
    }

    private void Awake()
    {
        _anim = GetComponentInChildren<Animator>();
        _combat = GetComponent<PlayerCombat>();
        FindSwordHand();
        if (_swordHand != null)
        {
            Setup3PointBladeTrails();
        }
    }

    private void Start()
    {
        Set3PointTrailsEmitting(false, clear: true);
    }

    public void RebindVisualRig(Animator newAnim, Transform newSwordHand)
    {
        Set3PointTrailsEmitting(false, clear: true);
        if (newAnim != null) _anim = newAnim;
        if (newSwordHand != null)
        {
            _swordHand = newSwordHand;
            _appliedTrailTheme = (MysticVisualTheme)(-1);
            Setup3PointBladeTrails();
            Set3PointTrailsEmitting(false, clear: true);
        }
    }

    private void FindSwordHand()
    {
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "Sword_Hand")
            {
                _swordHand = t;
                break;
            }
        }
    }

    private void Setup3PointBladeTrails()
    {
        // Remove legacy green trail if present
        Transform legacy = _swordHand.Find("WindBladeTrailPoint");
        if (legacy != null) Destroy(legacy.gameObject);

        Material sharedWhiteTrailMat = BuildRuntimePureWhiteTrailMaterial();

        // Point 1: Sword Tip (Outer razor wind line)
        _tipTrail = EnsureAttachmentTrail(_swordHand, "Point1_SwordTip", new Vector3(0f, 0f, 4.4f),
            sharedWhiteTrailMat, width: 0.20f, duration: 0.15f, maxAlpha: 0.62f);

        // Point 2: Sword Mid-Blade (Wide sheer wind curtain)
        _midTrail = EnsureAttachmentTrail(_swordHand, "Point2_SwordMid", new Vector3(0f, 0f, 2.5f),
            sharedWhiteTrailMat, width: 0.58f, duration: 0.17f, maxAlpha: 0.38f);

        // Point 3: Scabbard / Hilt (Inner wind stream)
        _hiltTrail = EnsureAttachmentTrail(_swordHand, "Point3_Scabbard_Hilt", new Vector3(0f, 0f, 0.8f),
            sharedWhiteTrailMat, width: 0.28f, duration: 0.13f, maxAlpha: 0.22f);
    }

    private static TrailRenderer EnsureAttachmentTrail(
        Transform parent,
        string pointName,
        Vector3 localPos,
        Material mat,
        float width,
        float duration,
        float maxAlpha)
    {
        Transform pt = parent.Find(pointName);
        if (pt == null)
        {
            pt = new GameObject(pointName).transform;
            pt.SetParent(parent, false);
            pt.localPosition = localPos;
        }

        var tr = pt.GetComponent<TrailRenderer>();
        if (tr == null) tr = pt.gameObject.AddComponent<TrailRenderer>();

        tr.time = duration;
        tr.minVertexDistance = 0.03f;
        tr.autodestruct = false;
        tr.emitting = false;
        tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        tr.receiveShadows = false;
        tr.numCornerVertices = 4;
        tr.numCapVertices = 4;
        tr.widthMultiplier = width;
        tr.widthCurve = new AnimationCurve(
            new Keyframe(0f, 0.15f),
            new Keyframe(0.15f, 1.0f),
            new Keyframe(1f, 0.0f)
        );

        // Pure White (R=1, G=1, B=1) with soft sheer alpha
        Gradient grad = new Gradient();
        grad.SetKeys(
            new[]
            {
                new GradientColorKey(Color.white, 0.0f),
                new GradientColorKey(Color.white, 1.0f)
            },
            new[]
            {
                new GradientAlphaKey(0.0f, 0.0f),
                new GradientAlphaKey(maxAlpha, 0.12f),
                new GradientAlphaKey(maxAlpha * 0.5f, 0.55f),
                new GradientAlphaKey(0.0f, 1.0f)
            }
        );
        tr.colorGradient = grad;
        tr.sharedMaterial = mat;
        return tr;
    }

    private static Material BuildRuntimePureWhiteTrailMaterial()
    {
        if (_sharedWhiteTrailMaterial != null) return _sharedWhiteTrailMaterial;
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        var mat = new Material(shader);
        mat.SetColor("_BaseColor", new Color(1.65f, 1.65f, 1.65f, 1.0f)); // Soft HDR Pure White (1.65x)
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 0f); // Alpha Blend (SrcAlpha OneMinusSrcAlpha)
        mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0f);
        mat.SetFloat("_Cull", 0f);
        mat.renderQueue = 3060;
        _sharedWhiteTrailMaterial = mat;
        return mat;
    }

    private void SyncTrailThemeIfNeeded()
    {
        MysticVisualTheme theme = _combat != null ? _combat.ActiveMysticTheme : MysticVisualTheme.None;
        if (theme == _appliedTrailTheme) return;
        _appliedTrailTheme = theme;

        Color startCol = Color.white;
        Color endCol = Color.white;
        if (theme == MysticVisualTheme.Light)
        {
            startCol = new Color(1.00f, 0.88f, 0.44f, 1f);
            endCol = ItemData.MysticLightOrange;
        }
        else if (theme == MysticVisualTheme.Dark)
        {
            startCol = new Color(0.86f, 0.48f, 1.00f, 1f);
            endCol = new Color(0.42f, 0.06f, 0.92f, 1f);
        }

        ApplyTrailColor(_tipTrail, startCol, endCol, 0.68f);
        ApplyTrailColor(_midTrail, startCol, endCol, 0.44f);
        ApplyTrailColor(_hiltTrail, startCol, endCol, 0.26f);
    }

    private static void ApplyTrailColor(TrailRenderer tr, Color startCol, Color endCol, float maxAlpha)
    {
        if (tr == null) return;
        Gradient grad = new Gradient();
        grad.SetKeys(
            new[]
            {
                new GradientColorKey(startCol, 0.0f),
                new GradientColorKey(endCol, 1.0f)
            },
            new[]
            {
                new GradientAlphaKey(0.0f, 0.0f),
                new GradientAlphaKey(maxAlpha, 0.12f),
                new GradientAlphaKey(maxAlpha * 0.55f, 0.55f),
                new GradientAlphaKey(0.0f, 1.0f)
            });
        tr.colorGradient = grad;
    }

    private void Set3PointTrailsEmitting(bool emitting, bool clear = false)
    {
        if (_tipTrail != null) { _tipTrail.emitting = emitting; if (clear) _tipTrail.Clear(); }
        if (_midTrail != null) { _midTrail.emitting = emitting; if (clear) _midTrail.Clear(); }
        if (_hiltTrail != null) { _hiltTrail.emitting = emitting; if (clear) _hiltTrail.Clear(); }
    }

    private void Update()
    {
        if (_anim == null) return;

        bool isRemotePlayer = _combat != null && _combat.IsSpawned && !_combat.IsLocallyControlled;
        if (isRemotePlayer && !MultiplayerPerformanceManager.IsWithinDistanceAndView(
            transform.position,
            MultiplayerPerformanceManager.RemoteVfxDistanceSqr,
            behindCameraGraceDistSqr: 25f))
        {
            Set3PointTrailsEmitting(false, clear: false);
            _lastAttackStateHash = 0;
            _lastAttackLoopCount = -1;
            _waveFiredThisSwing = false;
            return;
        }

        AnimatorStateInfo state = _anim.GetCurrentAnimatorStateInfo(0);
        bool inAttack = state.IsTag("Attack");

        if (!inAttack)
        {
            Set3PointTrailsEmitting(false, clear: false);
            _lastAttackStateHash = 0;
            _lastAttackLoopCount = -1;
            _waveFiredThisSwing = false;
            return;
        }

        int loopCount = Mathf.FloorToInt(state.normalizedTime);
        float normTime = state.normalizedTime - loopCount;

        if (state.shortNameHash != _lastAttackStateHash || loopCount != _lastAttackLoopCount)
        {
            _lastAttackStateHash = state.shortNameHash;
            _lastAttackLoopCount = loopCount;
            _waveFiredThisSwing = false;
            // Phase 1 (Wind-up): Ensure trails stay OFF during wind-up!
            Set3PointTrailsEmitting(false, clear: true);
        }

        // Phase 2 (Active Swing Window): normTime between activeSlashStartNormalized and activeSlashEndNormalized
        bool isActiveSwingPhase = normTime >= activeSlashStartNormalized && normTime <= activeSlashEndNormalized;
        if (isActiveSwingPhase) SyncTrailThemeIfNeeded();
        Set3PointTrailsEmitting(isActiveSwingPhase, clear: false);

        if (!_waveFiredThisSwing && normTime >= activeSlashStartNormalized)
        {
            _waveFiredThisSwing = true;
            if (!MultiplayerPerformanceManager.TryConsumeVfxBurstBudget(transform.position, !isRemotePlayer, isBoss: false))
                return;
            GetSwingAngleAndScale(state.shortNameHash, out float tiltAngle, out float scaleMult);
            if (isRemotePlayer)
                scaleMult *= Mathf.Lerp(0.75f, 1.0f, MultiplayerPerformanceManager.RemoteParticleScale);
            SpawnSyncedWhiteSlashWave(tiltAngle, scaleMult);
        }
    }

    private static void GetSwingAngleAndScale(int shortHash, out float tiltAngle, out float scaleMult)
    {
        if (shortHash == HashLight1)
        {
            tiltAngle = -20f;
            scaleMult = 1.0f;
        }
        else if (shortHash == HashLight2)
        {
            tiltAngle = 160f;
            scaleMult = 1.08f;
        }
        else if (shortHash == HashLight3)
        {
            tiltAngle = 0f;
            scaleMult = 1.24f;
        }
        else if (shortHash == HashHeavy || shortHash == HashRunHeavy)
        {
            tiltAngle = -75f;
            scaleMult = 1.32f;
        }
        else if (shortHash == HashJumpAttack || shortHash == HashJumpHeavy || shortHash == HashRunJumpHeavy)
        {
            tiltAngle = -88f;
            scaleMult = 1.36f;
        }
        else if (shortHash == HashRunAttack)
        {
            tiltAngle = 15f;
            scaleMult = 1.15f;
        }
        else
        {
            tiltAngle = -20f;
            scaleMult = 1.0f;
        }
    }

    public void SpawnSyncedWhiteSlashWave(float rollTiltDegrees = -20f, float scaleMultiplier = 1f)
    {
        Vector3 worldPos = transform.position + transform.TransformDirection(waveSpawnOffset);
        Quaternion swingRot = transform.rotation * Quaternion.Euler(0f, 0f, rollTiltDegrees);

        GameObject prefab = windSlashPrefab != null ? windSlashPrefab : _cachedWindSlashPrefab;
        if (prefab == null)
        {
            _cachedWindSlashPrefab = Resources.Load<GameObject>("VFX/VFX_WindBladeSlash");
            prefab = _cachedWindSlashPrefab;
        }
        if (prefab == null) return;

        float now = Time.unscaledTime;
        PooledSlashWave entry = null;

        // Clean destroyed slots and find a ready pooled instance
        for (int i = _slashPool.Count - 1; i >= 0; i--)
        {
            if (_slashPool[i].root == null)
            {
                _slashPool.RemoveAt(i);
                continue;
            }
            if (entry == null && now >= _slashPool[i].availableAt)
            {
                entry = _slashPool[i];
            }
        }

        if (entry == null)
        {
            if (_slashPool.Count < MaxPooledSlashWaves)
            {
                GameObject instance = Instantiate(prefab, worldPos, swingRot);
                var systems = instance.GetComponentsInChildren<ParticleSystem>(true);
                for (int i = 0; i < systems.Length; i++)
                {
                    var main = systems[i].main;
                    main.loop = false;
                }
                entry = new PooledSlashWave { root = instance, systems = systems };
                _slashPool.Add(entry);
            }
            else
            {
                // Reuse the oldest entry if all pool slots are active (caps total active slashes at 12)
                entry = _slashPool[0];
                for (int i = 1; i < _slashPool.Count; i++)
                {
                    if (_slashPool[i].availableAt < entry.availableAt)
                        entry = _slashPool[i];
                }
            }
        }

        entry.root.transform.SetPositionAndRotation(worldPos, swingRot);
        entry.root.transform.localScale = Vector3.one * scaleMultiplier;
        if (!entry.root.activeSelf) entry.root.SetActive(true);
        entry.availableAt = now + 1.05f;

        MysticVisualTheme theme = _combat != null ? _combat.ActiveMysticTheme : MysticVisualTheme.None;
        Color waveTint = theme == MysticVisualTheme.Light
            ? new Color(1.00f, 0.62f, 0.14f, 1f)
            : (theme == MysticVisualTheme.Dark ? new Color(0.68f, 0.22f, 1.00f, 1f) : Color.white);

        for (int i = 0; i < entry.systems.Length; i++)
        {
            var ps = entry.systems[i];
            if (ps == null) continue;
            var main = ps.main;
            main.startColor = waveTint;
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.Play(true);
        }
    }
}

public class VfxPlayerAutoBinder : MonoBehaviour
{
    private float _nextCheck;

    private void Update()
    {
        if (Time.unscaledTime < _nextCheck) return;
        _nextCheck = Time.unscaledTime + 0.5f;

        var players = PlayerCombat.All;
        for (int i = 0; i < players.Count; i++)
        {
            var combat = players[i];
            if (combat != null && combat.GetComponent<SwordWindSlashVFX>() == null)
                combat.gameObject.AddComponent<SwordWindSlashVFX>();
        }
    }
}
