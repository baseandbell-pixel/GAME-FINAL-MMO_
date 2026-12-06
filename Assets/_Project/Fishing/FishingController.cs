using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

/// <summary>
/// Full 5-State Fishing Loop + Rod/Line/Bobber/Water VFX Controller for the local player:
///   1. Cast       (CastingCharge -> BobberInFlight + dry-land check)
///   2. Wait       (WaitingForBite + bait/rod wait reduction + bobber ripple)
///   3. Bite/Hook  (BiteHookWindow + water splash + ! reaction alert)
///   4. Reel       (ReelingMinigame: Tracking Zone + Line Tension + [E] Surge QTE)
///   5. Catch      (CatchResult: 3D fish leap reveal + Fishpedia & Fish Bag save)
///
/// Controls (when Fishing Rod is equipped via [K] or Angler HUD):
///   - [K]           Toggle Fishing Rod Stance (Stow / Draw)
///   - Hold [LMB]    : Charge Cast -> Release to throw bobber
///   - Click [LMB]   : Hook Fish on Bite!
///   - Hold/Release [LMB] during Reeling: Control Sweet-Spot Tracker & Tension
///   - [RMB] during Red Surge : Counter Fish Surge (-36% tension, +17% progress)
///   - [J]           Cycle Bait   |   [L] Open Fishpedia Logbook
/// </summary>
[DisallowMultipleComponent]
public sealed class FishingController : MonoBehaviour
{
    public enum FishingState
    {
        StanceOff = 0,
        StanceIdle = 1,
        CastingCharge = 2,
        BobberInFlight = 3,
        WaitingForBite = 4,
        BiteHookWindow = 5,
        ReelingMinigame = 6,
        CatchResult = 7,
    }

    public readonly struct CatchSummary
    {
        public readonly FishSpeciesDef Species;
        public readonly float WeightKg;
        public readonly int SellGold;
        public readonly bool IsNewDiscovery;
        public readonly bool IsNewPersonalBest;
        public readonly bool BagWasFull;
        public readonly FishingZoneKind Zone;
        public readonly FishingTimeOfDay TimeOfDay;
        public readonly FishingWeatherKind Weather;

        public CatchSummary(
            FishSpeciesDef species,
            float weightKg,
            int sellGold,
            bool isNewDiscovery,
            bool isNewPersonalBest,
            bool bagWasFull,
            FishingZoneKind zone,
            FishingTimeOfDay timeOfDay,
            FishingWeatherKind weather)
        {
            Species = species;
            WeightKg = weightKg;
            SellGold = sellGold;
            IsNewDiscovery = isNewDiscovery;
            IsNewPersonalBest = isNewPersonalBest;
            BagWasFull = bagWasFull;
            Zone = zone;
            TimeOfDay = timeOfDay;
            Weather = weather;
        }
    }

    private sealed class WaterRippleInstance
    {
        public GameObject Go;
        public Renderer Rend;
        public float Age;
        public float Duration;
        public float StartScale;
        public float EndScale;
        public Color BaseColor;
    }

    private sealed class SplashDroplet
    {
        public GameObject Go;
        public Vector3 Velocity;
        public float Age;
        public float Duration;
    }

    public static FishingController LocalInstance { get; private set; }
    public static bool IsFishingModeActive => LocalInstance != null && LocalInstance.State != FishingState.StanceOff;
    public static bool IsActivelyFishing => LocalInstance != null &&
        LocalInstance.State != FishingState.StanceOff &&
        LocalInstance.State != FishingState.StanceIdle;

    // ---- Co-op Room Heaviest Catch Record ----
    public struct CoopRoomCatchRecord
    {
        public string AnglerName;
        public string FishName;
        public float WeightKg;
        public FishRarity Rarity;
    }

    public static CoopRoomCatchRecord? CoopHeaviestCatch { get; private set; }

    public static void RecordCoopRoomCatch(string anglerName, string fishName, float weightKg, FishRarity rarity)
    {
        if (!CoopHeaviestCatch.HasValue || weightKg >= CoopHeaviestCatch.Value.WeightKg)
        {
            CoopHeaviestCatch = new CoopRoomCatchRecord
            {
                AnglerName = string.IsNullOrEmpty(anglerName) ? "Angler" : anglerName,
                FishName = fishName ?? "",
                WeightKg = weightKg,
                Rarity = rarity
            };
        }
    }

    // ---- Rebindable Fishing Keys (แยกจาก GameUserSettings.KeyActionCount 9 ปุ่มหลัก) ----
    public static class KeyPrefs
    {
        private const string PrefRod = "FishingKey_RodToggle";
        private const string PrefBait = "FishingKey_BaitCycle";
        private const string PrefLog = "FishingKey_Logbook";

        public static Key RodToggleKey
        {
            get => LoadKey(PrefRod, Key.K);
            set => SaveKey(PrefRod, value);
        }

        public static Key BaitCycleKey
        {
            get => LoadKey(PrefBait, Key.J);
            set => SaveKey(PrefBait, value);
        }

        public static Key LogbookKey
        {
            get => LoadKey(PrefLog, Key.L);
            set => SaveKey(PrefLog, value);
        }

        public static void ResetDefaults()
        {
            PlayerPrefs.DeleteKey(PrefRod);
            PlayerPrefs.DeleteKey(PrefBait);
            PlayerPrefs.DeleteKey(PrefLog);
            PlayerPrefs.Save();
        }

        public static string Label(Key k) => k.ToString().ToUpperInvariant();

        private static Key LoadKey(string pref, Key fallback)
        {
            int raw = PlayerPrefs.GetInt(pref, (int)fallback);
            return Enum.IsDefined(typeof(Key), raw) && raw != (int)Key.None && raw != (int)Key.Space && raw != (int)Key.Escape
                ? (Key)raw
                : fallback;
        }

        private static void SaveKey(string pref, Key k)
        {
            if (k == Key.None || k == Key.Space || k == Key.Escape) return;
            PlayerPrefs.SetInt(pref, (int)k);
            PlayerPrefs.Save();
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        LocalInstance = null;
        CoopHeaviestCatch = null;
    }

    public static bool IsActiveForCombat(PlayerCombat combat)
    {
        if (combat == null || LocalInstance == null) return false;
        return LocalInstance._combat == combat && LocalInstance.State != FishingState.StanceOff;
    }

    public static void ExitLocalFishingMode()
    {
        if (LocalInstance != null && LocalInstance.State != FishingState.StanceOff)
            LocalInstance.ExitFishingMode();
    }

    public static FishingController EnsureForPlayer(PlayerCombat combat)
    {
        if (combat == null) return null;
        if (combat.IsLocallyControlled)
            return EnsureForLocalPlayer(combat);

        FishingController remote = combat.GetComponent<FishingController>();
        if (remote == null)
            remote = combat.gameObject.AddComponent<FishingController>();
        remote.BindRemotePlayer(combat);
        return remote;
    }

    public static FishingController EnsureForLocalPlayer(PlayerCombat combat)
    {
        if (combat == null || !combat.IsLocallyControlled) return null;
        if (LocalInstance != null && LocalInstance._combat == combat)
            return LocalInstance;

        FishingController existing = combat.GetComponent<FishingController>();
        if (existing == null)
            existing = combat.gameObject.AddComponent<FishingController>();

        existing.BindPlayer(combat);
        LocalInstance = existing;

        FishingEnvironment.EnsureExists();
        FishingUI.EnsureExists();
        return existing;
    }

    // Live Inspector Tuning (ปรับตำแหน่งด้ามเบ็ด มุมชี้ และท่าแขนสดๆ ใน Inspector ระหว่าง Play Mode ได้ทันที)
    [Header("Rod Hold & Pose Tuning (ปรับสดใน Inspector ได้เลย)")]
    [SerializeField] private Vector3 rodPalmLocalOffset = new Vector3(-0.005f, -0.005f, 0.005f);
    [SerializeField] private Vector3 rodAimDirection = new Vector3(0.08f, 0.44f, 0.89f);
    [SerializeField] [Range(-180f, 180f)] private float rodRollOffsetDeg = 0f;
    [SerializeField] private Vector3 idleUpperArmDir = new Vector3(0.20f, -0.78f, 0.59f);
    [SerializeField] private Vector3 idleForearmDir = new Vector3(-0.08f, 0.22f, 0.97f);

    // Core references
    private PlayerCombat _combat;
    private PlayerCapsule _capsule;
    private Animator _playerAnimator;
    private readonly System.Random _rng = new System.Random();

    // State machine
    public FishingState State { get; private set; } = FishingState.StanceOff;
    public float CastChargeNormalized { get; private set; }
    public bool AimTargetIsWater { get; private set; }
    public bool AimTargetInHotspot { get; private set; }
    public bool IsBobberInHotspot { get; private set; }
    public FishingZoneKind AimTargetZone { get; private set; }
    public Vector3 AimLandingPoint { get; private set; }

    public float WaitRemainingSeconds { get; private set; }
    public float WaitTotalSeconds { get; private set; }

    public float BiteRemainingSeconds { get; private set; }
    public float BiteTotalSeconds { get; private set; }

    // Reeling minigame telemetry (0..1 normalized coordinates for UI)
    public FishSpeciesDef HookedFish { get; private set; }
    public float MinigameFishPos { get; private set; }
    public float MinigameTrackerPos { get; private set; }
    public float MinigameTrackerSize { get; private set; }
    public float MinigameCatchProgress { get; private set; }
    public float MinigameLineTension { get; private set; }
    public bool MinigameIsHoldingReel { get; private set; }
    public bool MinigameSurgeActive { get; private set; }
    public float MinigameSurgeRemaining { get; private set; }
    public bool MinigameFishInZone { get; private set; }

    public CatchSummary? LastCatchSummary { get; private set; }
    public string StatusToastMessage { get; private set; }
    public float StatusToastUntil { get; private set; }
    public Color StatusToastColor { get; private set; } = Color.white;

    // Internal timers / dynamics
    private bool _weLockedMovement;
    private float _lastObservedHealth = -1f;
    private float _flightStartTime;
    private float _flightDuration;
    private Vector3 _flightStartPos;
    private Vector3 _flightEndPos;
    private float _bobberSurfaceY;
    private FishingZoneKind _activeWaterZone = FishingZoneKind.Lake;
    private float _nextRippleAt;

    private float _fishTargetPos;
    private float _fishNextDecisionAt;
    private float _fishSpeedBoost;
    private float _trackerVelocity;
    private float _tensionOverloadTimer;
    private float _nextSurgeAt;
    private float _nextReelTickAudioAt;
    private float _catchShownAt;
    private float _suppressKeyUntil;

    // 3D World Visuals
    private Transform _rightUpperArmBone;
    private Transform _rightHandSocket;
    private Transform _rightLowerArmBone;
    private Transform _rightMiddleKnuckleBone;
    private Transform _leftUpperArmBone;
    private Transform _leftLowerArmBone;
    private Transform _leftHandBone;
    private readonly Transform[] _fingerProximal = new Transform[5];
    private readonly Transform[] _fingerIntermediate = new Transform[5];
    private readonly Transform[] _fingerDistal = new Transform[5];
    private float _fishingPoseBlend;
    private float _leftAssistBlend;
    private int _remoteCaughtIdx = -1;
    private int _appliedRodTierAccent = -1;
    private Material _rodTipAccentMat;
    private GameObject _rodTipAccentObj;
    private GameObject _rodPivotObj;
    private GameObject _rodInstance;
    private Animator _rodAnimator;
    private Transform _rodGripAnchor;
    private Transform _rodTipAnchor;
    private Quaternion _rodBaseLocalRot = Quaternion.identity;
    private Quaternion _rodBendLocalRot = Quaternion.identity;
    private bool _syncedBagRod;

    private GameObject _bobberObj;
    private LineRenderer _fishingLine;
    private GameObject _aimMarkerObj;
    private Renderer _aimMarkerRend;
    private Material _aimMarkerMat;

    private GameObject _caughtFishShowObj;
    private Vector3 _caughtFishStartPos;
    private float _caughtFishAnimAge;

    private readonly List<WaterRippleInstance> _ripples = new List<WaterRippleInstance>(16);
    private readonly List<SplashDroplet> _droplets = new List<SplashDroplet>(32);

    private Material _lineMat;
    private Material _bobberRedMat;
    private Material _bobberWhiteMat;
    private Material _rippleMatTemplate;
    private Material _dropletMat;
    private Texture2D _ringTex;

    public void BindPlayer(PlayerCombat combat)
    {
        _combat = combat;
        _capsule = combat != null ? combat.GetComponent<PlayerCapsule>() : null;
        _playerAnimator = combat != null ? combat.GetComponentInChildren<Animator>() : null;
        if (_combat != null)
            _lastObservedHealth = _combat.NetworkHealth;
        LocalInstance = this;
    }

    public void BindRemotePlayer(PlayerCombat combat)
    {
        _combat = combat;
        _capsule = null;
        _playerAnimator = combat != null ? combat.GetComponentInChildren<Animator>() : null;
    }

    private void OnDisable()
    {
        ReleaseMovementLockIfOwned();
        CleanupAllWorldVisuals();
        if (LocalInstance == this) LocalInstance = null;
    }

    private void OnDestroy()
    {
        ReleaseMovementLockIfOwned();
        CleanupAllWorldVisuals();
        CleanupSharedMaterials();
        if (LocalInstance == this) LocalInstance = null;
    }

    private void Update()
    {
        if (_combat == null) return;

        if (!_combat.IsLocallyControlled)
        {
            UpdateRemotePeerFishingVisuals();
            return;
        }

        if (!_syncedBagRod && FishingInventoryState.HasRod && InventoryManager.Local != null && InventoryManager.Local.IsActivated)
        {
            _syncedBagRod = true;
            InventoryManager.Local.GrantFishingRodToBagAndHotbar(FishingCatalog.GetRod(FishingInventoryState.OwnedRodTier).rodId);
        }

        if (_combat.IsDead)
        {
            if (State != FishingState.StanceOff)
                ExitFishingMode();
            SyncLocalNetworkedState();
            return;
        }

        // Auto-cancel fishing if player gets hit while casting/reeling
        float hp = _combat.NetworkHealth;
        if (_lastObservedHealth > 0f && hp < _lastObservedHealth - 0.5f && IsActivelyFishing)
        {
            ShowToast(
                GameLocalization.T("Interrupted! Rod stowed.", "ถูกโจมตี! เก็บเบ็ดอัตโนมัติ"),
                new Color(1f, 0.45f, 0.3f, 1f),
                2.5f);
            ExitFishingMode();
        }
        _lastObservedHealth = hp;

        // Close / cancel if major UI panels open
        bool uiBlocking = (InventoryUI.Instance != null && InventoryUI.Instance.IsOpen) ||
                          (MapManager.Instance != null && MapManager.Instance.IsWorldMapOpen) ||
                          (FishingUI.Instance != null && FishingUI.Instance.IsNpcModalOpen);

        if (uiBlocking)
        {
            if (IsActivelyFishing && State != FishingState.CatchResult)
                ReturnToIdle();
            // ซ่อนโมเดลเบ็ดชั่วคราวตอนเปิดสมุดกระเป๋า [I] เพื่อไม่ให้ติดไปในหน้าพรีวิวตัวละคร 3D
            if (State != FishingState.StanceOff)
                SetRodVisible(false);
            UpdateRipplesAndDroplets(Time.deltaTime);
            SyncLocalNetworkedState();
            return;
        }
        else if (State != FishingState.StanceOff)
        {
            SetRodVisible(true);
        }

        PollRodToggleInput();
        UpdateStateMachine();
        UpdateVisuals();
        UpdateRipplesAndDroplets(Time.deltaTime);
        UpdateCaughtFishShowcase(Time.deltaTime);
        SyncLocalNetworkedState();
    }

    private void SyncLocalNetworkedState()
    {
        if (_combat == null || _combat.Object == null || !_combat.Object.IsValid || !_combat.Object.HasStateAuthority)
            return;

        _combat.NetworkFishingState = (byte)State;
        _combat.NetworkFishingRodTier = (byte)FishingInventoryState.EquippedRodTier;
        _combat.NetworkFishingTension = State == FishingState.ReelingMinigame ? MinigameLineTension : 0f;

        if (State >= FishingState.BobberInFlight && State <= FishingState.ReelingMinigame && _bobberObj != null && _bobberObj.activeSelf)
            _combat.NetworkFishingBobberPos = _bobberObj.transform.position;
        else
            _combat.NetworkFishingBobberPos = AimLandingPoint;

        _combat.NetworkCaughtFishIndex = (State == FishingState.CatchResult && HookedFish != null)
            ? FishingCatalog.FindSpeciesIndex(HookedFish.fishId)
            : -1;
    }

    private void UpdateRemotePeerFishingVisuals()
    {
        if (_combat == null || _combat.IsDead)
        {
            State = FishingState.StanceOff;
            HideBobberAndLine();
            SetRodVisible(false);
            if (_remoteCaughtIdx != -1)
            {
                _remoteCaughtIdx = -1;
                ClearCaughtFishShowcase();
            }
            UpdateRipplesAndDroplets(Time.deltaTime);
            return;
        }

        byte raw = _combat.NetworkFishingState;
        FishingState remoteState = raw <= (byte)FishingState.CatchResult ? (FishingState)raw : FishingState.StanceOff;
        State = remoteState;
        MinigameLineTension = _combat.NetworkFishingTension;

        if (remoteState == FishingState.StanceOff)
        {
            HideBobberAndLine();
            SetRodVisible(false);
        }
        else
        {
            EnsureRodVisual();
            SetRodVisible(true);

            bool showRemoteBobber = remoteState >= FishingState.BobberInFlight && remoteState <= FishingState.ReelingMinigame;
            if (showRemoteBobber)
            {
                EnsureBobberAndLine();
                if (_bobberObj != null)
                {
                    if (!_bobberObj.activeSelf)
                    {
                        _bobberObj.SetActive(true);
                        _bobberObj.transform.position = _combat.NetworkFishingBobberPos;
                    }
                    else
                    {
                        _bobberObj.transform.position = Vector3.Lerp(_bobberObj.transform.position, _combat.NetworkFishingBobberPos, Time.deltaTime * 16f);
                    }
                }
                if (_fishingLine != null && !_fishingLine.enabled)
                    _fishingLine.enabled = true;

                if (Time.time >= _nextRippleAt && (remoteState == FishingState.WaitingForBite || remoteState == FishingState.ReelingMinigame) && _bobberObj != null)
                {
                    _nextRippleAt = Time.time + (remoteState == FishingState.ReelingMinigame ? 0.45f : 1.1f);
                    Vector3 bp = _bobberObj.transform.position;
                    SpawnWaterRipple(new Vector3(bp.x, bp.y + 0.02f, bp.z), 0.25f, 1.5f, 0.8f, new Color(0.82f, 0.95f, 1f, 0.60f));
                }
            }
            else
            {
                HideBobberAndLine();
            }

            UpdateVisuals();
        }

        int caughtIdx = _combat.NetworkCaughtFishIndex;
        if (caughtIdx != _remoteCaughtIdx)
        {
            _remoteCaughtIdx = caughtIdx;
            if (caughtIdx >= 0 && caughtIdx < FishingCatalog.AllFish.Length)
            {
                var f = FishingCatalog.AllFish[caughtIdx];
                SpawnCaughtFishShowcase(f, (f.minWeightKg + f.maxWeightKg) * 0.5f);
            }
            else
            {
                ClearCaughtFishShowcase();
            }
        }

        UpdateCaughtFishShowcase(Time.deltaTime);
        UpdateRipplesAndDroplets(Time.deltaTime);
    }

    private void LateUpdate()
    {
        // จัดท่าทางแขนขวาและกำนิ้วมือให้จับด้ามเบ็ดจริง แล้วค่อยล็อกด้ามเบ็ดเข้าฝ่ามือหลัง Animator ทำงานทุกเฟรม
        bool uiBlocksLocalPose = _combat != null && _combat.IsLocallyControlled &&
            ((InventoryUI.Instance != null && InventoryUI.Instance.IsOpen) ||
             (MapManager.Instance != null && MapManager.Instance.IsWorldMapOpen) ||
             (FishingUI.Instance != null && FishingUI.Instance.IsNpcModalOpen));

        bool wantPose = _combat != null && !_combat.IsDead && State != FishingState.StanceOff && !uiBlocksLocalPose;
        _fishingPoseBlend = Mathf.MoveTowards(_fishingPoseBlend, wantPose ? 1f : 0f, Time.deltaTime * 6.5f);

        bool wantLeftAssist = wantPose && (State == FishingState.ReelingMinigame || State == FishingState.BiteHookWindow);
        _leftAssistBlend = Mathf.MoveTowards(_leftAssistBlend, wantLeftAssist ? 1f : 0f, Time.deltaTime * 6.0f);

        if (_fishingPoseBlend > 0.001f)
            ApplyProceduralFishingArmAndFingerPose();

        UpdateRodTierAccentVisual();
        SyncRodToRightPalmAndUpdateLine();
    }

    public void ToggleFishingModeForHotbar(int rodTier)
    {
        if (FishingInventoryState.HasRod)
            FishingInventoryState.SetEquippedRodTier(rodTier);
        ToggleFishingMode();
    }

    public bool ToggleFishingMode()
    {
        if (_combat == null || _combat.IsDead) return false;

        if (State != FishingState.StanceOff)
        {
            ExitFishingMode();
            return false;
        }

        if (!FishingInventoryState.HasRod)
        {
            ShowToast(
                GameLocalization.T(
                    "No fishing rod yet! Talk to Angler Kai [G] by the lake for a FREE rod.",
                    "ยังไม่มีเบ็ดตกปลา! ไปคุยกับลุงไคชาวประมงริมบึง [G] เพื่อรับเบ็ดฟรี"),
                new Color(1f, 0.85f, 0.35f, 1f),
                4.2f);
            return false;
        }

        if (_combat.IsAttackLocked)
            return false;

        if (_combat.IsWeaponDrawn)
            _combat.TrySetWeaponDrawn(false);

        EnsureRodVisual();
        SetRodVisible(true);
        State = FishingState.StanceIdle;
        ReleaseMovementLockIfOwned();
        PlayRodAnimation("ReelIn");
        ShowToast(
            GameLocalization.T(
                "Fishing Rod Ready — Hold [LMB] near water to cast!",
                "ถือเบ็ดแล้ว! กด [คลิกซ้าย] ค้างริมน้ำเพื่อเหวี่ยงเบ็ด"),
            new Color(0.55f, 0.92f, 1f, 1f),
            3.0f);
        return true;
    }

    public void ExitFishingMode()
    {
        ReleaseMovementLockIfOwned();
        ClearCaughtFishShowcase();
        HideBobberAndLine();
        HideAimMarker();
        SetRodVisible(false);
        HookedFish = null;
        MinigameSurgeActive = false;
        State = FishingState.StanceOff;
    }

    public void DismissCatchPopup()
    {
        if (State == FishingState.CatchResult)
        {
            ClearCaughtFishShowcase();
            ReturnToIdle();
        }
    }

    public void ReturnToIdle()
    {
        ReleaseMovementLockIfOwned();
        HideBobberAndLine();
        HookedFish = null;
        MinigameSurgeActive = false;
        CastChargeNormalized = 0f;
        _suppressKeyUntil = Time.time + 0.18f;
        if (State != FishingState.StanceOff)
        {
            State = FishingState.StanceIdle;
            SetRodVisible(true);
            PlayRodAnimation("ReelIn");
        }
    }

    private void PollRodToggleInput()
    {
        if (!Application.isFocused || GameplayInput.IsBlocked || IsAnyTextFieldFocused()) return;

        var kb = Keyboard.current;
        if (kb == null) return;

        if (kb[KeyPrefs.RodToggleKey].wasPressedThisFrame)
        {
            if (State == FishingState.CatchResult)
            {
                DismissCatchPopup();
                ExitFishingMode();
                return;
            }
            ToggleFishingMode();
            return;
        }

        if (kb.escapeKey.wasPressedThisFrame && State != FishingState.StanceOff)
        {
            if (State == FishingState.CatchResult)
                DismissCatchPopup();
            else if (IsActivelyFishing)
                ReturnToIdle();
            else
                ExitFishingMode();
        }
    }

    private void UpdateStateMachine()
    {
        if (State == FishingState.StanceOff)
        {
            HideAimMarker();
            return;
        }

        // Update live water aim preview whenever Idle or Charging
        if (State == FishingState.StanceIdle || State == FishingState.CastingCharge)
        {
            UpdateAimTargetSample(State == FishingState.CastingCharge ? CastChargeNormalized : 0.45f);
            UpdateAimMarkerVisual();
        }
        else
        {
            HideAimMarker();
        }

        switch (State)
        {
            case FishingState.StanceIdle:
                HandleIdleState();
                break;
            case FishingState.CastingCharge:
                HandleCastingChargeState();
                break;
            case FishingState.BobberInFlight:
                HandleBobberInFlightState();
                break;
            case FishingState.WaitingForBite:
                HandleWaitingForBiteState();
                break;
            case FishingState.BiteHookWindow:
                HandleBiteHookWindowState();
                break;
            case FishingState.ReelingMinigame:
                HandleReelingMinigameState();
                break;
            case FishingState.CatchResult:
                HandleCatchResultState();
                break;
        }
    }

    private void HandleIdleState()
    {
        ReleaseMovementLockIfOwned();
        if (Time.time < _suppressKeyUntil) return;
        if (!CanPollActionKeys()) return;

        if (WasPrimaryActionPressed())
        {
            CastChargeNormalized = 0.08f;
            State = FishingState.CastingCharge;
            EngageMovementLock();
            PlayRodAnimation("ReelOut");
        }
    }

    private void HandleCastingChargeState()
    {
        EngageMovementLock();
        FaceTowardAimDirection();

        if (IsPrimaryActionHeld())
        {
            CastChargeNormalized = Mathf.Min(1f, CastChargeNormalized + Time.deltaTime * 1.15f);
            return;
        }

        // Released -> Throw Bobber!
        UpdateAimTargetSample(CastChargeNormalized);
        LaunchBobberCast();
    }

    private void LaunchBobberCast()
    {
        EnsureRodVisual();
        EnsureBobberAndLine();

        Vector3 startPos = _rodTipAnchor != null
            ? _rodTipAnchor.position
            : transform.position + Vector3.up * 1.7f + transform.forward * 0.8f;

        _flightStartPos = startPos;
        _flightEndPos = AimLandingPoint;
        _flightStartTime = Time.time;
        float dist = Vector3.Distance(_flightStartPos, _flightEndPos);
        _flightDuration = Mathf.Clamp(0.28f + dist * 0.025f, 0.30f, 0.72f);

        if (_bobberObj != null)
        {
            _bobberObj.SetActive(true);
            _bobberObj.transform.position = _flightStartPos;
        }
        if (_fishingLine != null)
            _fishingLine.enabled = true;

        State = FishingState.BobberInFlight;
        GameAudioManager.PlayFishingSfx(GameAudioManager.FishingAudioCue.Cast);
    }

    private void HandleBobberInFlightState()
    {
        EngageMovementLock();

        float t = Mathf.Clamp01((Time.time - _flightStartTime) / Mathf.Max(0.05f, _flightDuration));
        float arcHeight = Mathf.Lerp(1.1f, 3.2f, CastChargeNormalized) * 4f * t * (1f - t);
        Vector3 pos = Vector3.Lerp(_flightStartPos, _flightEndPos, t);
        pos.y += arcHeight;

        if (_bobberObj != null)
            _bobberObj.transform.position = pos;

        if (t < 1f) return;

        // Landed! Validate water zone
        FishingEnvironment env = FishingEnvironment.EnsureExists();
        if (env != null && env.IsPointOverWater(_flightEndPos, out float waterY, out FishingZoneKind zone))
        {
            _bobberSurfaceY = waterY;
            _activeWaterZone = zone;
            if (_bobberObj != null)
                _bobberObj.transform.position = new Vector3(_flightEndPos.x, waterY + 0.02f, _flightEndPos.z);

            SpawnWaterRipple(new Vector3(_flightEndPos.x, waterY + 0.04f, _flightEndPos.z), 0.35f, 2.3f, 0.85f, new Color(0.85f, 0.96f, 1f, 0.85f));
            SpawnSplashDroplets(new Vector3(_flightEndPos.x, waterY + 0.06f, _flightEndPos.z), 9, 3.2f);
            GameAudioManager.PlayFishingSfx(GameAudioManager.FishingAudioCue.Splash);

            // Calculate wait duration reduced by Rod, Bait & Hotspot
            IsBobberInHotspot = env.IsPointInHotspot(_flightEndPos);
            FishingRodSpec rod = FishingCatalog.GetRod(FishingInventoryState.EquippedRodTier);
            FishingBaitSpec bait = FishingCatalog.GetBait(FishingInventoryState.EquippedBaitId);
            float rawWait = Mathf.Lerp(3.2f, 8.6f, (float)_rng.NextDouble());
            float speedFactor = Mathf.Max(0.28f, 1f - rod.waitReductionRatio - (bait != null ? bait.waitSpeedBonus : 0f));
            if (IsBobberInHotspot)
            {
                speedFactor *= 0.72f;
                ShowToast(GameLocalization.T("★ Hotspot! Faster bite & +35% Rare Luck!", "★ วงฝูงปลา! ปลากินไวขึ้น & โอกาสหายาก +35%!"), new Color(0.35f, 0.96f, 0.88f, 1f), 2.4f);
            }
            WaitTotalSeconds = Mathf.Clamp(rawWait * speedFactor, 0.95f, 9.0f);
            WaitRemainingSeconds = WaitTotalSeconds;
            _nextRippleAt = Time.time + 0.75f;

            State = FishingState.WaitingForBite;
        }
        else
        {
            GameAudioManager.PlayFishingSfx(GameAudioManager.FishingAudioCue.ReelTick, 0.7f);
            ShowToast(
                GameLocalization.T(
                    "Landed on dry ground! Cast into the pond/water.",
                    "ทุ่นตกบนบก! ต้องเหวี่ยงเบ็ดให้ลงน้ำ"),
                new Color(1f, 0.56f, 0.32f, 1f),
                2.6f);
            ReturnToIdle();
        }
    }

    private void HandleWaitingForBiteState()
    {
        EngageMovementLock();

        // Allow manual early cancel with click after short grace
        if (Time.time > _flightStartTime + _flightDuration + 0.35f && CanPollActionKeys() && WasPrimaryActionPressed())
        {
            ShowToast(GameLocalization.T("Reeled line back in.", "เก็บสายเบ็ดกลับ"), new Color(0.82f, 0.88f, 0.94f, 1f), 1.6f);
            ReturnToIdle();
            return;
        }

        WaitRemainingSeconds -= Time.deltaTime;

        // Gentle bobbing & ripple cadence
        if (_bobberObj != null)
        {
            float bobY = Mathf.Sin(Time.time * 3.1f) * 0.032f;
            float teaserNibble = (WaitRemainingSeconds < 1.1f) ? Mathf.Sin(Time.time * 18f) * 0.018f : 0f;
            _bobberObj.transform.position = new Vector3(_flightEndPos.x, _bobberSurfaceY + 0.02f + bobY + teaserNibble, _flightEndPos.z);
        }

        if (Time.time >= _nextRippleAt)
        {
            _nextRippleAt = Time.time + (WaitRemainingSeconds < 1.2f ? 0.42f : 1.05f);
            SpawnWaterRipple(new Vector3(_flightEndPos.x, _bobberSurfaceY + 0.03f, _flightEndPos.z), 0.25f, 1.45f, 0.95f, new Color(0.8f, 0.95f, 1f, 0.6f));
        }

        if (WaitRemainingSeconds <= 0f)
        {
            TriggerFishBite();
        }
    }

    private void TriggerFishBite()
    {
        FishingEnvironment env = FishingEnvironment.EnsureExists();
        FishingTimeOfDay timeOfDay = env != null ? env.CurrentTimeOfDay : FishingTimeOfDay.Day;
        FishingWeatherKind weather = env != null ? env.CurrentWeather : FishingWeatherKind.Clear;

        string activeBait = FishingInventoryState.ConsumeActiveBaitForCast();
        if (!string.IsNullOrEmpty(activeBait) && FishingInventoryState.GetBaitCount(activeBait) <= 0)
        {
            var usedSpec = FishingCatalog.GetBait(activeBait);
            string bName = usedSpec != null ? GameLocalization.T(usedSpec.nameEn, usedSpec.nameTh) : activeBait;
            ShowToast(
                GameLocalization.Tf("Used last {0}! Press [J] or visit Kai for more bait.", "ใช้ {0} ชิ้นสุดท้ายแล้ว! กด [J] เปลี่ยนเหยื่อหรือซื้อเพิ่มที่ลุงไค", bName),
                new Color(1f, 0.78f, 0.35f, 1f),
                3.0f);
        }
        float hotspotLuck = IsBobberInHotspot ? 0.35f : 0f;
        HookedFish = FishingCatalog.RollFishForCast(
            _activeWaterZone,
            timeOfDay,
            weather,
            FishingInventoryState.EquippedRodTier,
            activeBait,
            _rng,
            hotspotLuck);
        if (IsBobberInHotspot && env != null)
            env.NotifyHotspotCatchUsed();

        BiteTotalSeconds = 1.68f;
        BiteRemainingSeconds = BiteTotalSeconds;

        Vector3 splashPos = new Vector3(_flightEndPos.x, _bobberSurfaceY + 0.05f, _flightEndPos.z);
        SpawnWaterRipple(splashPos, 0.3f, 2.8f, 0.7f, new Color(1f, 0.88f, 0.35f, 0.92f));
        SpawnSplashDroplets(splashPos, 15, 4.4f);
        GameAudioManager.PlayFishingSfx(GameAudioManager.FishingAudioCue.Bite);
        if (_combat != null)
            _combat.TriggerLocalDirectionalHitFeedback(Vector3.down, 0f, 0.14f, 0.18f, 0f);

        State = FishingState.BiteHookWindow;
    }

    private void HandleBiteHookWindowState()
    {
        EngageMovementLock();
        BiteRemainingSeconds -= Time.deltaTime;

        if (_bobberObj != null)
        {
            float plunge = -0.14f + Mathf.Sin(Time.time * 30f) * 0.05f;
            _bobberObj.transform.position = new Vector3(_flightEndPos.x, _bobberSurfaceY + plunge, _flightEndPos.z);
        }

        if (CanPollActionKeys() && WasPrimaryActionPressed())
        {
            BeginReelingMinigame();
            return;
        }

        if (BiteRemainingSeconds <= 0f)
        {
            ShowToast(
                GameLocalization.T("Too slow! The fish got away!", "ตวัดเบ็ดไม่ทัน! ปลาหนีไปแล้ว"),
                new Color(1f, 0.55f, 0.35f, 1f),
                2.5f);
            GameAudioManager.PlayFishingSfx(GameAudioManager.FishingAudioCue.Splash, 0.65f);
            ReturnToIdle();
        }
    }

    private void BeginReelingMinigame()
    {
        FishingRodSpec rod = FishingCatalog.GetRod(FishingInventoryState.EquippedRodTier);
        FishingReelSpec reel = FishingCatalog.GetReel(FishingInventoryState.EquippedReelTier);

        float wild = HookedFish.wildness;
        MinigameTrackerSize = Mathf.Clamp(0.26f * reel.trackerHeightScale - wild * 0.035f, 0.16f, 0.40f);
        MinigameTrackerPos = 0.48f;
        MinigameFishPos = 0.50f;
        _fishTargetPos = 0.62f;
        _fishNextDecisionAt = Time.time + 0.45f;
        _fishSpeedBoost = 1f;
        _trackerVelocity = 0f;

        MinigameCatchProgress = 0.28f;
        MinigameLineTension = 0.22f;
        _tensionOverloadTimer = 0f;

        MinigameSurgeActive = false;
        MinigameSurgeRemaining = 0f;
        _nextSurgeAt = Time.time + Mathf.Lerp(2.9f, 4.6f, (float)_rng.NextDouble());
        _nextReelTickAudioAt = Time.time + 0.1f;

        PlayRodAnimation("ReelOut");
        GameAudioManager.PlayFishingSfx(GameAudioManager.FishingAudioCue.Splash, 1.05f);
        State = FishingState.ReelingMinigame;
    }

    private void HandleReelingMinigameState()
    {
        EngageMovementLock();

        FishingRodSpec rod = FishingCatalog.GetRod(FishingInventoryState.EquippedRodTier);
        FishingReelSpec reel = FishingCatalog.GetReel(FishingInventoryState.EquippedReelTier);

        float dt = Time.deltaTime;
        bool holdingReel = IsPrimaryActionHeld();
        MinigameIsHoldingReel = holdingReel;

        // 1. Surge QTE trigger & [E] counter
        if (!MinigameSurgeActive && Time.time >= _nextSurgeAt && HookedFish.wildness >= 0.32f)
        {
            MinigameSurgeActive = true;
            MinigameSurgeRemaining = 1.85f;
            GameAudioManager.PlayFishingSfx(GameAudioManager.FishingAudioCue.Bite, 0.78f);
        }

        if (MinigameSurgeActive)
        {
            MinigameSurgeRemaining -= dt;
            var mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.wasPressedThisFrame && !GameplayInput.IsBlocked)
            {
                // Successful QTE Counter!
                MinigameSurgeActive = false;
                MinigameLineTension = Mathf.Max(0.05f, MinigameLineTension - 0.36f);
                MinigameCatchProgress = Mathf.Min(1f, MinigameCatchProgress + 0.17f);
                _tensionOverloadTimer = 0f;
                _nextSurgeAt = Time.time + Mathf.Lerp(3.4f, 5.4f, (float)_rng.NextDouble());

                Vector3 bPos = _bobberObj != null ? _bobberObj.transform.position : _flightEndPos;
                SpawnWaterRipple(bPos, 0.3f, 2.5f, 0.75f, new Color(0.45f, 1f, 0.75f, 0.9f));
                SpawnSplashDroplets(bPos, 12, 4.2f);
                GameAudioManager.PlayFishingSfx(GameAudioManager.FishingAudioCue.Splash, 0.95f);
                if (_combat != null)
                    _combat.TriggerLocalDirectionalHitFeedback(transform.forward, 0f, 0.18f, 0.18f, 1.2f);
            }
            else if (MinigameSurgeRemaining <= 0f)
            {
                MinigameSurgeActive = false;
                _nextSurgeAt = Time.time + Mathf.Lerp(3.2f, 5.0f, (float)_rng.NextDouble());
            }
        }

        // 2. Fish AI position movement (balanced so Tracker speed 2.12/s can always pursue even Legendary fish!)
        if (Time.time >= _fishNextDecisionAt)
        {
            float decisionDelay = Mathf.Lerp(0.38f, 1.05f, 1f - HookedFish.wildness * 0.45f) + (float)_rng.NextDouble() * 0.45f;
            _fishNextDecisionAt = Time.time + decisionDelay;
            float span = Mathf.Lerp(0.16f, 0.42f, Mathf.Clamp01(HookedFish.wildness * 0.55f));
            float offset = ((float)_rng.NextDouble() * 2f - 1f) * span;
            _fishTargetPos = Mathf.Clamp(MinigameFishPos + offset, 0.07f, 0.93f);
            _fishSpeedBoost = (HookedFish.wildness > 0.75f && _rng.NextDouble() < 0.30) ? 1.32f : 1.0f;
        }

        float fishBaseSpeed = (0.28f + HookedFish.wildness * 0.56f) * rod.fishCalmFactor * _fishSpeedBoost;
        if (MinigameSurgeActive) fishBaseSpeed *= 1.22f;
        MinigameFishPos = Mathf.MoveTowards(MinigameFishPos, _fishTargetPos, fishBaseSpeed * dt);

        // 3. Player Tracker Bar physics (Snappy Stardew-style spring feel: v_max ~ 2.12/s)
        float accel = holdingReel ? 6.8f : -5.6f;
        _trackerVelocity += accel * dt;
        _trackerVelocity *= Mathf.Exp(-3.2f * dt);
        _trackerVelocity = Mathf.Clamp(_trackerVelocity, -2.4f, 2.4f);
        MinigameTrackerPos += _trackerVelocity * dt;

        float halfT = MinigameTrackerSize * 0.5f;
        if (MinigameTrackerPos < halfT)
        {
            MinigameTrackerPos = halfT;
            if (_trackerVelocity < 0f) _trackerVelocity *= -0.25f;
        }
        else if (MinigameTrackerPos > 1f - halfT)
        {
            MinigameTrackerPos = 1f - halfT;
            if (_trackerVelocity > 0f) _trackerVelocity = 0f;
        }

        bool inZone = Mathf.Abs(MinigameFishPos - MinigameTrackerPos) <= (halfT + 0.028f);
        MinigameFishInZone = inZone;

        // 4. Line Tension physics (Readable ~2.0-3.0s ramp, rewarding pulse-reeling and [E] counter!)
        if (holdingReel)
        {
            float baseTensionGain = (0.20f + HookedFish.wildness * 0.24f) / Mathf.Max(0.85f, reel.maxTensionCapacity);
            if (!inZone) baseTensionGain *= 1.20f;
            if (MinigameSurgeActive) baseTensionGain *= 1.38f;
            MinigameLineTension = Mathf.Min(1f, MinigameLineTension + baseTensionGain * dt);

            if (Time.time >= _nextReelTickAudioAt)
            {
                _nextReelTickAudioAt = Time.time + (MinigameLineTension > 0.72f ? 0.14f : 0.24f);
                GameAudioManager.PlayFishingSfx(GameAudioManager.FishingAudioCue.ReelTick, 0.55f + MinigameLineTension * 0.35f);
            }
        }
        else
        {
            float drain = 0.48f * Mathf.Max(0.9f, reel.maxTensionCapacity * 0.9f);
            MinigameLineTension = Mathf.Max(0f, MinigameLineTension - drain * dt);
        }

        if (MinigameLineTension >= 0.985f)
        {
            _tensionOverloadTimer += dt;
            if (_tensionOverloadTimer >= 0.42f)
            {
                GameAudioManager.PlayFishingSfx(GameAudioManager.FishingAudioCue.LineSnap);
                ShowToast(
                    GameLocalization.T(
                        "LINE SNAPPED! Release [LMB] briefly when tension turns red.",
                        "สายเอ็นขาด! ปล่อยเมาส์พักจังหวะเมื่อเกจแรงตึงขึ้นสีแดง"),
                    new Color(1f, 0.32f, 0.30f, 1f),
                    3.2f);
                ReturnToIdle();
                return;
            }
        }
        else
        {
            _tensionOverloadTimer = Mathf.Max(0f, _tensionOverloadTimer - dt * 1.5f);
        }

        // 5. Catch Progress
        if (inZone)
        {
            float gainRate = (0.25f + reel.reelSpeedBonus * 0.17f) * (holdingReel ? 1.15f : 0.78f);
            MinigameCatchProgress += gainRate * dt;
        }
        else
        {
            float decayRate = 0.105f * (0.65f + HookedFish.wildness * 0.48f);
            MinigameCatchProgress -= decayRate * dt;
        }

        // Bobber water fight animation + ripples
        if (_bobberObj != null)
        {
            Vector3 playerPos = transform.position;
            Vector3 toPlayer = (new Vector3(playerPos.x, _bobberSurfaceY, playerPos.z) - new Vector3(_flightEndPos.x, _bobberSurfaceY, _flightEndPos.z));
            float totalD = toPlayer.magnitude;
            Vector3 pullDir = totalD > 0.5f ? toPlayer.normalized : -transform.forward;
            float pullDist = Mathf.Lerp(0f, Mathf.Max(0f, totalD - 2.6f), MinigameCatchProgress * 0.65f);
            float thrash = Mathf.Sin(Time.time * (8f + HookedFish.wildness * 10f)) * (0.28f + HookedFish.wildness * 0.55f);
            Vector3 side = Vector3.Cross(Vector3.up, pullDir);

            Vector3 activeBobberPos = new Vector3(_flightEndPos.x, _bobberSurfaceY - 0.06f, _flightEndPos.z)
                                      + pullDir * pullDist
                                      + side * thrash;
            _bobberObj.transform.position = activeBobberPos;

            if (Time.time >= _nextRippleAt)
            {
                _nextRippleAt = Time.time + 0.32f;
                SpawnWaterRipple(new Vector3(activeBobberPos.x, _bobberSurfaceY + 0.03f, activeBobberPos.z), 0.25f, 1.8f, 0.55f, new Color(0.92f, 0.98f, 1f, 0.72f));
                if (MinigameSurgeActive || _rng.NextDouble() < 0.35)
                    SpawnSplashDroplets(activeBobberPos + Vector3.up * 0.06f, 5, 2.8f);
            }
        }

        if (MinigameCatchProgress >= 1f)
        {
            CompleteCatch();
            return;
        }

        if (MinigameCatchProgress <= 0f)
        {
            GameAudioManager.PlayFishingSfx(GameAudioManager.FishingAudioCue.Splash, 0.75f);
            ShowToast(
                GameLocalization.T("The fish slipped off the hook!", "ปลาหลุดจากเบ็ดแล้ว!"),
                new Color(1f, 0.55f, 0.35f, 1f),
                2.6f);
            ReturnToIdle();
        }
    }

    private void CompleteCatch()
    {
        FishingEnvironment env = FishingEnvironment.EnsureExists();
        FishingTimeOfDay tod = env != null ? env.CurrentTimeOfDay : FishingTimeOfDay.Day;
        FishingWeatherKind weather = env != null ? env.CurrentWeather : FishingWeatherKind.Clear;

        FishingCatalog.RollWeightAndValue(
            HookedFish,
            FishingInventoryState.EquippedRodTier,
            out float weightKg,
            out int sellGold,
            _rng);

        FishingInventoryState.RecordCatch(
            HookedFish,
            weightKg,
            sellGold,
            _activeWaterZone,
            out bool isNewDiscovery,
            out bool isNewBest,
            out bool bagFull);

        LastCatchSummary = new CatchSummary(
            HookedFish,
            weightKg,
            sellGold,
            isNewDiscovery,
            isNewBest,
            bagFull,
            _activeWaterZone,
            tod,
            weather);

        bool isRarePlus = HookedFish.rarity >= FishRarity.Rare;
        GameAudioManager.PlayFishingSfx(isRarePlus ? GameAudioManager.FishingAudioCue.CatchRare : GameAudioManager.FishingAudioCue.CatchNormal);
        if (_combat != null && isRarePlus)
        {
            _combat.TriggerLocalDirectionalHitFeedback(Vector3.up, 0f, 0.24f, 0.28f, 2.0f);
            if (_combat.Object != null && _combat.Object.IsValid && _combat.Runner != null && _combat.Runner.IsRunning)
            {
                string fTitle = GameLocalization.T(HookedFish.nameEn, HookedFish.nameTh);
                _combat.RPC_BroadcastFishingCatch(fTitle, weightKg, (int)HookedFish.rarity);
            }
        }

        SpawnCaughtFishShowcase(HookedFish, weightKg);
        HideBobberAndLine();
        MinigameSurgeActive = false;
        PlayRodAnimation("ReelIn");
        _catchShownAt = Time.time;
        State = FishingState.CatchResult;
    }

    private void HandleCatchResultState()
    {
        EngageMovementLock();
        if (Time.time < _catchShownAt + 0.55f) return;
        if (!CanPollActionKeys()) return;

        var kb = Keyboard.current;
        if (WasPrimaryActionPressed() || (kb != null && kb.enterKey.wasPressedThisFrame))
        {
            DismissCatchPopup();
        }
    }

    // ------------------------------------------------------------------ Aim & Water Validation

    private void UpdateAimTargetSample(float charge01)
    {
        FishingRodSpec rod = FishingCatalog.GetRod(FishingInventoryState.EquippedRodTier);
        float distance = Mathf.Lerp(4.2f, rod.maxCastDistance, Mathf.Clamp01(charge01));

        Vector3 aimDir = ResolveAimHorizontalForward();
        Vector3 targetXZ = transform.position + aimDir * distance;

        FishingEnvironment env = FishingEnvironment.EnsureExists();
        if (env != null && env.IsPointOverWater(targetXZ, out float waterY, out FishingZoneKind zone))
        {
            AimTargetIsWater = true;
            AimTargetInHotspot = env.IsPointInHotspot(targetXZ);
            AimTargetZone = zone;
            AimLandingPoint = new Vector3(targetXZ.x, waterY, targetXZ.z);
        }
        else
        {
            AimTargetIsWater = false;
            AimTargetInHotspot = false;
            AimTargetZone = FishingZoneKind.Lake;
            float groundY = SandboxWorldSpawner.SampleGroundY(targetXZ, transform.position.y);
            AimLandingPoint = new Vector3(targetXZ.x, groundY, targetXZ.z);
        }
    }

    private Vector3 ResolveAimHorizontalForward()
    {
        if (_capsule != null && _capsule.MovementReference != null)
        {
            Vector3 f = _capsule.MovementReference.forward;
            f.y = 0f;
            if (f.sqrMagnitude > 0.001f) return f.normalized;
        }
        Vector3 charF = transform.forward;
        charF.y = 0f;
        return charF.sqrMagnitude > 0.001f ? charF.normalized : Vector3.forward;
    }

    private void FaceTowardAimDirection()
    {
        Vector3 dir = ResolveAimHorizontalForward();
        if (dir.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir, Vector3.up), Time.deltaTime * 14f);
    }

    // ------------------------------------------------------------------ 3D Rod, Line, Bobber, Showcase

    private void EnsureRodVisual()
    {
        if (_rodPivotObj != null) return;

        ResolveHandPalmBones();
        _rodPivotObj = new GameObject("FishingRodPivot");
        // ผูก Pivot ไว้ที่ Root (สเกล 1,1,1) แล้วล็อกตำแหน่งตามฝ่ามือขวาใน LateUpdate เพื่อไม่ให้สเกลกระดูก 21.75x ทำให้เบ็ดลอยออกนอกมือ!
        _rodPivotObj.transform.SetParent(transform, false);
        _rodPivotObj.transform.position = Vector3.zero;
        _rodPivotObj.transform.rotation = Quaternion.identity;
        _rodPivotObj.transform.localScale = Vector3.one;

        GameObject prefab = FishingAssetCatalog.ResolveRodPrefab();
        if (prefab != null)
        {
            // สร้างใน World Space บริสุทธิ์ (parent = null, scale = 1) ก่อนคำนวณด้าม/ปลายแล้วค่อยสวมลงมือ
            _rodInstance = Instantiate(prefab, Vector3.zero, Quaternion.identity);
            _rodInstance.name = "EquippedFishingRod";
            _rodAnimator = _rodInstance.GetComponentInChildren<Animator>();
            // ปิด FBX Animator ที่เลื่อน Root/Bone ออกนอกมือ แล้วใช้การงอเชิงหัตถการแทนเพื่อให้ด้ามเบ็ดติดมือ 100%
            if (_rodAnimator != null)
            {
                _rodAnimator.applyRootMotion = false;
                _rodAnimator.enabled = false;
            }
            NormalizeRodTransformAndCreateTip(_rodInstance, _rodPivotObj.transform);
        }
        else
        {
            GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            shaft.name = "FallbackRodShaft";
            Destroy(shaft.GetComponent<Collider>());
            shaft.transform.SetParent(_rodPivotObj.transform, false);
            shaft.transform.localScale = new Vector3(0.035f, 0.95f, 0.035f);
            shaft.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            shaft.transform.localPosition = new Vector3(0f, 0f, 0.95f);
            _rodInstance = shaft;

            GameObject grip = new GameObject("RodGripAnchor");
            grip.transform.SetParent(_rodInstance.transform, false);
            grip.transform.localPosition = new Vector3(0f, -0.95f, 0f);
            _rodGripAnchor = grip.transform;

            GameObject tip = new GameObject("RodTipAnchor");
            tip.transform.SetParent(_rodPivotObj.transform, false);
            tip.transform.localPosition = new Vector3(0f, 0f, 1.90f);
            _rodTipAnchor = tip.transform;
        }

        _rodBendLocalRot = Quaternion.identity;
        SyncRodToRightPalmAndUpdateLine();
        _rodBaseLocalRot = _rodPivotObj.transform.localRotation;
    }

    private void ResolveHandPalmBones()
    {
        if (_rightHandSocket != null) return;

        if (_playerAnimator != null && _playerAnimator.isHuman)
        {
            Transform hand = _playerAnimator.GetBoneTransform(HumanBodyBones.RightHand);
            if (hand != null)
            {
                _rightHandSocket = hand;
                _rightUpperArmBone = _playerAnimator.GetBoneTransform(HumanBodyBones.RightUpperArm);
                _rightLowerArmBone = _playerAnimator.GetBoneTransform(HumanBodyBones.RightLowerArm);
                _rightMiddleKnuckleBone = _playerAnimator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
                _leftUpperArmBone = _playerAnimator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                _leftLowerArmBone = _playerAnimator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                _leftHandBone = _playerAnimator.GetBoneTransform(HumanBodyBones.LeftHand);

                HumanBodyBones[,] fingerMap =
                {
                    { HumanBodyBones.RightThumbProximal, HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal },
                    { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal },
                    { HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal },
                    { HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal },
                    { HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal }
                };
                for (int f = 0; f < 5; f++)
                {
                    _fingerProximal[f] = _playerAnimator.GetBoneTransform(fingerMap[f, 0]);
                    _fingerIntermediate[f] = _playerAnimator.GetBoneTransform(fingerMap[f, 1]);
                    _fingerDistal[f] = _playerAnimator.GetBoneTransform(fingerMap[f, 2]);
                }
                return;
            }
        }

        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            string n = t.name;
            if (n.IndexOf("RightHand", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Hand_R", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("R_Hand", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("R Hand", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                _rightHandSocket = t;
                if (t.parent != null)
                {
                    _rightLowerArmBone = t.parent;
                    if (_rightLowerArmBone.parent != null) _rightUpperArmBone = _rightLowerArmBone.parent;
                }
                return;
            }
        }

        _rightHandSocket = transform;
    }

    private void ApplyProceduralFishingArmAndFingerPose()
    {
        ResolveHandPalmBones();
        if (_rightHandSocket == null || _rightHandSocket == transform) return;

        Vector3 upperLocal = idleUpperArmDir.sqrMagnitude > 0.001f ? idleUpperArmDir : new Vector3(0.20f, -0.78f, 0.59f);
        Vector3 lowerLocal = idleForearmDir.sqrMagnitude > 0.001f ? idleForearmDir : new Vector3(-0.08f, 0.22f, 0.97f);

        if (State == FishingState.CastingCharge)
        {
            // ยกแขนง้างขึ้นด้านหน้า-บนอย่างเป็นธรรมชาติ (ไม่บิดไหล่ไปด้านหลังจนกระดูกผิดรูป!)
            float c = Mathf.Clamp01(CastChargeNormalized);
            upperLocal = Vector3.Lerp(upperLocal, new Vector3(0.26f, -0.36f, 0.89f), c);
            lowerLocal = Vector3.Lerp(lowerLocal, new Vector3(-0.04f, 0.76f, 0.65f), c);
        }
        else if (State == FishingState.BobberInFlight)
        {
            float age = Time.time - _flightStartTime;
            float whip = Mathf.Clamp01(age / 0.22f);
            upperLocal = Vector3.Lerp(new Vector3(0.26f, -0.36f, 0.89f), new Vector3(0.18f, -0.62f, 0.76f), whip);
            lowerLocal = Vector3.Lerp(new Vector3(-0.04f, 0.76f, 0.65f), new Vector3(-0.08f, 0.24f, 0.97f), whip);
        }
        else if (State == FishingState.WaitingForBite || State == FishingState.BiteHookWindow || State == FishingState.ReelingMinigame)
        {
            float pull = State == FishingState.ReelingMinigame ? (0.10f + MinigameLineTension * 0.20f) : 0.04f;
            float tremor = State == FishingState.BiteHookWindow ? Mathf.Sin(Time.time * 28f) * 0.04f : 0f;
            upperLocal = new Vector3(0.18f, -0.68f + pull * 0.35f, 0.71f);
            lowerLocal = new Vector3(-0.08f + tremor, 0.28f + pull, 0.94f);
        }

        // 1) จัดต้นแขนขวาให้ยกไปด้านหน้าพ้นแนวกระโปรง
        if (_rightUpperArmBone != null && _rightLowerArmBone != null)
        {
            Vector3 curU = (_rightLowerArmBone.position - _rightUpperArmBone.position);
            if (curU.sqrMagnitude > 0.0001f)
            {
                Vector3 targetU = transform.TransformDirection(upperLocal.normalized);
                Quaternion deltaU = Quaternion.FromToRotation(curU.normalized, targetU);
                _rightUpperArmBone.rotation = Quaternion.Slerp(_rightUpperArmBone.rotation, deltaU * _rightUpperArmBone.rotation, _fishingPoseBlend);
            }
        }

        // 2) งอข้อศอก (Forearm) พุ่งไปข้างหน้าระดับเอว/อก เหมือนคนถือเบ็ดจริง
        if (_rightLowerArmBone != null)
        {
            Vector3 curL = (_rightHandSocket.position - _rightLowerArmBone.position);
            if (curL.sqrMagnitude > 0.0001f)
            {
                Vector3 targetL = transform.TransformDirection(lowerLocal.normalized);
                Quaternion deltaL = Quaternion.FromToRotation(curL.normalized, targetL);
                _rightLowerArmBone.rotation = Quaternion.Slerp(_rightLowerArmBone.rotation, deltaL * _rightLowerArmBone.rotation, _fishingPoseBlend);
            }
        }

        // 3) จัดข้อมือให้เรียงแนวเดียวกับท่อนแขนล่างเสมอ (ป้องกันข้อมือหักพับเวลาเงื้อเบ็ดขึ้น!)
        if (_rightMiddleKnuckleBone != null)
        {
            Vector3 curH = (_rightMiddleKnuckleBone.position - _rightHandSocket.position);
            if (curH.sqrMagnitude > 0.0001f)
            {
                Vector3 targetH = transform.TransformDirection((lowerLocal.normalized + new Vector3(-0.08f, -0.06f, 0.12f)).normalized);
                Quaternion deltaH = Quaternion.FromToRotation(curH.normalized, targetH);
                _rightHandSocket.rotation = Quaternion.Slerp(_rightHandSocket.rotation, deltaH * _rightHandSocket.rotation, _fishingPoseBlend * 0.75f);
            }
        }

        // 4) งอนิ้วทั้ง 5 นิ้วเข้าหาฝ่ามือเพื่อกำรอบด้ามคันเบ็ด (แก้ปัญหามือแบเหยียดตรง!)
        Vector3 curlProxDir = transform.TransformDirection(new Vector3(-0.78f, -0.56f, 0.25f).normalized);
        Vector3 curlMidDir = transform.TransformDirection(new Vector3(-0.35f, -0.45f, -0.82f).normalized);
        Vector3 thumbDir = transform.TransformDirection(new Vector3(-0.70f, 0.35f, 0.62f).normalized);

        for (int f = 0; f < 5; f++)
        {
            Transform p = _fingerProximal[f];
            Transform m = _fingerIntermediate[f];
            Transform d = _fingerDistal[f];
            if (p == null) continue;

            Vector3 targetDirP = (f == 0) ? thumbDir : curlProxDir;
            if (m != null)
            {
                Vector3 curP = m.position - p.position;
                if (curP.sqrMagnitude > 0.00001f)
                    p.rotation = Quaternion.Slerp(p.rotation, Quaternion.FromToRotation(curP.normalized, targetDirP) * p.rotation, _fishingPoseBlend * 0.85f);

                if (d != null)
                {
                    Vector3 curM = d.position - m.position;
                    if (curM.sqrMagnitude > 0.00001f)
                    {
                        Vector3 targetDirM = (f == 0) ? curlProxDir : curlMidDir;
                        m.rotation = Quaternion.Slerp(m.rotation, Quaternion.FromToRotation(curM.normalized, targetDirM) * m.rotation, _fishingPoseBlend * 0.90f);
                    }
                }
            }
        }

        // 5) ประคองด้วยมือซ้ายช่วงเย่อปลา + หมุนรอกเป็นวงกลมเบาๆ (2-Hand Reeling Assist & Crank)
        if (_leftAssistBlend > 0.01f && _leftUpperArmBone != null && _leftLowerArmBone != null && _leftHandBone != null)
        {
            Vector3 crankOffset = (State == FishingState.ReelingMinigame && MinigameIsHoldingReel)
                ? (transform.up * Mathf.Sin(Time.time * 11.5f) * 0.042f + transform.forward * Mathf.Cos(Time.time * 11.5f) * 0.042f)
                : Vector3.zero;
            Vector3 rodAssistPoint = _rightHandSocket.position + transform.forward * 0.14f + transform.right * 0.02f + crankOffset;
            Vector3 upperDirL = (rodAssistPoint + transform.up * -0.10f - _leftUpperArmBone.position);
            if (upperDirL.sqrMagnitude > 0.0001f)
            {
                Vector3 curLU = (_leftLowerArmBone.position - _leftUpperArmBone.position);
                if (curLU.sqrMagnitude > 0.0001f)
                    _leftUpperArmBone.rotation = Quaternion.Slerp(_leftUpperArmBone.rotation, Quaternion.FromToRotation(curLU.normalized, upperDirL.normalized) * _leftUpperArmBone.rotation, _leftAssistBlend * 0.80f);
            }

            Vector3 foreDirL = (rodAssistPoint - _leftLowerArmBone.position);
            if (foreDirL.sqrMagnitude > 0.0001f)
            {
                Vector3 curLL = (_leftHandBone.position - _leftLowerArmBone.position);
                if (curLL.sqrMagnitude > 0.0001f)
                    _leftLowerArmBone.rotation = Quaternion.Slerp(_leftLowerArmBone.rotation, Quaternion.FromToRotation(curLL.normalized, foreDirL.normalized) * _leftLowerArmBone.rotation, _leftAssistBlend * 0.85f);
            }
        }
    }

    private void UpdateRodTierAccentVisual()
    {
        if (_rodTipAnchor == null) return;
        int tier = (_combat != null && !_combat.IsLocallyControlled)
            ? _combat.NetworkFishingRodTier
            : FishingInventoryState.EquippedRodTier;

        if (tier <= 0)
        {
            if (_rodTipAccentObj != null && _rodTipAccentObj.activeSelf)
                _rodTipAccentObj.SetActive(false);
            _appliedRodTierAccent = tier;
            return;
        }

        if (_rodTipAccentObj == null)
        {
            _rodTipAccentObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _rodTipAccentObj.name = "RodTierTipJewel";
            Destroy(_rodTipAccentObj.GetComponent<Collider>());
            _rodTipAccentObj.transform.SetParent(_rodTipAnchor, false);
            _rodTipAccentObj.transform.localPosition = Vector3.zero;
            _rodTipAccentObj.transform.localScale = new Vector3(0.036f, 0.036f, 0.036f);
            Shader s = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            _rodTipAccentMat = new Material(s);
            _rodTipAccentObj.GetComponent<Renderer>().sharedMaterial = _rodTipAccentMat;
        }

        if (!_rodTipAccentObj.activeSelf)
            _rodTipAccentObj.SetActive(true);

        if (_appliedRodTierAccent != tier && _rodTipAccentMat != null)
        {
            _appliedRodTierAccent = tier;
            Color accentCol = tier switch
            {
                1 => new Color(0.45f, 0.78f, 1f, 1f),
                2 => new Color(0.20f, 0.96f, 0.92f, 1f),
                _ => new Color(1.00f, 0.84f, 0.22f, 1f)
            };
            _rodTipAccentMat.color = accentCol;

            // เคลือบโทนสีคันเบ็ดตาม Tier เบาๆ ผ่าน MaterialPropertyBlock ให้เห็นความต่างทั้ง 4 ระดับ
            if (_rodInstance != null)
            {
                Color rodTint = tier switch
                {
                    1 => new Color(0.86f, 0.93f, 1.00f, 1f),
                    2 => new Color(0.74f, 0.98f, 0.96f, 1f),
                    _ => new Color(1.00f, 0.92f, 0.68f, 1f)
                };
                var mpb = new MaterialPropertyBlock();
                foreach (var r in _rodInstance.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null || r.gameObject == _rodTipAccentObj) continue;
                    r.GetPropertyBlock(mpb);
                    mpb.SetColor("_BaseColor", rodTint);
                    mpb.SetColor("_Color", rodTint);
                    r.SetPropertyBlock(mpb);
                }
            }
        }
    }

    private Vector3 ComputeRightPalmWorldPosition()
    {
        ResolveHandPalmBones();
        if (_rightHandSocket != null && _rightHandSocket != transform)
        {
            // คำนวณจุดศูนย์กลางจริงภายในอุ้งนิ้วที่กำอยู่ (Middle Proximal + Intermediate + Distal) เพื่อให้ด้ามเบ็ดจมอยู่กลางกำปั้นเป๊ะ!
            if (_rightMiddleKnuckleBone != null && _fingerIntermediate[2] != null && _fingerDistal[2] != null)
            {
                Vector3 fistCenter = (_rightMiddleKnuckleBone.position + _fingerIntermediate[2].position + _fingerDistal[2].position) / 3f;
                if (_fingerIntermediate[0] != null)
                    fistCenter = Vector3.Lerp(fistCenter, _fingerIntermediate[0].position, 0.18f);
                return fistCenter;
            }

            if (_rightMiddleKnuckleBone != null)
                return Vector3.Lerp(_rightHandSocket.position, _rightMiddleKnuckleBone.position, 0.56f);

            if (_rightLowerArmBone != null)
            {
                Vector3 dir = _rightHandSocket.position - _rightLowerArmBone.position;
                if (dir.sqrMagnitude > 0.0001f)
                    return _rightHandSocket.position + dir.normalized * 0.055f;
            }

            return _rightHandSocket.position;
        }

        return transform.TransformPoint(new Vector3(0.32f, 1.05f, 0.35f));
    }

    private void NormalizeRodTransformAndCreateTip(GameObject rodGo, Transform pivot)
    {
        rodGo.transform.SetParent(null, false);
        rodGo.transform.position = Vector3.zero;
        rodGo.transform.rotation = Quaternion.identity;
        rodGo.transform.localScale = Vector3.one;

        // สกัดจุดยอด (Vertices) จริงใน World Space บริสุทธิ์ (Scale 1:1) โดยเช็ก isReadable ก่อนเพื่อไม่ให้เกิด Console Error
        var worldPoints = new List<Vector3>(512);
        var tempBaked = new Mesh();
        foreach (var smr in rodGo.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (smr == null || smr.sharedMesh == null) continue;
            smr.shadowCastingMode = ShadowCastingMode.On;
            smr.updateWhenOffscreen = true;
            if (smr.sharedMesh.isReadable)
            {
                smr.BakeMesh(tempBaked, true);
                var verts = tempBaked.vertices;
                int step = Mathf.Max(1, verts.Length / 400);
                Vector3 smrPos = smr.transform.position;
                Quaternion smrRot = smr.transform.rotation;
                for (int i = 0; i < verts.Length; i += step)
                    worldPoints.Add(smrPos + (smrRot * verts[i]));
            }
            else
            {
                AppendWorldBoundsPoints(smr.bounds, worldPoints);
            }
        }
        Destroy(tempBaked);

        foreach (var mf in rodGo.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf == null || mf.sharedMesh == null) continue;
            var mr = mf.GetComponent<MeshRenderer>();
            if (mr != null) mr.shadowCastingMode = ShadowCastingMode.On;
            if (mf.sharedMesh.isReadable)
            {
                var verts = mf.sharedMesh.vertices;
                int step = Mathf.Max(1, verts.Length / 400);
                for (int i = 0; i < verts.Length; i += step)
                    worldPoints.Add(mf.transform.TransformPoint(verts[i]));
            }
            else
            {
                AppendLocalBoundsAsWorld(mf.sharedMesh.bounds, mf.transform, worldPoints);
            }
        }

        if (worldPoints.Count < 4)
        {
            var gFallback = new GameObject("MeshHandleAnchor");
            gFallback.transform.SetParent(rodGo.transform, false);
            _rodGripAnchor = gFallback.transform;
            var tFallback = new GameObject("RodTipAnchor");
            tFallback.transform.SetParent(pivot, false);
            tFallback.transform.localPosition = new Vector3(0f, 0f, 1.88f);
            _rodTipAnchor = tFallback.transform;
            rodGo.transform.SetParent(pivot, true);
            return;
        }

        // 1) หาจุดศูนย์กลาง (Centroid) และปลายคู่ที่ไกลที่สุดของแกนคันเบ็ด (Extreme Endpoints)
        Vector3 centroid = Vector3.zero;
        for (int i = 0; i < worldPoints.Count; i++) centroid += worldPoints[i];
        centroid /= worldPoints.Count;

        Vector3 endA = centroid;
        float maxD = -1f;
        for (int i = 0; i < worldPoints.Count; i++)
        {
            float d = (worldPoints[i] - centroid).sqrMagnitude;
            if (d > maxD) { maxD = d; endA = worldPoints[i]; }
        }

        Vector3 endB = endA;
        maxD = -1f;
        for (int i = 0; i < worldPoints.Count; i++)
        {
            float d = (worldPoints[i] - endA).sqrMagnitude;
            if (d > maxD) { maxD = d; endB = worldPoints[i]; }
        }

        // 2) แยกแยะด้าน "ด้าม/รอก" (ด้านที่มีจุดยอดหนาแน่นและแผ่กว้างกว่า) ออกจากด้าน "ปลายคันเรียว"
        float totalLen = Vector3.Distance(endA, endB);
        float nearDist = totalLen * 0.24f;
        float spreadA = 0f, spreadB = 0f;
        Vector3 perpSumA = Vector3.zero, perpSumB = Vector3.zero;
        int countA = 0, countB = 0;
        Vector3 rawDir = (endB - endA).sqrMagnitude > 0.0001f ? (endB - endA).normalized : Vector3.forward;

        for (int i = 0; i < worldPoints.Count; i++)
        {
            Vector3 p = worldPoints[i];
            if (Vector3.Distance(p, endA) <= nearDist)
            {
                Vector3 perp = p - (endA + rawDir * Vector3.Dot(p - endA, rawDir));
                spreadA += perp.magnitude;
                perpSumA += perp;
                countA++;
            }
            if (Vector3.Distance(p, endB) <= nearDist)
            {
                Vector3 perp = p - (endB - rawDir * Vector3.Dot(endB - p, rawDir));
                spreadB += perp.magnitude;
                perpSumB += perp;
                countB++;
            }
        }

        float scoreA = (countA > 0 ? spreadA / countA : 0f) * Mathf.Sqrt(countA + 1);
        float scoreB = (countB > 0 ? spreadB / countB : 0f) * Mathf.Sqrt(countB + 1);
        bool aIsHandle = scoreA >= scoreB;
        Vector3 worldHandle = aIsHandle ? endA : endB;
        Vector3 worldTip = aIsHandle ? endB : endA;
        Vector3 reelPerpDir = aIsHandle ? (countA > 0 ? perpSumA / countA : Vector3.down) : (countB > 0 ? perpSumB / countB : Vector3.down);

        // 3) ย้ายเข้าสเกลจริง (~1.88m) ใน World Space ก่อน แล้วปัก Anchor ด้ามจับตรงมือ + ปลายคัน
        Vector3 gripWorld = Vector3.Lerp(worldHandle, worldTip, 0.14f);
        var gripGo = new GameObject("MeshHandleAnchor");
        gripGo.transform.position = gripWorld;
        gripGo.transform.SetParent(rodGo.transform, true);
        _rodGripAnchor = gripGo.transform;

        var tipGo = new GameObject("RodTipAnchor");
        tipGo.transform.position = worldTip;
        tipGo.transform.SetParent(rodGo.transform, true);
        _rodTipAnchor = tipGo.transform;

        if (totalLen > 0.001f)
        {
            float scaleFactor = Mathf.Clamp(1.88f / totalLen, 0.005f, 120f);
            rodGo.transform.localScale = Vector3.one * scaleFactor;
        }

        // 4) หมุนให้แกน (ด้าม -> ปลาย) ชี้ตรงไป +Z และให้รอกห้อยลงด้านล่างอย่างเป็นธรรมชาติ (-Y)
        Vector3 curShaft = (_rodTipAnchor.position - _rodGripAnchor.position).normalized;
        if (curShaft.sqrMagnitude > 0.001f)
        {
            Quaternion alignFwd = Quaternion.FromToRotation(curShaft, Vector3.forward);
            rodGo.transform.rotation = alignFwd * rodGo.transform.rotation;

            Vector3 alignedReel = alignFwd * reelPerpDir;
            alignedReel.z = 0f;
            if (alignedReel.sqrMagnitude > 0.0001f)
            {
                float curAngle = Mathf.Atan2(alignedReel.y, alignedReel.x) * Mathf.Rad2Deg;
                float rollDelta = Mathf.DeltaAngle(curAngle, -90f);
                rodGo.transform.rotation = Quaternion.AngleAxis(rollDelta, Vector3.forward) * rodGo.transform.rotation;
            }
        }

        // ดึงให้จุดด้ามจับ (_rodGripAnchor) ทับอยู่ที่จุดกำเนิดของ Pivot (0,0,0) เป๊ะ 100%
        rodGo.transform.position += (Vector3.zero - _rodGripAnchor.position);
        rodGo.transform.SetParent(pivot, true);
    }

    private static void AppendWorldBoundsPoints(Bounds b, List<Vector3> target)
    {
        Vector3 c = b.center;
        Vector3 e = b.extents;
        target.Add(c);
        for (int sx = -1; sx <= 1; sx += 2)
            for (int sy = -1; sy <= 1; sy += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    target.Add(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
    }

    private static void AppendLocalBoundsAsWorld(Bounds localB, Transform tr, List<Vector3> target)
    {
        Vector3 c = localB.center;
        Vector3 e = localB.extents;
        target.Add(tr.TransformPoint(c));
        for (int sx = -1; sx <= 1; sx += 2)
            for (int sy = -1; sy <= 1; sy += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    target.Add(tr.TransformPoint(c + new Vector3(e.x * sx, e.y * sy, e.z * sz)));
    }

    private void SyncRodToRightPalmAndUpdateLine()
    {
        if (_rodPivotObj != null && _rodPivotObj.activeSelf)
        {
            Vector3 palmPos = ComputeRightPalmWorldPosition() + transform.TransformDirection(rodPalmLocalOffset);
            _rodPivotObj.transform.position = palmPos;

            Vector3 aimLocal = rodAimDirection.sqrMagnitude > 0.001f ? rodAimDirection.normalized : new Vector3(0.08f, 0.44f, 0.89f);
            Vector3 desiredWorldDir = transform.TransformDirection(aimLocal);
            _rodPivotObj.transform.rotation = Quaternion.LookRotation(desiredWorldDir, transform.up)
                                            * Quaternion.AngleAxis(rodRollOffsetDeg, Vector3.forward)
                                            * _rodBendLocalRot;

            if (_rodInstance != null && _rodGripAnchor != null)
            {
                Vector3 drift = palmPos - _rodGripAnchor.position;
                if (drift.sqrMagnitude > 0.0000001f)
                    _rodInstance.transform.position += drift;
            }
        }

        if (_fishingLine != null && _fishingLine.enabled && _bobberObj != null && _bobberObj.activeSelf && _rodTipAnchor != null)
        {
            Vector3 p0 = _rodTipAnchor.position;
            Vector3 p2 = _bobberObj.transform.position + Vector3.up * 0.28f;
            float slack = State == FishingState.ReelingMinigame
                ? Mathf.Lerp(0.45f, 0.03f, MinigameLineTension)
                : (State == FishingState.BiteHookWindow ? 0.08f : 0.65f);

            int count = _fishingLine.positionCount;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)(count - 1);
                Vector3 pt = Vector3.Lerp(p0, p2, t);
                pt.y -= 4f * t * (1f - t) * slack;
                _fishingLine.SetPosition(i, pt);
            }

            if (_lineMat != null)
            {
                _lineMat.color = State == FishingState.ReelingMinigame
                    ? Color.Lerp(new Color(0.92f, 0.96f, 1f, 0.88f), new Color(1f, 0.35f, 0.28f, 0.96f), Mathf.Clamp01((MinigameLineTension - 0.55f) / 0.45f))
                    : new Color(0.92f, 0.96f, 1f, 0.82f);
            }
        }
    }

    private void SetRodVisible(bool visible)
    {
        if (_rodPivotObj != null && _rodPivotObj.activeSelf != visible)
            _rodPivotObj.SetActive(visible);
    }

    private void PlayRodAnimation(string stateName)
    {
        if (_rodAnimator != null && _rodAnimator.isActiveAndEnabled)
            _rodAnimator.CrossFade(stateName, 0.12f, 0);
    }

    private void EnsureBobberAndLine()
    {
        if (_bobberObj == null)
        {
            _bobberObj = new GameObject("FishingBobber");

            if (_bobberWhiteMat == null)
            {
                Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                _bobberWhiteMat = new Material(s) { color = new Color(0.97f, 0.96f, 0.92f, 1f) };
                _bobberRedMat = new Material(s) { color = new Color(0.92f, 0.18f, 0.16f, 1f) };
            }

            GameObject bottom = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(bottom.GetComponent<Collider>());
            bottom.transform.SetParent(_bobberObj.transform, false);
            bottom.transform.localScale = new Vector3(0.22f, 0.22f, 0.22f);
            bottom.GetComponent<Renderer>().sharedMaterial = _bobberWhiteMat;

            GameObject top = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(top.GetComponent<Collider>());
            top.transform.SetParent(_bobberObj.transform, false);
            top.transform.localScale = new Vector3(0.23f, 0.14f, 0.23f);
            top.transform.localPosition = new Vector3(0f, 0.07f, 0f);
            top.GetComponent<Renderer>().sharedMaterial = _bobberRedMat;

            GameObject tip = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(tip.GetComponent<Collider>());
            tip.transform.SetParent(_bobberObj.transform, false);
            tip.transform.localScale = new Vector3(0.035f, 0.15f, 0.035f);
            tip.transform.localPosition = new Vector3(0f, 0.20f, 0f);
            tip.GetComponent<Renderer>().sharedMaterial = _bobberRedMat;

            _bobberObj.SetActive(false);
        }

        if (_fishingLine == null)
        {
            GameObject lineGo = new GameObject("FishingLineRenderer");
            lineGo.transform.SetParent(transform, false);
            _fishingLine = lineGo.AddComponent<LineRenderer>();
            _fishingLine.useWorldSpace = true;
            _fishingLine.positionCount = 14;
            _fishingLine.startWidth = 0.015f;
            _fishingLine.endWidth = 0.012f;
            _fishingLine.numCapVertices = 2;

            if (_lineMat == null)
            {
                Shader s = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                _lineMat = new Material(s) { color = new Color(0.92f, 0.96f, 1f, 0.85f) };
            }
            _fishingLine.sharedMaterial = _lineMat;
            _fishingLine.enabled = false;
        }
    }

    private void UpdateVisuals()
    {
        if (_rodPivotObj == null || !_rodPivotObj.activeSelf) return;

        // Dynamic rod bend & sway
        float bendX = 0f;
        float wobbleZ = 0f;
        if (State == FishingState.CastingCharge)
        {
            bendX = -32f * CastChargeNormalized;
        }
        else if (State == FishingState.WaitingForBite)
        {
            bendX = 6f + Mathf.Sin(Time.time * 2.1f) * 1.5f;
        }
        else if (State == FishingState.BiteHookWindow)
        {
            bendX = 24f + Mathf.Sin(Time.time * 28f) * 6f;
        }
        else if (State == FishingState.ReelingMinigame)
        {
            float load = 14f + MinigameLineTension * 28f + (MinigameSurgeActive ? 10f : 0f);
            bendX = load;
            wobbleZ = Mathf.Sin(Time.time * (18f + MinigameLineTension * 16f)) * (3f + MinigameLineTension * 5f);
        }

        _rodBendLocalRot = Quaternion.Euler(bendX, 0f, wobbleZ);
        SyncRodToRightPalmAndUpdateLine();
    }

    private void UpdateAimMarkerVisual()
    {
        if (_aimMarkerObj == null)
        {
            _aimMarkerObj = GameObject.CreatePrimitive(PrimitiveType.Quad);
            _aimMarkerObj.name = "FishingAimRing";
            Destroy(_aimMarkerObj.GetComponent<Collider>());
            _aimMarkerObj.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            _aimMarkerObj.transform.localScale = new Vector3(1.55f, 1.55f, 1.55f);

            EnsureRingAssets();
            _aimMarkerRend = _aimMarkerObj.GetComponent<Renderer>();
            Shader s = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            _aimMarkerMat = new Material(s);
            if (_ringTex != null) _aimMarkerMat.mainTexture = _ringTex;
            ConfigureTransparentMaterial(_aimMarkerMat);
            _aimMarkerRend.sharedMaterial = _aimMarkerMat;
        }

        _aimMarkerObj.SetActive(true);
        _aimMarkerObj.transform.position = AimLandingPoint + Vector3.up * 0.05f;
        float pulse = 1.35f + Mathf.Sin(Time.time * 5.2f) * 0.14f + (State == FishingState.CastingCharge ? CastChargeNormalized * 0.35f : 0f);
        _aimMarkerObj.transform.localScale = new Vector3(pulse, pulse, pulse);

        if (_aimMarkerMat != null)
        {
            _aimMarkerMat.color = AimTargetIsWater
                ? new Color(0.28f, 0.95f, 1f, State == FishingState.CastingCharge ? 0.92f : 0.62f)
                : new Color(1f, 0.34f, 0.28f, 0.65f);
        }
    }

    private void HideAimMarker()
    {
        if (_aimMarkerObj != null && _aimMarkerObj.activeSelf)
            _aimMarkerObj.SetActive(false);
    }

    private void HideBobberAndLine()
    {
        if (_bobberObj != null && _bobberObj.activeSelf)
            _bobberObj.SetActive(false);
        if (_fishingLine != null && _fishingLine.enabled)
            _fishingLine.enabled = false;
    }

    // ------------------------------------------------------------------ 3D Caught Fish Showcase

    private void SpawnCaughtFishShowcase(FishSpeciesDef fish, float weightKg)
    {
        ClearCaughtFishShowcase();

        _caughtFishStartPos = _bobberObj != null ? _bobberObj.transform.position : _flightEndPos;
        _caughtFishAnimAge = 0f;

        GameObject prefab = FishingAssetCatalog.ResolveFishPrefab(fish.fishId);
        if (prefab != null)
        {
            // ห่อด้วย Pivot กลางเพื่อให้ปลาทุกชนิด (รวม Alien fish) หมุนอยู่กับที่เหนือหัวไม่เหวี่ยงหลุดจอ
            GameObject pivotWrapper = new GameObject($"CaughtFishPivot_{fish.fishId}");
            pivotWrapper.transform.position = _caughtFishStartPos;
            pivotWrapper.transform.rotation = Quaternion.identity;

            GameObject meshGo = Instantiate(prefab, pivotWrapper.transform);
            meshGo.name = $"CaughtFish_{fish.fishId}";
            meshGo.transform.localPosition = Vector3.zero;
            meshGo.transform.localRotation = Quaternion.identity;

            foreach (Collider c in meshGo.GetComponentsInChildren<Collider>(true))
                c.enabled = false;
            foreach (Rigidbody rb in meshGo.GetComponentsInChildren<Rigidbody>(true))
                Destroy(rb);

            Bounds b = new Bounds(meshGo.transform.position, Vector3.zero);
            bool anyR = false;
            foreach (Renderer r in meshGo.GetComponentsInChildren<Renderer>(true))
            {
                if (!anyR) { b = r.bounds; anyR = true; }
                else b.Encapsulate(r.bounds);
            }
            float maxDim = anyR ? Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)) : 1f;
            float weightNorm = Mathf.InverseLerp(fish.minWeightKg, fish.maxWeightKg, weightKg);
            float desiredLen = Mathf.Lerp(0.58f, 1.08f, weightNorm) * (fish.rarity >= FishRarity.Epic ? 1.18f : 1f);
            if (maxDim > 0.001f)
                meshGo.transform.localScale *= Mathf.Clamp(desiredLen / maxDim, 0.02f, 25f);

            Bounds nb = new Bounds(pivotWrapper.transform.position, Vector3.zero);
            bool any2 = false;
            foreach (Renderer r in meshGo.GetComponentsInChildren<Renderer>(true))
            {
                if (!any2) { nb = r.bounds; any2 = true; }
                else nb.Encapsulate(r.bounds);
            }
            if (any2)
                meshGo.transform.position += (pivotWrapper.transform.position - nb.center);

            _caughtFishShowObj = pivotWrapper;
        }
        else
        {
            _caughtFishShowObj = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Destroy(_caughtFishShowObj.GetComponent<Collider>());
            _caughtFishShowObj.transform.localScale = new Vector3(0.32f, 0.5f, 0.25f);
            _caughtFishShowObj.GetComponent<Renderer>().material.color = FishingCatalog.GetRarityColor(fish.rarity);
        }
    }

    private void UpdateCaughtFishShowcase(float dt)
    {
        if (_caughtFishShowObj == null) return;

        _caughtFishAnimAge += dt;
        Vector3 holdTarget = transform.position + transform.forward * 1.15f + transform.right * 0.45f + Vector3.up * 1.48f;
        float t = Mathf.Clamp01(_caughtFishAnimAge / 0.52f);
        Vector3 pos = Vector3.Lerp(_caughtFishStartPos, holdTarget, t);
        pos.y += Mathf.Sin(t * Mathf.PI) * 1.35f;
        if (t >= 1f)
            pos.y += Mathf.Sin(_caughtFishAnimAge * 3.2f) * 0.06f;

        _caughtFishShowObj.transform.position = pos;
        _caughtFishShowObj.transform.Rotate(Vector3.up, 72f * dt, Space.World);
    }

    private void ClearCaughtFishShowcase()
    {
        if (_caughtFishShowObj != null)
        {
            Destroy(_caughtFishShowObj);
            _caughtFishShowObj = null;
        }
    }

    // ------------------------------------------------------------------ Water Ripples & Splash Droplets

    private void SpawnWaterRipple(Vector3 pos, float startScale, float endScale, float duration, Color color)
    {
        EnsureRingAssets();
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = "WaterRipple";
        Destroy(go.GetComponent<Collider>());
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        go.transform.localScale = Vector3.one * startScale;

        Renderer r = go.GetComponent<Renderer>();
        r.sharedMaterial = new Material(_rippleMatTemplate) { color = color };
        _ripples.Add(new WaterRippleInstance
        {
            Go = go,
            Rend = r,
            Age = 0f,
            Duration = duration,
            StartScale = startScale,
            EndScale = endScale,
            BaseColor = color
        });
    }

    private void SpawnSplashDroplets(Vector3 origin, int count, float speed)
    {
        if (_dropletMat == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            _dropletMat = new Material(s) { color = new Color(0.84f, 0.96f, 1f, 0.92f) };
        }

        for (int i = 0; i < count; i++)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(go.GetComponent<Collider>());
            go.transform.position = origin;
            float sz = Mathf.Lerp(0.05f, 0.11f, (float)_rng.NextDouble());
            go.transform.localScale = Vector3.one * sz;
            go.GetComponent<Renderer>().sharedMaterial = _dropletMat;

            float angle = (float)(_rng.NextDouble() * Math.PI * 2.0);
            float outSpd = Mathf.Lerp(0.4f, 1.0f, (float)_rng.NextDouble()) * speed * 0.55f;
            float upSpd = Mathf.Lerp(0.65f, 1.15f, (float)_rng.NextDouble()) * speed;
            _droplets.Add(new SplashDroplet
            {
                Go = go,
                Velocity = new Vector3(Mathf.Cos(angle) * outSpd, upSpd, Mathf.Sin(angle) * outSpd),
                Age = 0f,
                Duration = Mathf.Lerp(0.38f, 0.65f, (float)_rng.NextDouble())
            });
        }
    }

    private void UpdateRipplesAndDroplets(float dt)
    {
        for (int i = _ripples.Count - 1; i >= 0; i--)
        {
            WaterRippleInstance rp = _ripples[i];
            rp.Age += dt;
            float t = Mathf.Clamp01(rp.Age / Mathf.Max(0.05f, rp.Duration));
            if (rp.Go != null)
            {
                float sc = Mathf.Lerp(rp.StartScale, rp.EndScale, t);
                rp.Go.transform.localScale = Vector3.one * sc;
                if (rp.Rend != null)
                {
                    Color c = rp.BaseColor;
                    c.a = rp.BaseColor.a * (1f - t);
                    rp.Rend.sharedMaterial.color = c;
                }
            }
            if (t >= 1f)
            {
                if (rp.Rend != null && rp.Rend.sharedMaterial != null) Destroy(rp.Rend.sharedMaterial);
                if (rp.Go != null) Destroy(rp.Go);
                _ripples.RemoveAt(i);
            }
        }

        for (int i = _droplets.Count - 1; i >= 0; i--)
        {
            SplashDroplet d = _droplets[i];
            d.Age += dt;
            d.Velocity += Vector3.down * 11.5f * dt;
            if (d.Go != null)
                d.Go.transform.position += d.Velocity * dt;
            if (d.Age >= d.Duration)
            {
                if (d.Go != null) Destroy(d.Go);
                _droplets.RemoveAt(i);
            }
        }
    }

    private void EnsureRingAssets()
    {
        if (_ringTex == null)
        {
            const int size = 128;
            _ringTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            _ringTex.wrapMode = TextureWrapMode.Clamp;
            Color[] px = new Color[size * size];
            Vector2 c = new Vector2((size - 1) * 0.5f, (size - 1) * 0.5f);
            float maxR = size * 0.46f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x, y), c) / maxR;
                    float ring = Mathf.Exp(-Mathf.Pow((dist - 0.82f) * 9.5f, 2f));
                    float inner = Mathf.Exp(-Mathf.Pow((dist - 0.52f) * 14f, 2f)) * 0.35f;
                    float a = Mathf.Clamp01(ring + inner);
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            _ringTex.SetPixels(px);
            _ringTex.Apply(false, true);
        }

        if (_rippleMatTemplate == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            _rippleMatTemplate = new Material(s);
            _rippleMatTemplate.mainTexture = _ringTex;
            ConfigureTransparentMaterial(_rippleMatTemplate);
        }
    }

    private static void ConfigureTransparentMaterial(Material m)
    {
        if (m == null) return;
        if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
        if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);
        m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        m.SetInt("_ZWrite", 0);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = 3050;
    }

    // ------------------------------------------------------------------ Helpers

    private void EngageMovementLock()
    {
        if (_capsule != null && !_weLockedMovement)
        {
            _capsule.MovementLocked = true;
            _weLockedMovement = true;
        }
    }

    private void ReleaseMovementLockIfOwned()
    {
        if (_weLockedMovement && _capsule != null)
        {
            _capsule.MovementLocked = false;
        }
        _weLockedMovement = false;
    }

    public void NotifyBaitEquippedToast()
    {
        var bait = FishingCatalog.GetBait(FishingInventoryState.EquippedBaitId);
        int qty = bait != null ? FishingInventoryState.GetBaitCount(bait.baitId) : 0;
        if (bait != null && qty > 0)
        {
            ShowToast(
                GameLocalization.Tf("★ Bait Equipped: {0} (x{1})", "★ ใส่เหยื่อแล้ว: {0} (เหลือ {1} ชิ้น)", GameLocalization.T(bait.nameEn, bait.nameTh), qty),
                new Color(0.32f, 0.96f, 0.80f, 1f),
                2.4f);
        }
        else
        {
            ShowToast(
                GameLocalization.T("No Bait Equipped (Buy bait at Angler Kai)", "ไม่ได้ใส่เหยื่อ (ซื้อเหยื่อเพิ่มได้ที่ร้านลุงไค)"),
                new Color(0.92f, 0.78f, 0.56f, 1f),
                2.2f);
        }
    }

    private void ShowToast(string msg, Color color, float seconds)
    {
        StatusToastMessage = msg;
        StatusToastColor = color;
        StatusToastUntil = Time.time + seconds;
    }

    private static bool CanPollActionKeys()
    {
        if (!Application.isFocused || GameplayInput.IsBlocked || IsAnyTextFieldFocused()) return false;
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            return false;
        return true;
    }

    private static bool WasPrimaryActionPressed()
    {
        var mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame)
        {
            if (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject())
                return true;
        }
        return false;
    }

    private static bool IsPrimaryActionHeld()
    {
        var mouse = Mouse.current;
        return mouse != null && mouse.leftButton.isPressed;
    }

    private static bool IsAnyTextFieldFocused()
    {
        if (EventSystem.current == null) return false;
        var selected = EventSystem.current.currentSelectedGameObject;
        if (selected == null) return false;
        return selected.GetComponent<TMPro.TMP_InputField>() != null ||
               selected.GetComponent<UnityEngine.UI.InputField>() != null;
    }

    private void CleanupAllWorldVisuals()
    {
        ClearCaughtFishShowcase();
        if (_rodPivotObj != null) { Destroy(_rodPivotObj); _rodPivotObj = null; }
        if (_bobberObj != null) { Destroy(_bobberObj); _bobberObj = null; }
        if (_fishingLine != null) { Destroy(_fishingLine.gameObject); _fishingLine = null; }
        if (_aimMarkerObj != null) { Destroy(_aimMarkerObj); _aimMarkerObj = null; }

        for (int i = 0; i < _ripples.Count; i++)
        {
            if (_ripples[i].Rend != null && _ripples[i].Rend.sharedMaterial != null) Destroy(_ripples[i].Rend.sharedMaterial);
            if (_ripples[i].Go != null) Destroy(_ripples[i].Go);
        }
        _ripples.Clear();
        for (int i = 0; i < _droplets.Count; i++)
        {
            if (_droplets[i].Go != null) Destroy(_droplets[i].Go);
        }
        _droplets.Clear();
    }

    private void CleanupSharedMaterials()
    {
        if (_lineMat != null) Destroy(_lineMat);
        if (_bobberRedMat != null) Destroy(_bobberRedMat);
        if (_bobberWhiteMat != null) Destroy(_bobberWhiteMat);
        if (_aimMarkerMat != null) Destroy(_aimMarkerMat);
        if (_rippleMatTemplate != null) Destroy(_rippleMatTemplate);
        if (_dropletMat != null) Destroy(_dropletMat);
        if (_rodTipAccentMat != null) Destroy(_rodTipAccentMat);
        if (_ringTex != null) Destroy(_ringTex);
    }
}
