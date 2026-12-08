using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Angler NPC stationed on the dry shoreline of the lake/pond (2_Water_River_Moat_Lake).
/// Implements IWorldInteractable ([G] Talk) to open the Fishing Shop (Rods/Reels/Baits),
/// Fish Sell Counter, and 20-Species Fishpedia.
/// </summary>
[DisallowMultipleComponent]
public sealed class AnglerNpcInteractable : MonoBehaviour, IWorldInteractable
{
    public static readonly List<AnglerNpcInteractable> All = new List<AnglerNpcInteractable>(4);
    public static bool HasPlacedWaterfrontOutposts { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        All.Clear();
        HasPlacedWaterfrontOutposts = false;
    }

    public static void ResetOutpostPlacementStatic()
    {
        for (int i = All.Count - 1; i >= 0; i--)
        {
            if (All[i] == null) All.RemoveAt(i);
        }
        HasPlacedWaterfrontOutposts = false;
    }

    [SerializeField] private string displayNameEn = "Old Mariner Kai";
    [SerializeField] private string displayNameTh = "ลุงไค ชาวประมง";
    [SerializeField] private float interactionRadius = 4.6f;

    private TextMeshPro _overheadLabel;
    private float _bobPhase;
    private GameObject _bodyVisual;
    private Animator _npcAnimator;
    private bool _hasRealAnimator;
    private bool _initialized;
    private float _nextIdleLookAt;
    private bool _wasTalking;
    private int _talkVariant;
    private Quaternion _homeRotation = Quaternion.identity;
    private readonly List<Material> _runtimeMaterials = new List<Material>(4);

    private static readonly int HashIdleLook = Animator.StringToHash("IdleLook");
    private static readonly int HashTalk = Animator.StringToHash("Talk");
    private static readonly int HashIsTalking = Animator.StringToHash("IsTalking");
    private static readonly int HashTalkVariant = Animator.StringToHash("TalkVariant");

    private void OnDestroy()
    {
        for (int i = 0; i < _runtimeMaterials.Count; i++)
        {
            if (_runtimeMaterials[i] != null)
                Destroy(_runtimeMaterials[i]);
        }
        _runtimeMaterials.Clear();
    }

    public InteractionChannel Channel => InteractionChannel.NpcTalk;
    public int PriorityBias => 0;
    public float InteractionRange => interactionRadius;
    public Vector3 InteractionWorldPosition => transform.position;

    public string DisplayName => GameLocalization.T(displayNameEn, displayNameTh);

    private void OnEnable()
    {
        if (!All.Contains(this)) All.Add(this);
        InteractionManager.Register(this);
        GameLocalization.LanguageChanged += RefreshOverheadLabel;
        RefreshOverheadLabel();
    }

    private void Start()
    {
        if (!_initialized)
            InitializeScenePlacedNpc();
    }

    private void OnDisable()
    {
        All.Remove(this);
        InteractionManager.Unregister(this);
        GameLocalization.LanguageChanged -= RefreshOverheadLabel;
    }

    public bool CanInteractNow(PlayerCombat interactor)
    {
        return isActiveAndEnabled && interactor != null && interactor.IsSpawned && !interactor.IsDead
            && !GameplayInput.IsBlocked && !FishingController.IsActivelyFishing;
    }

    public Color GetPromptAccentColor(PlayerCombat interactor)
    {
        return new Color(0.24f, 0.90f, 0.98f, 1f);
    }

    public string GetPromptLabel(PlayerCombat interactor)
    {
        int bagCount = FishingInventoryState.FishBagCount;
        if (!FishingInventoryState.HasRod)
        {
            return GameLocalization.T(
                $"Talk • {displayNameEn} (FREE Fishing Rod!)",
                $"คุย • {displayNameTh} (รับเบ็ดฟรี!)");
        }
        FishingInventoryState.GetActiveBountyProgress(out _, out _, out bool bountyReady);
        if (bountyReady)
        {
            return GameLocalization.T(
                $"{displayNameEn} — ★ Turn In Bounty! / Shop",
                $"{displayNameTh} — ★ ส่งใบสั่งปลาได้แล้ว! / ร้านเบ็ด");
        }
        if (bagCount > 0)
        {
            return GameLocalization.T(
                $"{displayNameEn} — Sell {bagCount} Fish / Shop",
                $"{displayNameTh} — ขายปลา ({bagCount} ตัว) / ร้านเบ็ด");
        }
        return GameLocalization.T(
            $"{displayNameEn} — Rod Shop & Fishpedia",
            $"{displayNameTh} — ร้านเบ็ด & สมุดปลา");
    }

    public void ExecuteInteraction(PlayerCombat interactor)
    {
        if (!CanInteractNow(interactor)) return;
        TriggerTalkAnimation();
        FishingUI ui = FishingUI.EnsureExists();
        if (ui != null)
            ui.OpenNpcModal(this);
    }

    private void TriggerTalkAnimation()
    {
        if (!_hasRealAnimator || _npcAnimator == null) return;
        _talkVariant = (_talkVariant + 1) & 1;
        _npcAnimator.SetInteger(HashTalkVariant, _talkVariant);
        _npcAnimator.SetBool(HashIsTalking, true);
        _npcAnimator.SetTrigger(HashTalk);
        _wasTalking = true;
    }

    private void Update()
    {
        // Face camera for crisp readable overhead label
        if (_overheadLabel != null)
        {
            Camera cam = MultiplayerPerformanceManager.CachedMainCamera ?? Camera.main;
            if (cam != null)
            {
                Vector3 toCam = _overheadLabel.transform.position - cam.transform.position;
                toCam.y = 0f;
                if (toCam.sqrMagnitude > 0.001f)
                    _overheadLabel.transform.rotation = Quaternion.LookRotation(toCam.normalized, Vector3.up);
            }
        }

        // Real Humanoid animation (Idle_Base / Idle_Look / Talk_A / Talk_B) + gentle turn toward player while talking
        bool talkingNow = FishingUI.Instance != null && FishingUI.Instance.IsNpcModalOpen;
        if (_hasRealAnimator && _npcAnimator != null)
        {
            if (talkingNow != _wasTalking)
            {
                _wasTalking = talkingNow;
                _npcAnimator.SetBool(HashIsTalking, talkingNow);
                if (!talkingNow)
                    _nextIdleLookAt = Time.time + Random.Range(4.5f, 8.5f);
            }
            if (!talkingNow && Time.time >= _nextIdleLookAt)
            {
                _npcAnimator.SetTrigger(HashIdleLook);
                _nextIdleLookAt = Time.time + Random.Range(6.0f, 11.0f);
            }

            Quaternion targetRot = _homeRotation;
            if (talkingNow && PlayerCombat.Local != null)
            {
                Vector3 toPlayer = PlayerCombat.Local.transform.position - transform.position;
                toPlayer.y = 0f;
                if (toPlayer.sqrMagnitude > 0.04f)
                    targetRot = Quaternion.LookRotation(toPlayer.normalized, Vector3.up);
            }
            if (_bodyVisual != null)
            {
                // หมุนเฉพาะตัวลุงไคหันหาผู้เล่นเวลาคุย ไม่หมุนลังเหยื่อ/ถังปลา
                Quaternion localTarget = Quaternion.Inverse(transform.rotation) * targetRot;
                _bodyVisual.transform.localRotation = Quaternion.Slerp(_bodyVisual.transform.localRotation, localTarget, Time.deltaTime * 5.5f);
            }
        }
        else if (_bodyVisual != null)
        {
            // Fallback idle breath sway when no Humanoid AnimatorController is available
            _bobPhase += Time.deltaTime * 2.2f;
            Vector3 lp = _bodyVisual.transform.localPosition;
            lp.y = Mathf.Sin(_bobPhase) * 0.015f;
            _bodyVisual.transform.localPosition = lp;
        }
    }

    public static AnglerNpcInteractable EnsureAnglerAtWaterfront(Vector3 preferredAnchor)
    {
        // หากมี NPC ลุงไคที่ลากวางไว้ใน Scene เองอยู่แล้ว ให้ใช้ตัวนั้นเลย ไม่ย้ายและไม่สร้างทับ!
        AnglerNpcInteractable scenePlaced = FindAnyObjectByType<AnglerNpcInteractable>();
        if (scenePlaced != null)
        {
            HasPlacedWaterfrontOutposts = true;
            return scenePlaced;
        }

        FishingEnvironment env = FishingEnvironment.EnsureExists();
        if (env != null && !env.HasAnyWater)
            env.ScanSceneWaterMeshes();

        if (HasPlacedWaterfrontOutposts && All.Count > 0)
        {
            for (int i = 0; i < All.Count; i++)
            {
                if (All[i] != null) return All[i];
            }
        }

        if (env != null && env.HasAnyWater)
        {
            // วาง NPC คนเดียวเท่านั้น ณ จุดริมทะเลสาบฝั่งขวาติดถนนดินตามรูปที่ 3
            if (env.TryFindBestShorelineForNpc(preferredAnchor, out Vector3 dryPos, out Vector3 waterPos))
            {
                for (int i = All.Count - 1; i >= 0; i--)
                {
                    if (All[i] != null) Destroy(All[i].gameObject);
                }
                All.Clear();
                HasPlacedWaterfrontOutposts = true;
                return SpawnOutpostNpc("NPC_Angler_Kai", dryPos, waterPos, "Old Mariner Kai", "ลุงไค ชาวประมง");
            }
        }

        if (All.Count > 0 && All[0] != null) return All[0];

        Vector3 fallbackPos = preferredAnchor + new Vector3(11.5f, 0f, 5.5f);
        fallbackPos.y = SandboxWorldSpawner.SampleGroundY(fallbackPos, preferredAnchor.y);
        return SpawnOutpostNpc("NPC_Angler_Kai", fallbackPos, fallbackPos + Vector3.forward * 6f, "Old Mariner Kai", "ลุงไค ชาวประมง");
    }

    private static AnglerNpcInteractable SpawnOutpostNpc(string objName, Vector3 spawnPos, Vector3 lookAtWater, string nameEn, string nameTh)
    {
        GameObject go = new GameObject(objName);
        go.transform.position = spawnPos;

        Vector3 lookDir = lookAtWater - spawnPos;
        lookDir.y = 0f;
        if (lookDir.sqrMagnitude > 0.01f)
            go.transform.rotation = Quaternion.LookRotation(lookDir.normalized, Vector3.up);

        AnglerNpcInteractable npc = go.AddComponent<AnglerNpcInteractable>();
        npc.displayNameEn = nameEn;
        npc.displayNameTh = nameTh;
        npc._homeRotation = go.transform.rotation;
        npc.BuildVisualsAndProps();
        npc.EnsureWaystoneNearAngler();
        Debug.Log($"[AnglerNpc] Spawned {nameEn} ({objName}) on waterfront at {spawnPos:F1} facing {lookAtWater:F1}");
        return npc;
    }

    private void InitializeScenePlacedNpc()
    {
        _initialized = true;
        _homeRotation = transform.rotation;

        Transform existingBody = transform.Find("AnglerBody");
        if (existingBody != null)
        {
            _bodyVisual = existingBody.gameObject;
            ApplyCivilianMaterials(_bodyVisual, null, null, null);
            BindAnimator(_bodyVisual);
            EnsureColliderAndLabel();
        }
        else if (GetComponentInChildren<Renderer>(true) != null)
        {
            _bodyVisual = gameObject;
            ApplyCivilianMaterials(gameObject, null, null, null);
            BindAnimator(gameObject);
            EnsureColliderAndLabel();
        }
        else
        {
            BuildVisualsAndProps();
        }

        EnsureWaystoneNearAngler();
    }

    /// <summary>
    /// Ensures a Teleport Waystone is placed on dry land near Uncle Kai's Pier so players can Fast Travel directly to fish.
    /// </summary>
    private void EnsureWaystoneNearAngler()
    {
        if (TeleportWaystone.FindById("waystone_angler_kai") != null) return;

        Vector3 origin = transform.position;
        Vector3 fwd = transform.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        fwd.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

        // Try beach / dry-land spots around Uncle Kai (sides and behind first so we never block the pier or sit in water)
        Vector3[] offsets =
        {
            right * 6.0f - fwd * 2.5f,
            -right * 6.0f - fwd * 2.5f,
            -fwd * 6.5f,
            -fwd * 7.0f + right * 4.5f,
            -fwd * 7.0f - right * 4.5f,
            right * 8.5f,
            -right * 8.5f,
            new Vector3(6.5f, 0f, 6.5f),
            new Vector3(-6.5f, 0f, 6.5f),
            new Vector3(6.5f, 0f, -6.5f),
            new Vector3(-6.5f, 0f, -6.5f)
        };

        FishingEnvironment env = FishingEnvironment.EnsureExists();
        Vector3 chosenPos = origin - fwd * 5.5f;
        bool foundDrySpot = false;
        for (int i = 0; i < offsets.Length; i++)
        {
            Vector3 cand = origin + offsets[i];
            if (env != null && env.IsPointOverWater(cand, out _, out _)) continue;
            float gy = SandboxWorldSpawner.SampleGroundY(cand, origin.y + 3.0f);
            if (Mathf.Abs(gy - origin.y) > 3.2f) continue;

            // Avoid placing inside a house wall/tree trunk
            Vector3 checkCenter = new Vector3(cand.x, gy + 1.4f, cand.z);
            Collider[] hits = Physics.OverlapSphere(checkCenter, 0.9f, ~0, QueryTriggerInteraction.Ignore);
            bool blocked = false;
            for (int h = 0; h < hits.Length; h++)
            {
                Collider c = hits[h];
                if (c == null || c is TerrainCollider) continue;
                if (MonsterEnemyNPC.IsWalkableGroundMeshName(c.name)) continue;
                blocked = true;
                break;
            }
            if (blocked) continue;

            chosenPos = new Vector3(cand.x, gy, cand.z);
            foundDrySpot = true;
            break;
        }

        if (!foundDrySpot)
            chosenPos.y = SandboxWorldSpawner.SampleGroundY(chosenPos, origin.y + 2.0f);

        Vector3 toKai = origin - chosenPos;
        toKai.y = 0f;
        Quaternion rot = toKai.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toKai.normalized, Vector3.up) : Quaternion.identity;

        TeleportWaystone.EnsureRuntimeWaystone(
            "waystone_angler_kai",
            "Angler Kai's Pier",
            "Fishing Pier & Mystic Event",
            chosenPos,
            rot,
            dedupeRadius: 16f);
    }

    private void BindAnimator(GameObject root)
    {
        if (root == null) return;
        RuntimeAnimatorController npcCtrl = FishingAssetCatalog.ResolveAnglerNpcController();
        Animator npcAnim = root.GetComponentInChildren<Animator>(true);
        if (npcAnim == null) return;

        npcAnim.applyRootMotion = false;
        npcAnim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        if (npcCtrl != null && npcAnim.runtimeAnimatorController == null)
            npcAnim.runtimeAnimatorController = npcCtrl;

        if (npcAnim.runtimeAnimatorController != null)
        {
            npcAnim.Rebind();
            npcAnim.Update(0f);
            _npcAnimator = npcAnim;
            _hasRealAnimator = true;
            _nextIdleLookAt = Time.time + Random.Range(3.5f, 7.0f);
        }
    }

    private void EnsureColliderAndLabel()
    {
        if (GetComponent<CapsuleCollider>() == null)
        {
            CapsuleCollider bodyCol = gameObject.AddComponent<CapsuleCollider>();
            bodyCol.center = new Vector3(0f, 1.0f, 0f);
            bodyCol.radius = 0.42f;
            bodyCol.height = 2.0f;
        }

        _overheadLabel = GetComponentInChildren<TextMeshPro>(true);
        if (_overheadLabel == null)
        {
            GameObject labelGo = new GameObject("OverheadLabel");
            labelGo.transform.SetParent(transform, false);
            labelGo.transform.localPosition = new Vector3(0f, 2.35f, 0f);
            _overheadLabel = labelGo.AddComponent<TextMeshPro>();
            _overheadLabel.fontSize = 3.8f;
            _overheadLabel.alignment = TextAlignmentOptions.Center;
            _overheadLabel.rectTransform.sizeDelta = new Vector2(8.0f, 2.0f);
            GameLocalization.EnsureTmpThaiSupport(_overheadLabel);
        }
        RefreshOverheadLabel();
    }

    private void BuildVisualsAndProps()
    {
        _initialized = true;
        Material baseLit = UrpMaterialHelper.GetLitMaterial();
        Material CreateMat(Color col)
        {
            if (baseLit == null) return null;
            var m = new Material(baseLit) { color = col };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
            _runtimeMaterials.Add(m);
            return m;
        }
        Material coatMat = CreateMat(new Color(0.14f, 0.34f, 0.44f, 1f));
        Material vestMat = CreateMat(new Color(0.55f, 0.38f, 0.20f, 1f));
        Material skinMat = CreateMat(new Color(0.86f, 0.68f, 0.54f, 1f));

        _bodyVisual = new GameObject("AnglerBody");
        _bodyVisual.transform.SetParent(transform, false);

        GameObject npcModelPrefab = FishingAssetCatalog.ResolveAnglerNpcPrefab();
        if (npcModelPrefab != null)
        {
            GameObject modelGo = Instantiate(npcModelPrefab, _bodyVisual.transform);
            modelGo.name = "AnglerCharacterModel";
            modelGo.transform.localPosition = Vector3.zero;
            modelGo.transform.localRotation = Quaternion.identity;

            foreach (Collider c in modelGo.GetComponentsInChildren<Collider>(true))
                Destroy(c);
            foreach (Rigidbody rb in modelGo.GetComponentsInChildren<Rigidbody>(true))
                Destroy(rb);

            // ใส่สี + เท็กซ์เจอร์ URP ครบทุกชิ้นส่วน (ไม่มีหมวกฟางและไม่มีพร็อพเสริม)
            ApplyCivilianMaterials(modelGo, coatMat, vestMat, skinMat);
            BindAnimator(modelGo);

            Bounds b = new Bounds(modelGo.transform.position, Vector3.zero);
            bool hasBounds = false;
            foreach (Renderer r in modelGo.GetComponentsInChildren<Renderer>(true))
            {
                if (!hasBounds) { b = r.bounds; hasBounds = true; }
                else b.Encapsulate(r.bounds);
            }
            if (hasBounds && b.size.y > 0.01f)
            {
                float scaleFix = Mathf.Clamp(1.74f / b.size.y, 0.05f, 30f);
                modelGo.transform.localScale *= scaleFix;

                // จัดเท้าติดพื้น (y = 0) หลังสเกล
                b = new Bounds(modelGo.transform.position, Vector3.zero);
                hasBounds = false;
                foreach (Renderer r in modelGo.GetComponentsInChildren<Renderer>(true))
                {
                    if (!hasBounds) { b = r.bounds; hasBounds = true; }
                    else b.Encapsulate(r.bounds);
                }
                if (hasBounds)
                {
                    float yShift = transform.position.y - b.min.y;
                    modelGo.transform.position += new Vector3(0f, yShift, 0f);
                }
            }
        }
        else
        {
            // Fallback Stylized Body (ไม่มีหมวกฟาง)
            CreatePart("Legs", PrimitiveType.Cylinder, new Vector3(0f, 0.45f, 0f), new Vector3(0.42f, 0.45f, 0.42f), vestMat, _bodyVisual.transform);
            CreatePart("Torso", PrimitiveType.Capsule, new Vector3(0f, 1.12f, 0f), new Vector3(0.62f, 0.52f, 0.48f), coatMat, _bodyVisual.transform);
            CreatePart("Head", PrimitiveType.Sphere, new Vector3(0f, 1.76f, 0f), new Vector3(0.40f, 0.42f, 0.40f), skinMat, _bodyVisual.transform);
        }

        EnsureColliderAndLabel();
    }

    private void RefreshOverheadLabel()
    {
        if (_overheadLabel == null) return;
        string title = GameLocalization.T(
            $"ANGLER • {displayNameEn.ToUpperInvariant()}",
            displayNameTh);
        string sub = GameLocalization.T(
            "[G] Buy Rod / Sell Fish",
            "[G] ซื้อเบ็ด / ขายปลา / สมุดปลา");
        _overheadLabel.text = $"<color=#46E6D2><b>{title}</b></color>\n<size=76%><color=#FFE299>{sub}</color></size>";
        _overheadLabel.overflowMode = TextOverflowModes.Overflow;
    }

    private void ApplyCivilianMaterials(GameObject modelRoot, Material fallbackCoat, Material fallbackVest, Material fallbackSkin)
    {
        if (modelRoot == null) return;
        Renderer[] renderers = modelRoot.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null) continue;
            Material[] shared = r.sharedMaterials;
            if (shared == null || shared.Length == 0) continue;

            Material[] mapped = new Material[shared.Length];
            bool changed = false;
            for (int m = 0; m < shared.Length; m++)
            {
                string matName = shared[m] != null ? shared[m].name : string.Empty;
                string hint = $"{r.name} {matName}";
                Material resolved = FishingAssetCatalog.ResolveAnglerMaterial(hint);
                if (resolved != null)
                {
                    mapped[m] = resolved;
                    changed = true;
                }
                else if (shared[m] == null || shared[m].shader == null || shared[m].shader.name.Contains("Error") || matName.Contains("Default") || matName.Contains("Lit"))
                {
                    string low = hint.ToLowerInvariant();
                    mapped[m] = low.Contains("top") || low.Contains("shirt") || low.Contains("coat")
                        ? (fallbackCoat ?? shared[m])
                        : (low.Contains("bot") || low.Contains("pant") || low.Contains("shoe")
                            ? (fallbackVest ?? shared[m])
                            : (fallbackSkin ?? shared[m]));
                    changed = true;
                }
                else
                {
                    mapped[m] = shared[m];
                }
            }
            if (changed)
                r.sharedMaterials = mapped;
        }
    }

    private static GameObject CreatePart(string name, PrimitiveType type, Vector3 localPos, Vector3 localScale, Material mat, Transform parent)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;
        if (mat != null)
            go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }
}
