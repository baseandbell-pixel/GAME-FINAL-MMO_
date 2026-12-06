using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Full Grimoire-styled Fishing UI System:
///   - Compact bottom-left Fishing Status Pill (Zone, Time/Weather, Rod/Reel/Bait, quick Fishpedia button)
///   - Cast Charge Gauge, Bite Alert Pulse, Stardew-style Tracking + Tension + Surge QTE Reeling Panel
///   - Catch Result Popup Card
///   - Angler NPC Modal with 3 Tabs: Sell Fish Bag, Rod/Reel/Bait Shop, and 20-Species Fishpedia
/// </summary>
[DisallowMultipleComponent]
public sealed class FishingUI : MonoBehaviour
{
    private enum NpcTab
    {
        SellFish = 0,
        RodsReels = 1,
        BaitShop = 2,
        Fishpedia = 3,
    }

    public static FishingUI Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    public static FishingUI EnsureExists()
    {
        if (Instance != null) return Instance;
        GameObject go = new GameObject("FishingUI_Root");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<FishingUI>();
        return Instance;
    }

    public bool IsNpcModalOpen { get; private set; }

    private Canvas _canvas;
    private Font _font;
    private bool _pushedBlocker;

    // HUD Pill
    private GameObject _hudPillGo;
    private Text _pillTitleText;
    private Text _pillGearText;
    private Text _pillHintText;
    private Image _baitBtnBg;
    private Text _baitBtnText;
    private Text _pediaBtnText;

    // Toast
    private GameObject _toastGo;
    private Image _toastBg;
    private Text _toastText;

    // Cast Charge
    private GameObject _chargeGo;
    private Image _chargeFill;
    private Text _chargeLabel;

    // Wait / Bite
    private GameObject _waitGo;
    private Text _waitText;

    private GameObject _biteGo;
    private Image _biteFill;
    private Text _biteText;

    // Reeling Minigame
    private GameObject _reelPanelGo;
    private RectTransform _trackerRect;
    private Image _trackerImg;
    private RectTransform _fishMarkerRect;
    private Image _fishMarkerImg;
    private Image _tensionFill;
    private Image _progressFill;
    private GameObject _surgeBannerGo;
    private Text _surgeBannerText;
    private Text _reelFishTitleText;

    // Catch Result Card
    private GameObject _catchCardGo;
    private Image _catchRibbonBg;
    private Text _catchRarityText;
    private Text _catchNameText;
    private Text _catchStatsText;
    private Text _catchBadgesText;
    private Text _catchDescText;
    private FishingController.CatchSummary _renderedCatch;
    private bool _hasRenderedCatch;

    private enum BagSortMode
    {
        Newest = 0,
        ValueDesc = 1,
        RarityDesc = 2
    }

    // NPC Modal & 3D Fishpedia Logbook
    private GameObject _npcModalGo;
    private NpcTab _activeTab = NpcTab.SellFish;
    private BagSortMode _bagSortMode = BagSortMode.Newest;
    private int _bagRarityFilter = -1; // -1 = All, 0..4 = Common..Legendary
    private int _rebindingSlot = 0;    // 0 = None, 1 = Rod, 2 = Bait, 3 = Logbook
    private Text _modalTitleText;
    private Text _modalGoldText;
    private Text _modalBagCountText;
    private Text _modalPediaCountText;
    private Text _modalEnvText;
    private Button[] _tabButtons = new Button[4];
    private Image[] _tabImages = new Image[4];
    private Text[] _tabTexts = new Text[4];
    private Text _pediaGridTitleText;
    private GameObject _scrollAreaGo;
    private RectTransform _contentRoot;
    private readonly List<GameObject> _dynamicRows = new List<GameObject>(64);
    private string _lastContentSignature = "";
    private bool _forceModalRefresh;

    // 2-Pane 3D Fishpedia Widgets
    private GameObject _fishpediaRootGo;
    private readonly Image[] _pediaSlotBorders = new Image[20];
    private readonly RawImage[] _pediaSlotThumbs = new RawImage[20];
    private readonly Text[] _pediaSlotNames = new Text[20];
    private RawImage _pediaLiveView;
    private Image _pediaDetailRibbonBg;
    private Text _pediaDetailRarityText;
    private Text _pediaDetailNameText;
    private Text _pediaDetailStatsText;
    private Text _pediaDetailHintText;
    private Text _pediaDetailDescText;
    private Button _pediaMilestoneBtn;
    private Text _pediaMilestoneBtnText;
    private Image _pediaMilestoneBtnBg;
    private int _selectedFishIndex;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        _font = UITheme.GetFont();
        BuildCanvasAndAllPanels();
        FishingInventoryState.Changed += OnInventoryChanged;
    }

    private void OnDestroy()
    {
        FishingInventoryState.Changed -= OnInventoryChanged;
        PopBlockerIfOwned();
        if (Instance == this) Instance = null;
    }

    private void OnInventoryChanged()
    {
        _forceModalRefresh = true;
    }

    public void OpenNpcModal(AnglerNpcInteractable npc)
    {
        IsNpcModalOpen = true;
        if (FishingInventoryState.FishBagCount > 0)
            _activeTab = NpcTab.SellFish;
        else if (!FishingInventoryState.HasRod)
            _activeTab = NpcTab.RodsReels;

        if (_npcModalGo != null)
            _npcModalGo.SetActive(true);

        if (!_pushedBlocker)
        {
            GameplayInput.PushBlocker("FishingUI_NpcModal");
            _pushedBlocker = true;
        }
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        GameAudioManager.Play(GameSfxCue.UiOpen);
        _forceModalRefresh = true;
        RefreshModalContents();
    }

    public void OpenFishpediaStandalone()
    {
        IsNpcModalOpen = true;
        _activeTab = NpcTab.Fishpedia;
        if (_npcModalGo != null) _npcModalGo.SetActive(true);
        if (!_pushedBlocker)
        {
            GameplayInput.PushBlocker("FishingUI_NpcModal");
            _pushedBlocker = true;
        }
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        GameAudioManager.Play(GameSfxCue.UiOpen);
        _forceModalRefresh = true;
        RefreshModalContents();
    }

    public void CloseNpcModal()
    {
        if (!IsNpcModalOpen) return;
        IsNpcModalOpen = false;
        if (_npcModalGo != null) _npcModalGo.SetActive(false);
        FishpediaPreviewStudio.Instance?.StopLivePreview();
        PopBlockerIfOwned();
        GameAudioManager.Play(GameSfxCue.UiClose);
    }

    private void PopBlockerIfOwned()
    {
        if (_pushedBlocker)
        {
            GameplayInput.PopBlocker("FishingUI_NpcModal");
            _pushedBlocker = false;
        }
    }

    private void Update()
    {
        if (IsNpcModalOpen)
        {
            var kb = Keyboard.current;
            if (_rebindingSlot > 0 && kb != null)
            {
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    _rebindingSlot = 0;
                    _forceModalRefresh = true;
                }
                else
                {
                    var allKeys = kb.allKeys;
                    for (int i = 0; i < allKeys.Count; i++)
                    {
                        var ctrl = allKeys[i];
                        if (ctrl != null && ctrl.wasPressedThisFrame && ctrl.keyCode != Key.None && ctrl.keyCode != Key.Space && ctrl.keyCode != Key.Escape)
                        {
                            if (_rebindingSlot == 1) FishingController.KeyPrefs.RodToggleKey = ctrl.keyCode;
                            else if (_rebindingSlot == 2) FishingController.KeyPrefs.BaitCycleKey = ctrl.keyCode;
                            else if (_rebindingSlot == 3) FishingController.KeyPrefs.LogbookKey = ctrl.keyCode;
                            _rebindingSlot = 0;
                            GameAudioManager.Play(GameSfxCue.UiClick);
                            _forceModalRefresh = true;
                            break;
                        }
                    }
                }
            }
            else if (kb != null && kb.escapeKey.wasPressedThisFrame)
                CloseNpcModal();
            else
                RefreshModalContentsIfDirty();
        }

        UpdateHudPill();
        UpdateActiveMinigameOverlays();
    }

    // ------------------------------------------------------------------ Live HUD & Minigame Updates

    private void UpdateHudPill()
    {
        PlayerCombat local = PlayerCombat.Local;
        bool hasPlayer = local != null && local.IsSpawned && !local.IsDead;
        bool hideAll = !hasPlayer ||
                       (InventoryUI.Instance != null && InventoryUI.Instance.IsOpen) ||
                       (MapManager.Instance != null && MapManager.Instance.IsWorldMapOpen);

        if (_hudPillGo == null) return;

        if (hideAll)
        {
            if (_hudPillGo.activeSelf) _hudPillGo.SetActive(false);
            return;
        }

        FishingController fc = FishingController.LocalInstance;
        bool fishingMode = fc != null && fc.State != FishingController.FishingState.StanceOff;
        bool nearAngler = false;
        for (int i = 0; i < AnglerNpcInteractable.All.Count; i++)
        {
            AnglerNpcInteractable a = AnglerNpcInteractable.All[i];
            if (a != null && (a.transform.position - local.transform.position).sqrMagnitude <= 144f)
            {
                nearAngler = true;
                break;
            }
        }

        // แสดงแถบตกปลาเฉพาะตอนถือเบ็ดในมือ หรือตอนเดินมาอยู่ใกล้นักตกปลาขายของเท่านั้น (ไม่เด้งกวนใจตอนเดินเล่น/ลงน้ำ)
        bool showPill = fishingMode || nearAngler;
        if (_hudPillGo.activeSelf != showPill)
            _hudPillGo.SetActive(showPill);
        if (!showPill) return;

        // Allow customizable Fishing Keys (default [J] Bait, [L] Logbook, [K] Rod — zero conflict with [P] Party Menu!)
        if (!IsNpcModalOpen && !GameplayInput.IsBlocked)
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (fishingMode && kb[FishingController.KeyPrefs.BaitCycleKey].wasPressedThisFrame)
                {
                    FishingInventoryState.CycleEquippedBait();
                    FishingController.LocalInstance?.NotifyBaitEquippedToast();
                }
                else if (kb[FishingController.KeyPrefs.LogbookKey].wasPressedThisFrame)
                {
                    OpenFishpediaStandalone();
                }
            }
        }

        FishingEnvironment env = FishingEnvironment.Instance;
        string envStr = env != null ? env.GetTimeWeatherDisplayLabel() : "Day";
        FishingZoneKind zone = (fc != null && fc.AimTargetIsWater) ? fc.AimTargetZone : FishingZoneKind.Lake;
        string hotspotTag = (fc != null && fc.AimTargetIsWater && fc.AimTargetInHotspot)
            ? "  <color=#4EF5D8><b>★ HOTSPOT</b></color>"
            : "";
        _pillTitleText.text = $"<color=#E6C174>✦</color> {FishingCatalog.GetZoneLabel(zone)}{hotspotTag}  <color=#8C7A5B>|</color>  {envStr}";

        if (!FishingInventoryState.HasRod)
        {
            AnglerNpcInteractable nearestAngler = null;
            float nearestDist = float.MaxValue;
            for (int i = 0; i < AnglerNpcInteractable.All.Count; i++)
            {
                var a = AnglerNpcInteractable.All[i];
                if (a == null) continue;
                float d = Vector3.Distance(a.transform.position, local.transform.position);
                if (d < nearestDist) { nearestDist = d; nearestAngler = a; }
            }

            _pillGearText.text = GameLocalization.T(
                "<color=#FFD97D>No Rod — Talk to Angler [G]</color>",
                "<color=#FFD97D>ยังไม่มีเบ็ด — คุยกับชาวประมง [G]</color>");
            if (nearestAngler != null)
            {
                string arrow = ComputeCompassArrow(local.transform.position, nearestAngler.transform.position);
                _pillHintText.text = GameLocalization.T(
                    $"Nearest Shop: {nearestAngler.DisplayName} ({nearestDist:0}m {arrow})  •  [L] Book",
                    $"ร้านใกล้สุด: {nearestAngler.DisplayName} ({nearestDist:0}ม. {arrow})  •  [L] สมุด");
            }
            else
            {
                _pillHintText.text = GameLocalization.T(
                    "Check Minimap cyan diamond icon for Angler Pier  •  [L] Book",
                    "ดูหมุดเพชรสีฟ้าบนแผนที่เพื่อไปหาชาวประมง  •  [L] สมุด");
            }
        }
        else
        {
            string kRod = FishingController.KeyPrefs.Label(FishingController.KeyPrefs.RodToggleKey);
            string kBait = FishingController.KeyPrefs.Label(FishingController.KeyPrefs.BaitCycleKey);
            string kLog = FishingController.KeyPrefs.Label(FishingController.KeyPrefs.LogbookKey);
            FishingRodSpec rod = FishingCatalog.GetRod(FishingInventoryState.EquippedRodTier);
            FishingReelSpec reel = FishingCatalog.GetReel(FishingInventoryState.EquippedReelTier);
            _pillGearText.text = $"{GameLocalization.T(rod.nameEn, rod.nameTh)}  •  {GameLocalization.T(reel.nameEn, reel.nameTh)}";
            _pillHintText.text = fishingMode
                ? GameLocalization.T($"[LMB] Cast & Reel   [{kRod}] Stow   [{kBait}] Bait   [{kLog}] Book", $"[คลิกซ้าย] เหวี่ยง/เย่อ   [{kRod}] เก็บเบ็ด   [{kBait}] เหยื่อ   [{kLog}] สมุดปลา")
                : GameLocalization.T($"[{kRod}] Draw Rod   [{kLog}] Fishpedia   •   Bag: ", $"[{kRod}] ถือเบ็ด   [{kLog}] สมุดปลา   •   กระเป๋า: ") + $"{FishingInventoryState.FishBagCount}/{FishingInventoryState.MaxBagSlots}";
        }

        FishingBaitSpec bait = FishingCatalog.GetBait(FishingInventoryState.EquippedBaitId);
        int baitQty = bait != null ? FishingInventoryState.GetBaitCount(bait.baitId) : 0;
        bool hasActiveBait = bait != null && baitQty > 0;
        if (_baitBtnBg != null)
        {
            _baitBtnBg.color = hasActiveBait
                ? new Color(0.10f, 0.48f, 0.36f, 1f)
                : new Color(0.24f, 0.18f, 0.14f, 0.92f);
        }
        _baitBtnText.color = hasActiveBait ? new Color(0.95f, 1f, 0.72f, 1f) : new Color(0.84f, 0.78f, 0.68f, 1f);
        _baitBtnText.text = hasActiveBait
            ? GameLocalization.Tf("★ BAIT: {0} (x{1})", "★ ใส่เหยื่อ: {0} (x{1})", GameLocalization.T(bait.nameEn, bait.nameTh), baitQty)
            : GameLocalization.T("Bait: None [J]", "ยังไม่ใส่เหยื่อ [J]");

        _pediaBtnText.text = $"{FishingInventoryState.DiscoveredSpeciesCount}/{FishingCatalog.AllFish.Length}";
    }

    private void UpdateActiveMinigameOverlays()
    {
        FishingController fc = FishingController.LocalInstance;
        FishingController.FishingState state = fc != null ? fc.State : FishingController.FishingState.StanceOff;

        // Toast
        bool showToast = fc != null && !string.IsNullOrEmpty(fc.StatusToastMessage) && Time.time < fc.StatusToastUntil;
        if (_toastGo.activeSelf != showToast) _toastGo.SetActive(showToast);
        if (showToast)
        {
            _toastText.text = fc.StatusToastMessage;
            _toastText.color = fc.StatusToastColor;
        }

        // Cast Charge
        bool showCharge = state == FishingController.FishingState.CastingCharge;
        if (_chargeGo.activeSelf != showCharge) _chargeGo.SetActive(showCharge);
        if (showCharge)
        {
            _chargeFill.fillAmount = fc.CastChargeNormalized;
            _chargeFill.color = !fc.AimTargetIsWater
                ? new Color(0.95f, 0.34f, 0.28f, 1f)
                : (fc.AimTargetInHotspot ? new Color(1f, 0.86f, 0.28f, 1f) : new Color(0.24f, 0.88f, 0.96f, 1f));
            _chargeLabel.text = fc.AimTargetIsWater
                ? (fc.AimTargetInHotspot
                    ? GameLocalization.T($"★ HOTSPOT CAST {(int)(fc.CastChargeNormalized * 100)}%", $"★ วงฝูงปลา! เหวี่ยง {(int)(fc.CastChargeNormalized * 100)}%")
                    : GameLocalization.T($"CAST POWER {(int)(fc.CastChargeNormalized * 100)}%", $"กำลังเหวี่ยง {(int)(fc.CastChargeNormalized * 100)}%"))
                : GameLocalization.T("AIM AT WATER!", "เล็งให้ลงน้ำ!");
        }

        // Waiting For Bite
        bool showWait = state == FishingController.FishingState.WaitingForBite;
        if (_waitGo.activeSelf != showWait) _waitGo.SetActive(showWait);
        if (showWait)
        {
            string dots = new string('.', ((int)(Time.time * 2.5f) % 3) + 1);
            FishingBaitSpec activeB = FishingCatalog.GetBait(FishingInventoryState.EquippedBaitId);
            int activeBQ = activeB != null ? FishingInventoryState.GetBaitCount(activeB.baitId) : 0;
            string baitInfo = (activeB != null && activeBQ > 0)
                ? GameLocalization.Tf("  •  <color=#6EFFD8>★ {0} (x{1})</color>", "  •  <color=#6EFFD8>★ เหยื่อ: {0} (x{1})</color>", GameLocalization.T(activeB.nameEn, activeB.nameTh), activeBQ)
                : GameLocalization.T("  •  No Bait", "  •  ไม่ใส่เหยื่อ");
            _waitText.text = GameLocalization.T(
                $"Waiting for bite{dots}{baitInfo}  [LMB Cancel]",
                $"กำลังรอปลากินเหยื่อ{dots}{baitInfo}  [คลิกเก็บสาย]");
        }

        // Bite Alert
        bool showBite = state == FishingController.FishingState.BiteHookWindow;
        if (_biteGo.activeSelf != showBite) _biteGo.SetActive(showBite);
        if (showBite)
        {
            float frac = Mathf.Clamp01(fc.BiteRemainingSeconds / Mathf.Max(0.05f, fc.BiteTotalSeconds));
            _biteFill.fillAmount = frac;
            float pulse = 1f + Mathf.Sin(Time.time * 24f) * 0.06f;
            _biteGo.transform.localScale = new Vector3(pulse, pulse, 1f);
            _biteText.text = GameLocalization.T("! FISH BITING — CLICK [LMB] !", "! ปลาตอดแล้ว — รีบกด [คลิกซ้าย] วัดเบ็ด !");
        }

        // Reeling Minigame
        bool showReel = state == FishingController.FishingState.ReelingMinigame && fc.HookedFish != null;
        if (_reelPanelGo.activeSelf != showReel) _reelPanelGo.SetActive(showReel);
        if (showReel)
        {
            const float trackHeight = 320f;
            float halfH = trackHeight * fc.MinigameTrackerSize;
            _trackerRect.sizeDelta = new Vector2(46f, halfH);
            _trackerRect.anchoredPosition = new Vector2(0f, (fc.MinigameTrackerPos - 0.5f) * trackHeight);
            _trackerImg.color = fc.MinigameFishInZone
                ? new Color(0.24f, 0.88f, 0.52f, 0.72f)
                : new Color(0.76f, 0.62f, 0.30f, 0.45f);

            _fishMarkerRect.anchoredPosition = new Vector2(0f, (fc.MinigameFishPos - 0.5f) * trackHeight);
            _fishMarkerImg.color = fc.MinigameFishInZone
                ? new Color(1f, 0.92f, 0.42f, 1f)
                : new Color(1f, 0.48f, 0.25f, 1f);

            _tensionFill.fillAmount = fc.MinigameLineTension;
            _tensionFill.color = fc.MinigameLineTension > 0.78f
                ? new Color(0.96f, 0.24f, 0.22f, 1f)
                : (fc.MinigameLineTension > 0.52f ? new Color(0.98f, 0.72f, 0.22f, 1f) : new Color(0.24f, 0.82f, 0.98f, 1f));

            _progressFill.fillAmount = fc.MinigameCatchProgress;

            _reelFishTitleText.text = $"<color=#{ColorUtility.ToHtmlStringRGB(FishingCatalog.GetRarityColor(fc.HookedFish.rarity))}>{FishingCatalog.GetRarityLabel(fc.HookedFish.rarity)}</color>";

            if (_surgeBannerGo.activeSelf != fc.MinigameSurgeActive)
                _surgeBannerGo.SetActive(fc.MinigameSurgeActive);
            if (fc.MinigameSurgeActive)
            {
                float p = 1f + Mathf.Sin(Time.time * 22f) * 0.05f;
                _surgeBannerGo.transform.localScale = new Vector3(p, p, 1f);
                _surgeBannerText.text = GameLocalization.T(
                    $"SURGE! PRESS [RMB] TO COUNTER ({fc.MinigameSurgeRemaining:0.0}s)",
                    $"ปลากระชาก! กด [คลิกขวา] สวนกลับ ({fc.MinigameSurgeRemaining:0.0}วิ)");
            }
        }

        // Catch Result Card
        bool showCatch = state == FishingController.FishingState.CatchResult && fc.LastCatchSummary.HasValue;
        if (_catchCardGo.activeSelf != showCatch)
        {
            _catchCardGo.SetActive(showCatch);
            if (!showCatch) _hasRenderedCatch = false;
        }
        if (showCatch && (!_hasRenderedCatch || _renderedCatch.Species != fc.LastCatchSummary.Value.Species || Math.Abs(_renderedCatch.WeightKg - fc.LastCatchSummary.Value.WeightKg) > 0.001f))
        {
            _renderedCatch = fc.LastCatchSummary.Value;
            _hasRenderedCatch = true;
            RenderCatchCard(_renderedCatch);
        }
    }

    private void RenderCatchCard(FishingController.CatchSummary s)
    {
        Color rarCol = FishingCatalog.GetRarityColor(s.Species.rarity);
        _catchRibbonBg.color = Color.Lerp(rarCol, Color.black, 0.35f);
        _catchRarityText.text = FishingCatalog.GetRarityLabel(s.Species.rarity).ToUpperInvariant();
        _catchNameText.text = GameLocalization.T(s.Species.nameEn, s.Species.nameTh);
        _catchStatsText.text = GameLocalization.T(
            $"Weight: <b>{s.WeightKg:0.00} kg</b>   •   Sell Price: <color=#FFD56B><b>{s.SellGold} G</b></color>   •   {FishingCatalog.GetZoneLabel(s.Zone)}",
            $"น้ำหนัก: <b>{s.WeightKg:0.00} กก.</b>   •   ราคาขาย: <color=#FFD56B><b>{s.SellGold} G</b></color>   •   {FishingCatalog.GetZoneLabel(s.Zone)}");

        string badges = "";
        if (s.IsNewDiscovery) badges += GameLocalization.T("★ NEW FISHPEDIA SPECIES!   ", "★ บันทึกสายพันธุ์ใหม่ในสมุด!   ");
        if (s.IsNewPersonalBest) badges += GameLocalization.T("★ NEW PERSONAL RECORD!", "★ สถิติน้ำหนักใหม่!");
        if (s.BagWasFull) badges += GameLocalization.T(" (Fish Bag Full — Not Stored)", " (กระเป๋าปลาเต็ม)");
        _catchBadgesText.text = badges;
        _catchDescText.text = GameLocalization.T(s.Species.descEn, s.Species.descTh);
    }

    // ------------------------------------------------------------------ NPC Modal Refresh

    private void RefreshModalContentsIfDirty()
    {
        string sig = $"{(int)_activeTab}|{(int)_bagSortMode}|{_bagRarityFilter}|{_rebindingSlot}|{FishingInventoryState.EquippedRodTier}|{FishingInventoryState.EquippedReelTier}|{FishingInventoryState.EquippedBaitId}|{FishingInventoryState.FishBagCount}|{FishingInventoryState.DiscoveredSpeciesCount}|{FishingInventoryState.BountiesCompleted}|{FishingInventoryState.ClaimedMilestonesMask}|{(PlayerCombat.Local != null ? PlayerCombat.Local.NetworkGold : 0)}|{(FishingEnvironment.Instance != null ? FishingEnvironment.Instance.GetTimeWeatherDisplayLabel() : "")}";
        if (_forceModalRefresh || sig != _lastContentSignature)
        {
            _lastContentSignature = sig;
            _forceModalRefresh = false;
            RefreshModalContents();
        }
    }

    private void RefreshModalContents()
    {
        int gold = PlayerCombat.Local != null ? PlayerCombat.Local.NetworkGold : 0;
        if (_modalTitleText != null)
            _modalTitleText.text = GameLocalization.T("OLD MARINER KAI — ANGLER'S WHARF", "ลุงไค ชาวประมง — ท่าเรือ & สมุดสะสมปลา");
        if (_pediaGridTitleText != null)
            _pediaGridTitleText.text = GameLocalization.T("SPECIES LOGBOOK — BLACK SILHOUETTE = NOT CAUGHT YET", "สารานุกรมปลา 20 สายพันธุ์ (เงาดำ = ยังไม่เคยตกได้)");

        _modalGoldText.text = $"<color=#FFD56B><b>{gold:N0} G</b></color>";
        _modalBagCountText.text = GameLocalization.T(
            $"Bag: {FishingInventoryState.FishBagCount}/{FishingInventoryState.MaxBagSlots}",
            $"กระเป๋าปลา: {FishingInventoryState.FishBagCount}/{FishingInventoryState.MaxBagSlots}");
        _modalPediaCountText.text = GameLocalization.T(
            $"Fishpedia: {FishingInventoryState.DiscoveredSpeciesCount}/{FishingCatalog.AllFish.Length}",
            $"สมุดสะสม: {FishingInventoryState.DiscoveredSpeciesCount}/{FishingCatalog.AllFish.Length}");
        _modalEnvText.text = FishingEnvironment.Instance != null
            ? FishingEnvironment.Instance.GetTimeWeatherDisplayLabel()
            : "Day • Clear";

        string[] liveTabLabels =
        {
            GameLocalization.T("Fish Bag & Bounty", "กระเป๋าปลา & ใบสั่ง"),
            GameLocalization.T("Rods & Reels", "ร้านเบ็ด & รอก"),
            GameLocalization.T("Bait Shop", "ร้านเหยื่อตกปลา"),
            GameLocalization.T("Fishpedia (20)", "สมุดปลา (20)")
        };
        for (int i = 0; i < 4; i++)
        {
            bool active = (int)_activeTab == i;
            if (_tabImages[i] != null)
                _tabImages[i].color = active ? GrimoireTheme.BrassGold : GrimoireTheme.LeatherMid;
            if (_tabTexts[i] != null)
                _tabTexts[i].text = liveTabLabels[i];
        }

        for (int i = _dynamicRows.Count - 1; i >= 0; i--)
        {
            if (_dynamicRows[i] != null) Destroy(_dynamicRows[i]);
        }
        _dynamicRows.Clear();

        bool showPedia = _activeTab == NpcTab.Fishpedia;
        if (_scrollAreaGo != null && _scrollAreaGo.activeSelf == showPedia)
            _scrollAreaGo.SetActive(!showPedia);
        if (_fishpediaRootGo != null && _fishpediaRootGo.activeSelf != showPedia)
            _fishpediaRootGo.SetActive(showPedia);

        if (!showPedia)
            FishpediaPreviewStudio.Instance?.StopLivePreview();

        switch (_activeTab)
        {
            case NpcTab.SellFish:
                BuildSellFishTab();
                break;
            case NpcTab.RodsReels:
                BuildRodsAndReelsTab();
                break;
            case NpcTab.BaitShop:
                BuildBaitShopTab();
                break;
            case NpcTab.Fishpedia:
                RefreshFishpediaBook();
                break;
        }
    }

    private static bool IsNearAnyAngler()
    {
        var local = PlayerCombat.Local;
        if (local == null) return false;
        Vector3 p = local.transform.position;
        for (int i = 0; i < AnglerNpcInteractable.All.Count; i++)
        {
            var a = AnglerNpcInteractable.All[i];
            if (a != null && Vector3.Distance(a.transform.position, p) <= 8.0f)
                return true;
        }
        return false;
    }

    private void BuildSellFishTab()
    {
        bool nearKai = IsNearAnyAngler();

        if (FishingController.CoopHeaviestCatch.HasValue)
        {
            var top = FishingController.CoopHeaviestCatch.Value;
            AddSectionHeader(
                GameLocalization.Tf("★ Room Record Catch: {0} — {1} ({2:0.00} kg • {3})", "★ สถิติปลาใหญ่สุดในห้อง Co-op: {0} — {1} ({2:0.00} กก. • {3})", top.AnglerName, top.FishName, top.WeightKg, FishingCatalog.GetRarityLabel(top.Rarity)),
                "");
        }

        // ใบสั่งตกปลาหมุนเวียน (Angler Bounty Order)
        FishingInventoryState.GetActiveBountyProgress(out var bounty, out int matchCount, out bool bountyReady);
        string bountyHeader = GameLocalization.Tf(
            "★ Angler Order #{0}: {1}  ({2}/{3}) — Reward: +{4}G, +{5} EXP, +{6} Bait",
            "★ ใบสั่งลุงไค #{0}: {1}  ({2}/{3}) — รางวัล: +{4}G, +{5} EXP, เหยื่อ +{6}",
            FishingInventoryState.BountiesCompleted + 1,
            GameLocalization.T(bounty.titleEn, bounty.titleTh),
            Mathf.Min(matchCount, bounty.requiredCount),
            bounty.requiredCount,
            bounty.rewardGold,
            bounty.rewardExp,
            bounty.rewardBaitQty);

        if (bountyReady && nearKai)
        {
            AddActionBanner(
                bountyHeader,
                GameLocalization.T("Turn In Bounty!", "ส่งใบสั่งรับรางวัล!"),
                new Color(0.18f, 0.54f, 0.72f, 1f),
                () =>
                {
                    if (FishingInventoryState.TryTurnInAnglerBounty(out _))
                    {
                        GameAudioManager.Play(GameSfxCue.ShopSell);
                        _forceModalRefresh = true;
                    }
                });
        }
        else
        {
            AddSectionHeader(
                bountyHeader,
                bountyReady
                    ? GameLocalization.T("Ready! Visit Old Mariner Kai at the lake pier to turn in.", "ครบแล้ว! เดินไปหาลุงไคที่ริมทะเลสาบเพื่อส่งงานรับรางวัล")
                    : GameLocalization.T("Tip: Rare+ fish can also be eaten for Attack Buffs!", "ทิป: กินปลาหายาก (Rare+) เพื่อรับบัฟเพิ่มพลังโจมตีชั่วคราวได้!"));
        }

        IReadOnlyList<CaughtFishRecord> bag = FishingInventoryState.FishBag;
        if (bag.Count == 0)
        {
            AddSectionHeader(
                GameLocalization.T("Your Fish Bag is empty!", "กระเป๋าเก็บปลายังว่างอยู่"),
                GameLocalization.T("Cast your rod [K] into the lake outside (aim for glowing Hotspots!) to catch fish.", "ถือเบ็ด [K] แล้วเหวี่ยงลงบ่อน้ำด้านหน้า (เล็งวงฝูงปลาเรืองแสงได้โบนัสเพิ่ม!)"));
            return;
        }

        int totalValue = 0;
        for (int i = 0; i < bag.Count; i++) totalValue += bag[i].sellGold;

        if (nearKai)
        {
            AddActionBanner(
                GameLocalization.T($"Catch Ready to Sell ({bag.Count} Fish) — Total: {totalValue:N0} G", $"ปลาพร้อมขาย ({bag.Count} ตัว) — มูลค่ารวม: {totalValue:N0} G"),
                GameLocalization.T($"Sell All (+{totalValue:N0} G)", $"ขายทั้งหมด (+{totalValue:N0} G)"),
                new Color(0.14f, 0.56f, 0.36f, 1f),
                () =>
                {
                    if (FishingInventoryState.TrySellAllFish(out _, out _, out _))
                    {
                        GameAudioManager.Play(GameSfxCue.ShopSell);
                        _forceModalRefresh = true;
                    }
                });
        }
        else
        {
            AddSectionHeader(
                GameLocalization.T($"Fish Bag ({bag.Count} Fish • Worth {totalValue:N0} G)", $"กระเป๋าปลา ({bag.Count} ตัว • มูลค่ารวม {totalValue:N0} G)"),
                GameLocalization.T("Eat fresh fish for HP/STA & ATK Buffs anywhere — visit Kai at the lake to sell.", "กินปลาสดเพื่อฟื้น HP/STA และรับบัฟ ATK ได้ทุกที่ — ไปหาลุงไคเพื่อขายรับทอง"));
        }

        AddBagSortBar();
        AddBagRarityFilterBar();

        var sortedIndices = new List<int>(bag.Count);
        for (int i = 0; i < bag.Count; i++)
        {
            if (_bagRarityFilter >= 0)
            {
                var dCheck = FishingCatalog.GetFish(bag[i].fishId);
                if (dCheck == null || (int)dCheck.rarity != _bagRarityFilter) continue;
            }
            sortedIndices.Add(i);
        }

        if (_bagSortMode == BagSortMode.Newest)
        {
            sortedIndices.Reverse();
        }
        else if (_bagSortMode == BagSortMode.ValueDesc)
        {
            sortedIndices.Sort((a, b) => bag[b].sellGold.CompareTo(bag[a].sellGold));
        }
        else if (_bagSortMode == BagSortMode.RarityDesc)
        {
            sortedIndices.Sort((a, b) =>
            {
                var da = FishingCatalog.GetFish(bag[a].fishId);
                var db = FishingCatalog.GetFish(bag[b].fishId);
                int ra = da != null ? (int)da.rarity : 0;
                int rb = db != null ? (int)db.rarity : 0;
                int cmp = rb.CompareTo(ra);
                return cmp != 0 ? cmp : bag[b].sellGold.CompareTo(bag[a].sellGold);
            });
        }

        for (int k = 0; k < sortedIndices.Count; k++)
        {
            int indexCopy = sortedIndices[k];
            CaughtFishRecord rec = bag[indexCopy];
            FishSpeciesDef def = FishingCatalog.GetFish(rec.fishId);
            string title = def != null ? GameLocalization.T(def.nameEn, def.nameTh) : rec.fishId;
            Color rarCol = def != null ? FishingCatalog.GetRarityColor(def.rarity) : Color.white;
            string rarityTag = def != null ? FishingCatalog.GetRarityLabel(def.rarity) : "";
            FishingCatalog.GetFishMealStats(def, rec.weightKg, out int healHp, out _, out int atkBuff, out _);
            string buffHint = atkBuff > 0 ? $"  •  +{atkBuff} ATK" : "";
            string sub = $"{rarityTag}  •  {rec.weightKg:0.00} kg  •  {FishingCatalog.GetZoneLabel((FishingZoneKind)rec.zoneKind)}{buffHint}";
            string eatLabel = atkBuff > 0
                ? GameLocalization.T($"Eat +{healHp}/+{atkBuff}ATK", $"กิน +{healHp}/+{atkBuff}ATK")
                : GameLocalization.T($"Eat +{healHp} HP", $"กิน +{healHp} HP");

            if (nearKai)
            {
                AddDoubleActionRowCard(
                    title,
                    rarCol,
                    sub,
                    eatLabel,
                    true,
                    () =>
                    {
                        if (FishingInventoryState.TryEatFishAt(indexCopy, out _))
                        {
                            GameAudioManager.Play(GameSfxCue.UiClick);
                            _forceModalRefresh = true;
                        }
                    },
                    GameLocalization.T($"Sell +{rec.sellGold} G", $"ขาย +{rec.sellGold} G"),
                    true,
                    () =>
                    {
                        if (!IsNearAnyAngler()) return;
                        if (FishingInventoryState.TrySellFishAt(indexCopy, out _, out _))
                        {
                            GameAudioManager.Play(GameSfxCue.ShopSell);
                            _forceModalRefresh = true;
                        }
                    });
            }
            else
            {
                AddRowCard(
                    title,
                    rarCol,
                    sub,
                    eatLabel,
                    new Color(0.18f, 0.46f, 0.44f, 1f),
                    true,
                    () =>
                    {
                        if (FishingInventoryState.TryEatFishAt(indexCopy, out _))
                        {
                            GameAudioManager.Play(GameSfxCue.UiClick);
                            _forceModalRefresh = true;
                        }
                    });
            }
        }
    }

    private void AddBagSortBar()
    {
        GameObject row = new GameObject("SortBar", typeof(RectTransform), typeof(LayoutElement));
        row.transform.SetParent(_contentRoot, false);
        row.GetComponent<LayoutElement>().preferredHeight = 32f;

        Text lbl = MakeText("SortLbl", row.transform, Vector2.zero, new Vector2(180f, 26f), 12, FontStyle.Bold, GrimoireTheme.InkSecondary, TextAnchor.MiddleLeft);
        AnchorTopLeft(lbl.rectTransform, 8f, -3f, 180f, 26f);
        lbl.text = GameLocalization.T("Sort Catch By:", "เรียงลำดับปลา:");

        string[] labels =
        {
            GameLocalization.T("Newest", "ล่าสุด"),
            GameLocalization.T("Highest Value", "ราคาสูงสุด"),
            GameLocalization.T("Rarity", "ความหายาก")
        };

        for (int i = 0; i < 3; i++)
        {
            int modeIdx = i;
            bool active = (int)_bagSortMode == i;
            Button sb = MakeButton($"Sort_{i}", row.transform, Vector2.zero, new Vector2(140f, 26f),
                active ? GrimoireTheme.BrassGold : GrimoireTheme.LeatherMid, labels[i], 11, out Text sTxt, () =>
                {
                    _bagSortMode = (BagSortMode)modeIdx;
                    _forceModalRefresh = true;
                });
            StyleGoldSlotButton(sb);
            ApplyBestFit(sTxt, 8, 11);
            AnchorTopLeft((RectTransform)sb.transform, 196f + i * 148f, -3f, 140f, 26f);
        }

        _dynamicRows.Add(row);
    }

    private void AddBagRarityFilterBar()
    {
        GameObject row = new GameObject("RarityFilterBar", typeof(RectTransform), typeof(LayoutElement));
        row.transform.SetParent(_contentRoot, false);
        row.GetComponent<LayoutElement>().preferredHeight = 30f;

        Text lbl = MakeText("FilterLbl", row.transform, Vector2.zero, new Vector2(120f, 24f), 11, FontStyle.Bold, GrimoireTheme.InkSecondary, TextAnchor.MiddleLeft);
        AnchorTopLeft(lbl.rectTransform, 8f, -3f, 120f, 24f);
        lbl.text = GameLocalization.T("Filter Rarity:", "กรองระดับปลา:");

        string[] fLabels =
        {
            GameLocalization.T("All", "ทั้งหมด"),
            GameLocalization.T("Common", "ทั่วไป"),
            GameLocalization.T("Uncommon", "ไม่ธรรมดา"),
            GameLocalization.T("Rare", "หายาก"),
            GameLocalization.T("Epic", "มหากาพย์"),
            GameLocalization.T("Legendary", "ตำนาน")
        };

        for (int i = 0; i < fLabels.Length; i++)
        {
            int filterVal = i - 1; // -1 = All, 0..4 = Rarity
            bool active = _bagRarityFilter == filterVal;
            Button fb = MakeButton($"Filt_{i}", row.transform, Vector2.zero, new Vector2(114f, 24f),
                active ? GrimoireTheme.BrassGold : GrimoireTheme.LeatherMid, fLabels[i], 10, out Text fTxt, () =>
                {
                    _bagRarityFilter = filterVal;
                    _forceModalRefresh = true;
                });
            StyleGoldSlotButton(fb);
            ApplyBestFit(fTxt, 8, 10);
            AnchorTopLeft((RectTransform)fb.transform, 132f + i * 119f, -3f, 114f, 24f);
        }

        _dynamicRows.Add(row);
    }

    private void BuildRodsAndReelsTab()
    {
        if (!FishingInventoryState.HasRod)
        {
            AddActionBanner(
                GameLocalization.T("Welcome to the Wharf! Claim your FREE Starter Fishing Kit:", "ยินดีต้อนรับสู่ท่าเรือ! รับชุดเบ็ดตกปลาเริ่มต้นฟรี:"),
                GameLocalization.T("Claim Free Kit", "รับเบ็ด + เหยื่อฟรี!"),
                new Color(0.14f, 0.58f, 0.42f, 1f),
                () =>
                {
                    if (FishingInventoryState.TryClaimStarterRodKit(out _))
                    {
                        GameAudioManager.Play(GameSfxCue.ShopBuy);
                        _forceModalRefresh = true;
                    }
                });
        }

        AddSectionHeader(
            GameLocalization.T("FISHING RODS (Cast Range • Wait Speed • Luck • Calm Fish)", "เบ็ดตกปลา (ระยะเหวี่ยง • รอเร็ว • โอกาสปลาหายาก • คุมปลานิ่งขึ้น)"),
            "");

        for (int i = 0; i < FishingCatalog.Rods.Length; i++)
        {
            FishingRodSpec rod = FishingCatalog.Rods[i];
            bool owned = FishingInventoryState.OwnedRodTier >= rod.tier;
            bool equipped = FishingInventoryState.EquippedRodTier == rod.tier;
            bool canBuyNext = FishingInventoryState.OwnedRodTier == rod.tier - 1 || (rod.tier == 0 && !FishingInventoryState.HasRod);

            int costGold = rod.tier == 0 && !FishingInventoryState.HasRod ? 0 : rod.buyCostGold;
            string stats = $"Range {rod.maxCastDistance:0}m  •  Wait -{Mathf.RoundToInt(rod.waitReductionRatio * 100f)}%  •  Luck +{Mathf.RoundToInt(rod.rareLuckBonus * 100f)}%  •  Calm {Mathf.RoundToInt((1f - rod.fishCalmFactor) * 100f)}%";
            string btnLabel = equipped
                ? GameLocalization.T("EQUIPPED", "ใส่อยู่")
                : (owned
                    ? GameLocalization.T("Owned", "มีแล้ว")
                    : (costGold == 0 ? GameLocalization.T("FREE", "ฟรี") : $"{costGold:N0} G"));

            int tierCopy = rod.tier;
            bool clickable = !owned && canBuyNext;
            AddRowCard(
                GameLocalization.T(rod.nameEn, rod.nameTh),
                owned ? GrimoireTheme.InkEmerald : GrimoireTheme.InkPrimary,
                stats,
                btnLabel,
                equipped ? GrimoireTheme.InkEmerald : (clickable ? new Color(0.68f, 0.50f, 0.16f, 1f) : new Color(0.32f, 0.28f, 0.24f, 0.8f)),
                clickable,
                () =>
                {
                    if (FishingInventoryState.TryBuyRodUpgrade(tierCopy, out _))
                    {
                        GameAudioManager.Play(GameSfxCue.ShopBuy);
                        _forceModalRefresh = true;
                    }
                    else
                    {
                        GameAudioManager.Play(GameSfxCue.Warning);
                    }
                });
        }

        AddSectionHeader(
            GameLocalization.T("REELS & LINES (Reel Speed • Tension Limit • Sweet-Spot Width)", "รอก & สายเอ็น (ดึงไว • สายทนแรงตึง • กรอบเย่อกว้างขึ้น)"),
            "");

        for (int i = 0; i < FishingCatalog.Reels.Length; i++)
        {
            FishingReelSpec reel = FishingCatalog.Reels[i];
            bool owned = FishingInventoryState.OwnedReelTier >= reel.tier;
            bool equipped = FishingInventoryState.EquippedReelTier == reel.tier;
            bool canBuyNext = FishingInventoryState.OwnedReelTier == reel.tier - 1;

            string stats = $"Reel Speed x{reel.reelSpeedBonus:0.00}  •  Tension Cap x{reel.maxTensionCapacity:0.00}  •  Bar x{reel.trackerHeightScale:0.00}";
            string btnLabel = equipped ? GameLocalization.T("EQUIPPED", "ใส่อยู่") : (owned ? GameLocalization.T("Owned", "มีแล้ว") : $"{reel.buyCostGold:N0} G");
            int tierCopy = reel.tier;
            bool clickable = !owned && canBuyNext;

            AddRowCard(
                GameLocalization.T(reel.nameEn, reel.nameTh),
                owned ? GrimoireTheme.InkEmerald : GrimoireTheme.InkPrimary,
                stats,
                btnLabel,
                equipped ? GrimoireTheme.InkEmerald : (clickable ? new Color(0.68f, 0.50f, 0.16f, 1f) : new Color(0.32f, 0.28f, 0.24f, 0.8f)),
                clickable,
                () =>
                {
                    if (FishingInventoryState.TryBuyReelUpgrade(tierCopy, out _))
                    {
                        GameAudioManager.Play(GameSfxCue.ShopBuy);
                        _forceModalRefresh = true;
                    }
                    else
                    {
                        GameAudioManager.Play(GameSfxCue.Warning);
                    }
                });
        }

        AddSectionHeader(
            GameLocalization.T("FISHING CONTROLS & KEYBINDS (Click to Rebind)", "ปุ่มควบคุมระบบตกปลา (คลิกเพื่อตั้งปุ่มเองได้)"),
            GameLocalization.T("[LMB] Cast, Hook & Reel   •   [RMB] Surge Counter   •   [Space] Jump Only", "[คลิกซ้าย] เหวี่ยง/วัด/เย่อ   •   [คลิกขวา] สวนจังหวะกระชาก   •   [Space] กระโดดเท่านั้น"));

        AddKeybindRebindRow();
    }

    private void AddKeybindRebindRow()
    {
        GameObject row = new GameObject("FishingKeybindRow", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        row.transform.SetParent(_contentRoot, false);
        row.GetComponent<LayoutElement>().preferredHeight = 46f;
        row.GetComponent<Image>().color = GrimoireTheme.ParchmentInset;

        string rodLbl = _rebindingSlot == 1
            ? GameLocalization.T("Press Key...", "กดปุ่มใหม่...")
            : GameLocalization.Tf("Rod: [{0}]", "ถือเบ็ด: [{0}]", FishingController.KeyPrefs.Label(FishingController.KeyPrefs.RodToggleKey));
        string baitLbl = _rebindingSlot == 2
            ? GameLocalization.T("Press Key...", "กดปุ่มใหม่...")
            : GameLocalization.Tf("Bait: [{0}]", "เหยื่อ: [{0}]", FishingController.KeyPrefs.Label(FishingController.KeyPrefs.BaitCycleKey));
        string logLbl = _rebindingSlot == 3
            ? GameLocalization.T("Press Key...", "กดปุ่มใหม่...")
            : GameLocalization.Tf("Book: [{0}]", "สมุดปลา: [{0}]", FishingController.KeyPrefs.Label(FishingController.KeyPrefs.LogbookKey));

        Button bRod = MakeButton("RebindRod", row.transform, Vector2.zero, new Vector2(196f, 32f),
            _rebindingSlot == 1 ? GrimoireTheme.BrassGold : GrimoireTheme.LeatherMid, rodLbl, 12, out Text tRod, () =>
            {
                _rebindingSlot = 1;
                _forceModalRefresh = true;
            });
        StyleGoldSlotButton(bRod);
        ApplyBestFit(tRod, 9, 12);
        AnchorTopLeft((RectTransform)bRod.transform, 14f, -7f, 196f, 32f);

        Button bBait = MakeButton("RebindBait", row.transform, Vector2.zero, new Vector2(196f, 32f),
            _rebindingSlot == 2 ? GrimoireTheme.BrassGold : GrimoireTheme.LeatherMid, baitLbl, 12, out Text tBait, () =>
            {
                _rebindingSlot = 2;
                _forceModalRefresh = true;
            });
        StyleGoldSlotButton(bBait);
        ApplyBestFit(tBait, 9, 12);
        AnchorTopLeft((RectTransform)bBait.transform, 222f, -7f, 196f, 32f);

        Button bLog = MakeButton("RebindLog", row.transform, Vector2.zero, new Vector2(196f, 32f),
            _rebindingSlot == 3 ? GrimoireTheme.BrassGold : GrimoireTheme.LeatherMid, logLbl, 12, out Text tLog, () =>
            {
                _rebindingSlot = 3;
                _forceModalRefresh = true;
            });
        StyleGoldSlotButton(bLog);
        ApplyBestFit(tLog, 9, 12);
        AnchorTopLeft((RectTransform)bLog.transform, 430f, -7f, 196f, 32f);

        Button bReset = MakeButton("ResetFishingKeys", row.transform, Vector2.zero, new Vector2(204f, 32f),
            new Color(0.45f, 0.24f, 0.20f, 1f), GameLocalization.T("Reset Default (K/J/L)", "คืนค่าเดิม (K/J/L)"), 11, out Text tRes, () =>
            {
                _rebindingSlot = 0;
                FishingController.KeyPrefs.ResetDefaults();
                GameAudioManager.Play(GameSfxCue.UiClick);
                _forceModalRefresh = true;
            });
        StyleGoldSlotButton(bReset);
        ApplyBestFit(tRes, 8, 11);
        AnchorTopLeft((RectTransform)bReset.transform, 642f, -7f, 204f, 32f);

        _dynamicRows.Add(row);
    }

    private void BuildBaitShopTab()
    {
        FishingBaitSpec curBait = FishingCatalog.GetBait(FishingInventoryState.EquippedBaitId);
        int curQty = curBait != null ? FishingInventoryState.GetBaitCount(curBait.baitId) : 0;
        if (curBait != null && curQty > 0)
        {
            AddActionBanner(
                GameLocalization.Tf(
                    "★ ACTIVE BAIT EQUIPPED: {0} (Remaining: x{1}) — Ready to Cast!",
                    "★ กำลังใส่เหยื่ออยู่: {0} (เหลือ {1} ชิ้น) — พร้อมเหวี่ยงเบ็ดทันที!",
                    GameLocalization.T(curBait.nameEn, curBait.nameTh), curQty),
                GameLocalization.T("Unequip Bait", "ถอดเหยื่อออก"),
                new Color(0.46f, 0.28f, 0.18f, 1f),
                () =>
                {
                    FishingInventoryState.SelectBait(string.Empty);
                    FishingController.LocalInstance?.NotifyBaitEquippedToast();
                    _forceModalRefresh = true;
                });
        }
        else
        {
            AddSectionHeader(
                GameLocalization.T("ACTIVE BAIT: NONE (Casting without bait)", "สถานะเหยื่อ: ยังไม่ได้ใส่เหยื่อ"),
                GameLocalization.T("Buy & Equip bait below to speed up bite times and unlock rare/night fish! Press [J] anytime to switch.", "ซื้อและกดสวมใส่เหยื่อด้านล่างเพื่อลดเวลารอและเพิ่มโอกาสเจอปลาหายาก! กด [J] เพื่อสลับเหยื่อขณะถือเบ็ด"));
        }

        AddSectionHeader(
            GameLocalization.T("BAIT SHOP — PACK OF x5", "ร้านขายเหยื่อตกปลา — แพ็กละ 5 ชิ้น"),
            "");

        for (int i = 0; i < FishingCatalog.Baits.Length; i++)
        {
            FishingBaitSpec bait = FishingCatalog.Baits[i];
            if (bait == null || string.IsNullOrEmpty(bait.baitId)) continue;

            int qty = FishingInventoryState.GetBaitCount(bait.baitId);
            bool equipped = FishingInventoryState.EquippedBaitId == bait.baitId && qty > 0;
            string stats = $"{GameLocalization.T(bait.descEn, bait.descTh)}  •  In Bag: x{qty}" + (equipped ? GameLocalization.T("  [★ ACTIVE]", "  [★ กำลังใส่อยู่]") : "");
            string idCopy = bait.baitId;

            AddDoubleActionRowCard(
                GameLocalization.T(bait.nameEn, bait.nameTh),
                equipped ? GrimoireTheme.InkEmerald : GrimoireTheme.InkPrimary,
                stats,
                equipped ? GameLocalization.T("★ ACTIVE", "★ ใส่อยู่") : GameLocalization.T("Equip", "ใส่เหยื่อ"),
                qty > 0 && !equipped,
                () =>
                {
                    FishingInventoryState.SelectBait(idCopy);
                    FishingController.LocalInstance?.NotifyBaitEquippedToast();
                    GameAudioManager.Play(GameSfxCue.UiClick);
                    _forceModalRefresh = true;
                },
                GameLocalization.T($"Buy x5 ({bait.buyCostPer5} G)", $"ซื้อ x5 ({bait.buyCostPer5} G)"),
                true,
                () =>
                {
                    if (FishingInventoryState.TryBuyBaitPack(idCopy, out _))
                    {
                        FishingController.LocalInstance?.NotifyBaitEquippedToast();
                        GameAudioManager.Play(GameSfxCue.ShopBuy);
                        _forceModalRefresh = true;
                    }
                    else
                    {
                        GameAudioManager.Play(GameSfxCue.Warning);
                    }
                });
        }
    }

    private void RefreshFishpediaBook()
    {
        var studio = FishpediaPreviewStudio.EnsureExists();
        int count = Mathf.Min(FishingCatalog.AllFish.Length, 20);
        _selectedFishIndex = Mathf.Clamp(_selectedFishIndex, 0, count - 1);

        for (int i = 0; i < count; i++)
        {
            FishSpeciesDef def = FishingCatalog.AllFish[i];
            FishpediaEntryData entry = FishingInventoryState.GetPediaEntry(def.fishId);
            bool discovered = entry != null && entry.caughtCount > 0;
            bool selected = i == _selectedFishIndex;

            if (_pediaSlotThumbs[i] != null)
            {
                Texture2D thumb = studio.GetOrRenderThumbnail(def.fishId, discovered);
                _pediaSlotThumbs[i].texture = thumb;
                _pediaSlotThumbs[i].color = Color.white;
            }

            if (_pediaSlotNames[i] != null)
            {
                _pediaSlotNames[i].text = discovered ? GameLocalization.T(def.nameEn, def.nameTh) : "???";
                _pediaSlotNames[i].color = discovered ? FishingCatalog.GetRarityColor(def.rarity) : GrimoireTheme.InkMuted;
            }

            if (_pediaSlotBorders[i] != null)
            {
                _pediaSlotBorders[i].color = selected
                    ? GrimoireTheme.BrassGoldBright
                    : (discovered ? new Color(0.58f, 0.46f, 0.24f, 0.95f) : new Color(0.28f, 0.22f, 0.16f, 0.65f));
            }
        }

        // อัปเดตหน้าโชว์รายละเอียดปลา 3D หมุนสดฝั่งขวา
        FishSpeciesDef sel = FishingCatalog.AllFish[_selectedFishIndex];
        FishpediaEntryData selEntry = FishingInventoryState.GetPediaEntry(sel.fishId);
        bool selDiscovered = selEntry != null && selEntry.caughtCount > 0;

        studio.SetLivePreview(sel.fishId, selDiscovered);
        if (_pediaLiveView != null)
            _pediaLiveView.texture = studio.LiveTexture;

        Color rarCol = FishingCatalog.GetRarityColor(sel.rarity);
        string rarityTag = FishingCatalog.GetRarityLabel(sel.rarity);
        if (_pediaDetailRibbonBg != null)
            _pediaDetailRibbonBg.color = selDiscovered ? Color.Lerp(rarCol, Color.black, 0.35f) : new Color(0.18f, 0.14f, 0.12f, 0.95f);
        if (_pediaDetailRarityText != null)
            _pediaDetailRarityText.text = rarityTag.ToUpperInvariant();

        if (_pediaDetailNameText != null)
        {
            _pediaDetailNameText.text = selDiscovered
                ? GameLocalization.T(sel.nameEn, sel.nameTh)
                : GameLocalization.T("??? — Undiscovered Species", "??? — ปลาปริศนายังไม่ค้นพบ");
            _pediaDetailNameText.color = selDiscovered ? GrimoireTheme.InkPrimary : GrimoireTheme.InkMuted;
        }

        if (_pediaDetailStatsText != null)
        {
            _pediaDetailStatsText.text = selDiscovered
                ? GameLocalization.T(
                    $"Caught: <b>{selEntry.caughtCount}</b>   •   Best Weight: <b>{selEntry.bestWeightKg:0.00} kg</b>\nRange: {sel.minWeightKg:0.0}–{sel.maxWeightKg:0.0} kg   •   Base Value: ~{sel.basePriceGold} G",
                    $"ตกได้แล้ว: <b>{selEntry.caughtCount} ตัว</b>   •   สถิติสูงสุด: <b>{selEntry.bestWeightKg:0.00} กก.</b>\nช่วงน้ำหนัก: {sel.minWeightKg:0.0}–{sel.maxWeightKg:0.0} กก.   •   ราคาฐาน: ~{sel.basePriceGold} G")
                : GameLocalization.T(
                    "Caught: <b>0</b>   •   Best Weight: <b>—</b>\nCatch this species at the Crescent Lake to unlock its full 3D entry!",
                    "ตกได้แล้ว: <b>0 ตัว</b>   •   สถิติสูงสุด: <b>—</b>\nลองตกปลาที่ทะเลสาบรูปจันทร์เสี้ยวเพื่อปลดล็อกข้อมูลและโมเดลสีจริง!");
        }

        string habitat = $"{FishingCatalog.GetZoneLabel(sel.primaryZone)}"
            + (sel.envPreference == FishEnvironmentPreference.NightOnly ? GameLocalization.T(" • Night Only", " • เฉพาะกลางคืน") : "")
            + (sel.envPreference == FishEnvironmentPreference.NightOrRain ? GameLocalization.T(" • More active at Night", " • ชุกชุมตอนกลางคืน") : "");
        if (_pediaDetailHintText != null)
            _pediaDetailHintText.text = GameLocalization.T($"Habitat & Activity: {habitat}", $"แหล่งอาศัย & ช่วงเวลา: {habitat}");

        if (_pediaDetailDescText != null)
        {
            _pediaDetailDescText.text = selDiscovered
                ? GameLocalization.T(sel.descEn, sel.descTh)
                : GameLocalization.T(
                    "Its dark silhouette is recorded in Kai's field journal. Hook it with matching bait or rod upgrades!",
                    "พบร่องรอยเงาสีดำในสมุดบันทึกของลุงไค ลองเปลี่ยนเหยื่อหรืออัปเกรดเบ็ดเพื่อตามล่ามันดู!");
        }

        if (_pediaMilestoneBtn != null && _pediaMilestoneBtnText != null && _pediaMilestoneBtnBg != null)
        {
            int claimIdx = FishingInventoryState.GetNextClaimableMilestoneIndex();
            int disc = FishingInventoryState.DiscoveredSpeciesCount;
            if (claimIdx >= 0)
            {
                var ms = FishingCatalog.Milestones[claimIdx];
                _pediaMilestoneBtn.interactable = true;
                _pediaMilestoneBtnBg.color = new Color(0.16f, 0.56f, 0.36f, 1f);
                _pediaMilestoneBtnText.text = GameLocalization.Tf(
                    "★ Claim ({0}/20) Reward: +{1}G, +{2} EXP, +{3} Bait",
                    "★ กดรับรางวัลครบ {0} ชนิด: +{1}G, +{2} EXP, เหยื่อ +{3}",
                    ms.requiredSpecies, ms.rewardGold, ms.rewardExp, ms.rewardBaitQty);
            }
            else
            {
                FishingCatalog.FishpediaMilestoneSpec nextSpec = null;
                for (int m = 0; m < FishingCatalog.Milestones.Length; m++)
                {
                    if (!FishingInventoryState.IsMilestoneClaimed(m))
                    {
                        nextSpec = FishingCatalog.Milestones[m];
                        break;
                    }
                }
                _pediaMilestoneBtn.interactable = false;
                _pediaMilestoneBtnBg.color = new Color(0.24f, 0.20f, 0.16f, 0.90f);
                _pediaMilestoneBtnText.text = nextSpec != null
                    ? GameLocalization.Tf(
                        "Milestone Progress: {0}/{1} Species (+{2}G & +{3} EXP)",
                        "รางวัลสะสมถัดไป: {0}/{1} สายพันธุ์ (+{2}G & +{3} EXP)",
                        disc, nextSpec.requiredSpecies, nextSpec.rewardGold, nextSpec.rewardExp)
                    : GameLocalization.T("★ Master Angler — All 20/20 Milestones Claimed!", "★ จ้าวแห่งการตกปลา — รับรางวัลครบทุกขั้น 20/20 แล้ว!");
            }
        }
    }

    // ------------------------------------------------------------------ UI Building

    private void BuildCanvasAndAllPanels()
    {
        _canvas = gameObject.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = UISortOrder.NpcModal;

        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = UITheme.ReferenceResolution;
        scaler.matchWidthOrHeight = 0.5f;

        gameObject.AddComponent<GraphicRaycaster>();

        BuildHudPill();
        BuildToast();
        BuildMinigameOverlays();
        BuildCatchCard();
        BuildNpcModal();
    }

    private void BuildHudPill()
    {
        // การ์ด Angler สไตล์ Obsidian + Gold Frame วางพ้นกล่อง Chat ด้านซ้ายล่าง (ขอบชิดพอดี ไม่ล้นกรอบ)
        _hudPillGo = MakePanel("FishingHudPill", transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(18f, 326f), new Vector2(406f, 124f), new Color(0.06f, 0.055f, 0.05f, 0.95f));
        Image bgImg = _hudPillGo.GetComponent<Image>();
        bgImg.sprite = UITheme.GetSlicedPanelSprite();
        bgImg.type = Image.Type.Sliced;

        AddBrassBorder(_hudPillGo.transform);
        AddOrnateCorners(_hudPillGo.transform, 14f, 6f);

        _pillTitleText = MakeText("Title", _hudPillGo.transform, new Vector2(16f, -11f), new Vector2(374f, 22f), 13, FontStyle.Bold, new Color(0.95f, 0.85f, 0.56f, 1f), TextAnchor.MiddleLeft);
        AnchorTopLeft(_pillTitleText.rectTransform, 16f, -11f, 374f, 22f);
        ApplyBestFit(_pillTitleText, 9, 13);

        _pillGearText = MakeText("Gear", _hudPillGo.transform, new Vector2(16f, -34f), new Vector2(374f, 22f), 14, FontStyle.Bold, new Color(0.96f, 0.93f, 0.86f, 1f), TextAnchor.MiddleLeft);
        AnchorTopLeft(_pillGearText.rectTransform, 16f, -34f, 374f, 22f);
        ApplyBestFit(_pillGearText, 9, 14);

        GameObject div = MakePanel("Divider", _hudPillGo.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -59f), new Vector2(374f, 2f), GrimoireTheme.BrassGoldDark);
        div.GetComponent<Image>().raycastTarget = false;

        _pillHintText = MakeText("Hint", _hudPillGo.transform, new Vector2(16f, -63f), new Vector2(374f, 20f), 11, FontStyle.Normal, new Color(0.84f, 0.78f, 0.66f, 1f), TextAnchor.MiddleLeft);
        AnchorTopLeft(_pillHintText.rectTransform, 16f, -63f, 374f, 20f);
        ApplyBestFit(_pillHintText, 8, 11);

        Button baitBtn = MakeButton("BaitCycleBtn", _hudPillGo.transform, new Vector2(16f, -88f), new Vector2(196f, 26f), GrimoireTheme.LeatherMid, "", 11, out _baitBtnText, () =>
        {
            FishingInventoryState.CycleEquippedBait();
            FishingController.LocalInstance?.NotifyBaitEquippedToast();
        });
        _baitBtnBg = baitBtn.GetComponent<Image>();
        StyleGoldSlotButton(baitBtn);
        AnchorTopLeft((RectTransform)baitBtn.transform, 16f, -88f, 196f, 26f);
        ApplyBestFit(_baitBtnText, 8, 11);

        Button pediaBtn = MakeButton("FishpediaBtn", _hudPillGo.transform, new Vector2(220f, -88f), new Vector2(82f, 26f), GrimoireTheme.LeatherMid, "0/20", 11, out _pediaBtnText, OpenFishpediaStandalone);
        StyleGoldSlotButton(pediaBtn);
        AnchorTopLeft((RectTransform)pediaBtn.transform, 220f, -88f, 82f, 26f);
        ApplyBestFit(_pediaBtnText, 8, 11);

        Button rodBtn = MakeButton("RodToggleBtn", _hudPillGo.transform, new Vector2(310f, -88f), new Vector2(80f, 26f), new Color(0.14f, 0.42f, 0.30f, 0.98f), "[K] Rod", 11, out Text rodBtnText, () =>
        {
            FishingController.LocalInstance?.ToggleFishingMode();
        });
        StyleGoldSlotButton(rodBtn);
        AnchorTopLeft((RectTransform)rodBtn.transform, 310f, -88f, 80f, 26f);
        ApplyBestFit(rodBtnText, 8, 11);

        _hudPillGo.SetActive(false);
    }

    private static void StyleGoldSlotButton(Button btn)
    {
        if (btn == null) return;
        Sprite sp = GrimoireTheme.GetSlotGoldSprite();
        Image img = btn.GetComponent<Image>();
        if (sp != null && img != null)
        {
            img.sprite = sp;
            img.type = Image.Type.Sliced;
        }
    }

    private static void AddOrnateCorners(Transform parent, float sz, float inset = 5f)
    {
        Sprite cornerSp = GrimoireTheme.GetCornerGoldSprite();
        if (cornerSp == null) return;
        // ใช้ pivot กลางรูป (0.5, 0.5) เพื่อ mirror localScale โดยไม่ให้กรอบสี่เหลี่ยมดีดออกนอกขอบหน้าต่าง!
        float half = sz * 0.5f;
        Vector2[] anchors = { new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(1f, 0f) };
        Vector2[] offsets =
        {
            new Vector2(inset + half, -(inset + half)),
            new Vector2(-(inset + half), -(inset + half)),
            new Vector2(inset + half, inset + half),
            new Vector2(-(inset + half), inset + half)
        };
        Vector3[] scales = { new Vector3(1f, 1f, 1f), new Vector3(-1f, 1f, 1f), new Vector3(1f, -1f, 1f), new Vector3(-1f, -1f, 1f) };

        for (int i = 0; i < 4; i++)
        {
            var cGo = new GameObject($"Corner_{i}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            cGo.transform.SetParent(parent, false);
            var rt = (RectTransform)cGo.transform;
            rt.anchorMin = rt.anchorMax = anchors[i];
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = offsets[i];
            rt.sizeDelta = new Vector2(sz, sz);
            rt.localEulerAngles = Vector3.zero;
            rt.localScale = scales[i];
            var im = cGo.GetComponent<Image>();
            im.sprite = cornerSp;
            im.color = GrimoireTheme.BrassGoldBright;
            im.raycastTarget = false;
        }
    }

    private static void AddBrassBorder(Transform parent)
    {
        GameObject borderGo = MakePanel("GoldBorder", parent, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, GrimoireTheme.BrassGold);
        Image borderImg = borderGo.GetComponent<Image>();
        borderImg.sprite = UITheme.GetDoubleGoldBorderSprite();
        borderImg.type = Image.Type.Sliced;
        borderImg.raycastTarget = false;
    }

    private static string ComputeCompassArrow(Vector3 fromPos, Vector3 toPos)
    {
        Camera cam = Camera.main;
        Vector3 fwd = cam != null ? cam.transform.forward : Vector3.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
        fwd.Normalize();
        Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);

        Vector3 dir = toPos - fromPos;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) return "•";
        dir.Normalize();

        float f = Vector3.Dot(fwd, dir);
        float r = Vector3.Dot(right, dir);
        if (f > 0.65f) return "↑";
        if (f < -0.65f) return "↓";
        if (r > 0.65f) return "→";
        if (r < -0.65f) return "←";
        if (f > 0f && r > 0f) return "↗";
        if (f > 0f && r < 0f) return "↖";
        if (f < 0f && r > 0f) return "↘";
        return "↙";
    }

    private void BuildToast()
    {
        _toastGo = MakePanel("FishingToast", transform, new Vector2(0.5f, 0.78f), new Vector2(0.5f, 0.78f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(560f, 48f), new Color(0.06f, 0.055f, 0.05f, 0.94f));
        _toastBg = _toastGo.GetComponent<Image>();
        _toastBg.sprite = UITheme.GetSlicedPanelSprite();
        _toastBg.type = Image.Type.Sliced;
        AddBrassBorder(_toastGo.transform);
        AddOrnateCorners(_toastGo.transform, 14f, 6f);
        _toastText = MakeText("ToastText", _toastGo.transform, Vector2.zero, new Vector2(520f, 36f), 16, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
        ApplyBestFit(_toastText, 11, 16);
        _toastGo.SetActive(false);
    }

    private void BuildMinigameOverlays()
    {
        // Cast Charge Bar
        _chargeGo = MakePanel("CastChargeBar", transform, new Vector2(0.5f, 0.38f), new Vector2(0.5f, 0.38f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(306f, 48f), new Color(0.06f, 0.055f, 0.05f, 0.94f));
        AddBrassBorder(_chargeGo.transform);
        AddOrnateCorners(_chargeGo.transform, 12f, 5f);
        Image trackBg = MakePanel("Track", _chargeGo.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 7f), new Vector2(274f, 12f), new Color(0.14f, 0.16f, 0.20f, 1f)).GetComponent<Image>();
        _chargeFill = MakeFillImage("Fill", trackBg.transform, new Color(0.24f, 0.88f, 0.96f, 1f));
        _chargeLabel = MakeText("Label", _chargeGo.transform, new Vector2(0f, 9f), new Vector2(276f, 22f), 13, FontStyle.Bold, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleCenter);
        ApplyBestFit(_chargeLabel, 9, 13);
        _chargeGo.SetActive(false);

        // Wait Banner (กว้างพอโชว์ชื่อเหยื่อที่กำลังใส่อยู่ชัดเจน)
        _waitGo = MakePanel("WaitBanner", transform, new Vector2(0.5f, 0.24f), new Vector2(0.5f, 0.24f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(490f, 42f), new Color(0.06f, 0.055f, 0.05f, 0.92f));
        AddBrassBorder(_waitGo.transform);
        _waitText = MakeText("WaitText", _waitGo.transform, Vector2.zero, new Vector2(462f, 32f), 14, FontStyle.Bold, new Color(0.95f, 0.88f, 0.66f, 1f), TextAnchor.MiddleCenter);
        ApplyBestFit(_waitText, 10, 14);
        _waitGo.SetActive(false);

        // Bite Alert
        _biteGo = MakePanel("BiteAlert", transform, new Vector2(0.5f, 0.62f), new Vector2(0.5f, 0.62f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(520f, 68f), new Color(0.18f, 0.07f, 0.04f, 0.96f));
        AddBrassBorder(_biteGo.transform);
        AddOrnateCorners(_biteGo.transform, 14f, 5f);
        Image biteTrack = MakePanel("BiteTimer", _biteGo.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 7f), new Vector2(476f, 8f), new Color(0.1f, 0.1f, 0.1f, 1f)).GetComponent<Image>();
        _biteFill = MakeFillImage("Fill", biteTrack.transform, new Color(1f, 0.82f, 0.22f, 1f));
        _biteText = MakeText("BiteText", _biteGo.transform, new Vector2(0f, 7f), new Vector2(484f, 36f), 18, FontStyle.Bold, new Color(1f, 0.92f, 0.44f, 1f), TextAnchor.MiddleCenter);
        ApplyBestFit(_biteText, 12, 18);
        _biteGo.SetActive(false);

        // Reeling Minigame Column (to the right of center so 3D fisherman & water fight remain visible!)
        _reelPanelGo = MakePanel("ReelingMinigame", transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(226f, 10f), new Vector2(198f, 424f), GrimoireTheme.LeatherDark);
        Image rFill = _reelPanelGo.GetComponent<Image>();
        rFill.sprite = GrimoireTheme.GetLeatherCoverSprite() != null ? GrimoireTheme.GetLeatherCoverSprite() : UITheme.GetSlicedPanelSprite();
        rFill.type = Image.Type.Sliced;

        AddBrassBorder(_reelPanelGo.transform);
        AddOrnateCorners(_reelPanelGo.transform, 14f, 6f);

        _reelFishTitleText = MakeText("RarityTag", _reelPanelGo.transform, new Vector2(0f, 186f), new Vector2(170f, 24f), 13, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
        ApplyBestFit(_reelFishTitleText, 9, 13);

        // Center Track
        GameObject trackGo = MakePanel("FishTrack", _reelPanelGo.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -8f), new Vector2(48f, 320f), new Color(0.04f, 0.09f, 0.14f, 0.96f));
        GameObject trackerObj = MakePanel("SweetSpot", trackGo.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(46f, 80f), new Color(0.24f, 0.88f, 0.52f, 0.72f));
        _trackerRect = (RectTransform)trackerObj.transform;
        _trackerImg = trackerObj.GetComponent<Image>();

        GameObject fishObj = MakePanel("FishMarker", trackGo.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(36f, 20f), new Color(1f, 0.92f, 0.42f, 1f));
        _fishMarkerRect = (RectTransform)fishObj.transform;
        _fishMarkerImg = fishObj.GetComponent<Image>();

        // Left Bar = Line Tension
        GameObject tensionTrack = MakePanel("TensionTrack", _reelPanelGo.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-52f, -8f), new Vector2(18f, 320f), new Color(0.12f, 0.12f, 0.15f, 1f));
        _tensionFill = MakeVerticalFillImage("TensionFill", tensionTrack.transform, new Color(0.24f, 0.82f, 0.98f, 1f));
        Text tLbl = MakeText("TLbl", _reelPanelGo.transform, new Vector2(-52f, -188f), new Vector2(64f, 18f), 10, FontStyle.Bold, UITheme.TextSecondary, TextAnchor.MiddleCenter);
        tLbl.text = "TENSION";
        ApplyBestFit(tLbl, 8, 10);

        // Right Bar = Catch Progress
        GameObject progTrack = MakePanel("ProgressTrack", _reelPanelGo.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(52f, -8f), new Vector2(18f, 320f), new Color(0.12f, 0.12f, 0.15f, 1f));
        _progressFill = MakeVerticalFillImage("ProgressFill", progTrack.transform, new Color(0.22f, 0.90f, 0.46f, 1f));
        Text pLbl = MakeText("PLbl", _reelPanelGo.transform, new Vector2(52f, -188f), new Vector2(64f, 18f), 10, FontStyle.Bold, UITheme.TextSecondary, TextAnchor.MiddleCenter);
        pLbl.text = "CATCH";
        ApplyBestFit(pLbl, 8, 10);

        // Surge QTE Banner
        _surgeBannerGo = MakePanel("SurgeBanner", _reelPanelGo.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0f), new Vector2(0f, 14f), new Vector2(360f, 44f), new Color(0.72f, 0.14f, 0.14f, 0.96f));
        AddBrassBorder(_surgeBannerGo.transform);
        _surgeBannerText = MakeText("SurgeText", _surgeBannerGo.transform, Vector2.zero, new Vector2(336f, 36f), 15, FontStyle.Bold, new Color(1f, 0.94f, 0.65f, 1f), TextAnchor.MiddleCenter);
        ApplyBestFit(_surgeBannerText, 11, 15);
        _surgeBannerGo.SetActive(false);

        _reelPanelGo.SetActive(false);
    }

    private void BuildCatchCard()
    {
        // ปกหนังด้านนอก + หน้ากระดาษภายใน เพื่อไม่ให้ขอบสี่เหลี่ยมล้นออกมานอกกระดาษขาด
        _catchCardGo = MakePanel("CatchResultCard", transform, new Vector2(0.5f, 0.25f), new Vector2(0.5f, 0.25f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(548f, 256f), Color.white);
        Image coverImg = _catchCardGo.GetComponent<Image>();
        Sprite leather = GrimoireTheme.GetLeatherCoverSprite();
        if (leather != null) { coverImg.sprite = leather; coverImg.type = Image.Type.Sliced; }
        else { coverImg.color = GrimoireTheme.LeatherDark; }

        GameObject pageGo = MakePanel("ParchmentCard", _catchCardGo.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(514f, 224f), Color.white);
        Image bg = pageGo.GetComponent<Image>();
        Sprite page = GrimoireTheme.GetParchmentPageSprite();
        if (page != null) { bg.sprite = page; bg.type = Image.Type.Sliced; }
        else { bg.color = GrimoireTheme.ParchmentLight; }

        GameObject ribbon = MakePanel("RarityRibbon", pageGo.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -14f), new Vector2(268f, 28f), GrimoireTheme.BrassGoldDark);
        _catchRibbonBg = ribbon.GetComponent<Image>();
        _catchRarityText = MakeText("Rar", ribbon.transform, Vector2.zero, new Vector2(248f, 24f), 13, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
        ApplyBestFit(_catchRarityText, 9, 13);

        _catchNameText = MakeText("Name", pageGo.transform, new Vector2(0f, 40f), new Vector2(476f, 34f), 22, FontStyle.Bold, GrimoireTheme.InkPrimary, TextAnchor.MiddleCenter);
        ApplyBestFit(_catchNameText, 14, 22);

        _catchStatsText = MakeText("Stats", pageGo.transform, new Vector2(0f, 6f), new Vector2(476f, 26f), 15, FontStyle.Normal, GrimoireTheme.InkSecondary, TextAnchor.MiddleCenter);
        ApplyBestFit(_catchStatsText, 10, 15);

        _catchBadgesText = MakeText("Badges", pageGo.transform, new Vector2(0f, -22f), new Vector2(476f, 24f), 13, FontStyle.Bold, GrimoireTheme.InkEmerald, TextAnchor.MiddleCenter);
        ApplyBestFit(_catchBadgesText, 9, 13);

        _catchDescText = MakeText("Desc", pageGo.transform, new Vector2(0f, -50f), new Vector2(468f, 34f), 12, FontStyle.Italic, GrimoireTheme.InkMuted, TextAnchor.MiddleCenter);
        ApplyBestFit(_catchDescText, 9, 12);

        Button keepBtn = MakeButton("KeepFishingBtn", pageGo.transform, new Vector2(0f, -86f), new Vector2(252f, 34f), GrimoireTheme.InkEmerald, GameLocalization.T("Keep Fishing [Click / Enter]", "ตกต่อ [คลิก / Enter]"), 14, out Text keepTxt, () =>
        {
            FishingController.LocalInstance?.DismissCatchPopup();
        });
        StyleGoldSlotButton(keepBtn);
        ApplyBestFit(keepTxt, 10, 14);

        _catchCardGo.SetActive(false);
    }

    private void BuildNpcModal()
    {
        // ปกหนังสมุด Grimoire ชั้นนอก (988 x 668 — ตัวสไปรต์ Grimoire_LeatherCover มีมุมทองวาดไว้ในตัวอยู่แล้ว)
        _npcModalGo = MakePanel("AnglerNpcModal", transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(988f, 668f), Color.white);
        Image coverImg = _npcModalGo.GetComponent<Image>();
        Sprite leather = GrimoireTheme.GetLeatherCoverSprite();
        if (leather != null) { coverImg.sprite = leather; coverImg.type = Image.Type.Sliced; }
        else { coverImg.color = GrimoireTheme.LeatherDark; }

        GameObject pageGo = MakePanel("ParchmentBook", _npcModalGo.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(944f, 624f), Color.white);
        Image bg = pageGo.GetComponent<Image>();
        Sprite page = GrimoireTheme.GetParchmentPageSprite();
        if (page != null) { bg.sprite = page; bg.type = Image.Type.Sliced; }
        else { bg.color = GrimoireTheme.ParchmentLight; }

        // Header ที่สอดอยู่ภายในขอบสมุดด้านบนอย่างสวยงาม
        GameObject header = MakePanel("Header", pageGo.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -20f), new Vector2(888f, 54f), GrimoireTheme.LeatherDark);
        AddBrassBorder(header.transform);
        _modalTitleText = MakeText("Title", header.transform, new Vector2(-232f, 0f), new Vector2(394f, 38f), 17, FontStyle.Bold, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleLeft);
        _modalTitleText.text = GameLocalization.T("OLD MARINER KAI — ANGLER'S WHARF", "ลุงไค ชาวประมง — ท่าเรือ & สมุดสะสมปลา");
        ApplyBestFit(_modalTitleText, 11, 17);

        _modalGoldText = MakeText("Gold", header.transform, new Vector2(44f, 10f), new Vector2(146f, 22f), 15, FontStyle.Bold, Color.white, TextAnchor.MiddleRight);
        ApplyBestFit(_modalGoldText, 10, 15);
        _modalBagCountText = MakeText("Bag", header.transform, new Vector2(44f, -12f), new Vector2(146f, 18f), 12, FontStyle.Normal, UITheme.TextSecondary, TextAnchor.MiddleRight);
        ApplyBestFit(_modalBagCountText, 9, 12);
        _modalPediaCountText = MakeText("Pedia", header.transform, new Vector2(198f, 10f), new Vector2(140f, 22f), 13, FontStyle.Bold, new Color(0.45f, 0.94f, 0.85f, 1f), TextAnchor.MiddleRight);
        ApplyBestFit(_modalPediaCountText, 9, 13);
        _modalEnvText = MakeText("Env", header.transform, new Vector2(198f, -12f), new Vector2(140f, 18f), 11, FontStyle.Normal, UITheme.TextSecondary, TextAnchor.MiddleRight);
        ApplyBestFit(_modalEnvText, 8, 11);

        Button timeBtn = MakeButton("TimeBtn", header.transform, new Vector2(346f, 0f), new Vector2(72f, 28f), GrimoireTheme.LeatherMid, "Time", 12, out Text timeTxt, () =>
        {
            FishingEnvironment.EnsureExists()?.CycleTimeForPreview();
            _forceModalRefresh = true;
        });
        StyleGoldSlotButton(timeBtn);
        ApplyBestFit(timeTxt, 9, 12);

        Button closeBtn = MakeButton("CloseBtn", header.transform, new Vector2(414f, 0f), new Vector2(32f, 32f), new Color(0.65f, 0.16f, 0.16f, 1f), "X", 15, out _, CloseNpcModal);
        StyleGoldSlotButton(closeBtn);

        // 4 Clear Category Tabs (Bag & Bounty | Rods & Reels | Bait Shop | Fishpedia 20)
        string[] tabLabels =
        {
            GameLocalization.T("Fish Bag & Bounty", "กระเป๋าปลา & ใบสั่ง"),
            GameLocalization.T("Rods & Reels", "ร้านเบ็ด & รอก"),
            GameLocalization.T("Bait Shop", "ร้านเหยื่อตกปลา"),
            GameLocalization.T("Fishpedia (20)", "สมุดปลา (20)")
        };
        for (int i = 0; i < 4; i++)
        {
            int idx = i;
            Button tb = MakeButton($"Tab_{i}", pageGo.transform, new Vector2(-333f + i * 222f, 206f), new Vector2(212f, 34f), GrimoireTheme.LeatherMid, tabLabels[i], 13, out Text tbTxt, () =>
            {
                _activeTab = (NpcTab)idx;
                _forceModalRefresh = true;
                RefreshModalContents();
            });
            StyleGoldSlotButton(tb);
            ApplyBestFit(tbTxt, 9, 13);
            _tabButtons[i] = tb;
            _tabImages[i] = tb.GetComponent<Image>();
            _tabTexts[i] = tbTxt;
        }

        // Scrollable Content Area (Sell & Shop)
        _scrollAreaGo = MakePanel("ScrollArea", pageGo.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -48f), new Vector2(886f, 462f), new Color(0.84f, 0.75f, 0.58f, 0.55f));
        ScrollRect sr = _scrollAreaGo.AddComponent<ScrollRect>();
        sr.horizontal = false;
        sr.scrollSensitivity = 38f;

        GameObject viewport = MakePanel("Viewport", _scrollAreaGo.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0f, 0f, 0f, 0.01f));
        ((RectTransform)viewport.transform).anchorMin = Vector2.zero;
        ((RectTransform)viewport.transform).anchorMax = Vector2.one;
        ((RectTransform)viewport.transform).sizeDelta = Vector2.zero;
        viewport.AddComponent<RectMask2D>();
        sr.viewport = (RectTransform)viewport.transform;

        GameObject content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        content.transform.SetParent(viewport.transform, false);
        _contentRoot = (RectTransform)content.transform;
        _contentRoot.anchorMin = new Vector2(0f, 1f);
        _contentRoot.anchorMax = new Vector2(1f, 1f);
        _contentRoot.pivot = new Vector2(0.5f, 1f);
        _contentRoot.sizeDelta = new Vector2(0f, 0f);

        VerticalLayoutGroup vlg = content.GetComponent<VerticalLayoutGroup>();
        vlg.spacing = 8f;
        vlg.padding = new RectOffset(10, 10, 10, 14);
        vlg.childControlWidth = true;
        vlg.childControlHeight = false;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        ContentSizeFitter csf = content.GetComponent<ContentSizeFitter>();
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        sr.content = _contentRoot;

        // สมุดสะสมปลาแบบ 2 หน้า (ซ้าย: ตารางโมเดล 3D ทั้ง 20 ชนิด / ขวา: พรีวิวปลาหมุน 3D + สถิติ + เงาดำสำหรับปลาที่ยังไม่เคยตกได้)
        BuildFishpediaBookLayout(pageGo.transform);

        _npcModalGo.SetActive(false);
    }

    private void BuildFishpediaBookLayout(Transform parent)
    {
        _fishpediaRootGo = new GameObject("FishpediaTwoPageRoot", typeof(RectTransform));
        _fishpediaRootGo.transform.SetParent(parent, false);
        var rootRt = (RectTransform)_fishpediaRootGo.transform;
        rootRt.anchorMin = rootRt.anchorMax = rootRt.pivot = new Vector2(0.5f, 0.5f);
        rootRt.anchoredPosition = new Vector2(0f, -48f);
        rootRt.sizeDelta = new Vector2(886f, 462f);

        // หน้าซ้าย: ตารางสะสม 20 ช่อง (4 x 5) เผื่อขอบสมุดชัดเจนไม่ชนสันหนังสือ
        GameObject leftPane = MakePanel("LeftGridPane", _fishpediaRootGo.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-224f, 0f), new Vector2(430f, 462f), new Color(0.84f, 0.74f, 0.56f, 0.65f));
        AddBrassBorder(leftPane.transform);

        _pediaGridTitleText = MakeText("GridTitle", leftPane.transform, new Vector2(0f, 212f), new Vector2(408f, 22f), 12, FontStyle.Bold, GrimoireTheme.InkPrimary, TextAnchor.MiddleCenter);
        _pediaGridTitleText.text = GameLocalization.T("SPECIES LOGBOOK — BLACK SILHOUETTE = NOT CAUGHT YET", "สารานุกรมปลา 20 สายพันธุ์ (เงาดำ = ยังไม่เคยตกได้)");
        ApplyBestFit(_pediaGridTitleText, 9, 12);

        const int cols = 4;
        const float cellW = 96f;
        const float cellH = 78f;
        const float startX = -153f;
        const float startY = 152f;

        for (int i = 0; i < 20 && i < FishingCatalog.AllFish.Length; i++)
        {
            int idxCopy = i;
            int col = i % cols;
            int row = i / cols;
            float cx = startX + col * (cellW + 6f);
            float cy = startY - row * (cellH + 6f);

            GameObject card = MakePanel($"FishCard_{i}", leftPane.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(cx, cy), new Vector2(cellW, cellH), new Color(0.14f, 0.11f, 0.09f, 0.88f));
            _pediaSlotBorders[i] = card.GetComponent<Image>();

            GameObject inner = MakePanel("Inner", card.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-4f, -4f), new Color(0.18f, 0.15f, 0.12f, 0.94f));
            inner.GetComponent<Image>().raycastTarget = false;

            GameObject thumbGo = new GameObject("Thumb3D", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            thumbGo.transform.SetParent(inner.transform, false);
            var trt = (RectTransform)thumbGo.transform;
            trt.anchorMin = trt.anchorMax = trt.pivot = new Vector2(0.5f, 0.5f);
            trt.anchoredPosition = new Vector2(0f, 10f);
            trt.sizeDelta = new Vector2(82f, 46f);
            _pediaSlotThumbs[i] = thumbGo.GetComponent<RawImage>();
            _pediaSlotThumbs[i].raycastTarget = false;

            _pediaSlotNames[i] = MakeText("Lbl", inner.transform, new Vector2(0f, -24f), new Vector2(88f, 22f), 10, FontStyle.Bold, GrimoireTheme.ParchmentLight, TextAnchor.MiddleCenter);
            _pediaSlotNames[i].lineSpacing = 0.85f;
            ApplyBestFit(_pediaSlotNames[i], 6, 10);

            Button btn = card.AddComponent<Button>();
            btn.onClick.AddListener(() =>
            {
                _selectedFishIndex = idxCopy;
                GameAudioManager.Play(GameSfxCue.UiClick);
                RefreshFishpediaBook();
            });
        }

        // หน้าขวา: พรีวิว 3D หมุนสด + ประวัติและสถิติ
        GameObject rightPane = MakePanel("RightDetailPane", _fishpediaRootGo.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(220f, 0f), new Vector2(438f, 462f), new Color(0.88f, 0.79f, 0.62f, 0.85f));
        AddBrassBorder(rightPane.transform);

        GameObject stageBg = MakePanel("Stage3DBox", rightPane.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -12f), new Vector2(406f, 194f), new Color(0.06f, 0.09f, 0.13f, 0.96f));
        AddBrassBorder(stageBg.transform);

        GameObject liveGo = new GameObject("LiveFish3D", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
        liveGo.transform.SetParent(stageBg.transform, false);
        var lrt = (RectTransform)liveGo.transform;
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.sizeDelta = new Vector2(-10f, -10f);
        _pediaLiveView = liveGo.GetComponent<RawImage>();
        _pediaLiveView.raycastTarget = false;

        GameObject ribbon = MakePanel("DetailRibbon", rightPane.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 4f), new Vector2(214f, 24f), GrimoireTheme.LeatherDark);
        _pediaDetailRibbonBg = ribbon.GetComponent<Image>();
        _pediaDetailRarityText = MakeText("Rar", ribbon.transform, Vector2.zero, new Vector2(194f, 20f), 11, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
        ApplyBestFit(_pediaDetailRarityText, 8, 11);

        _pediaDetailNameText = MakeText("SpeciesName", rightPane.transform, new Vector2(0f, -26f), new Vector2(410f, 30f), 18, FontStyle.Bold, GrimoireTheme.InkPrimary, TextAnchor.MiddleCenter);
        ApplyBestFit(_pediaDetailNameText, 12, 18);
        _pediaDetailStatsText = MakeText("SpeciesStats", rightPane.transform, new Vector2(0f, -68f), new Vector2(410f, 44f), 13, FontStyle.Normal, GrimoireTheme.InkSecondary, TextAnchor.MiddleCenter);
        ApplyBestFit(_pediaDetailStatsText, 9, 13);
        _pediaDetailHintText = MakeText("SpeciesHint", rightPane.transform, new Vector2(0f, -110f), new Vector2(410f, 22f), 12, FontStyle.Bold, GrimoireTheme.InkEmerald, TextAnchor.MiddleCenter);
        ApplyBestFit(_pediaDetailHintText, 9, 12);
        _pediaDetailDescText = MakeText("SpeciesDesc", rightPane.transform, new Vector2(0f, -150f), new Vector2(398f, 48f), 12, FontStyle.Italic, GrimoireTheme.InkMuted, TextAnchor.UpperCenter);
        ApplyBestFit(_pediaDetailDescText, 9, 12);

        _pediaMilestoneBtn = MakeButton("MilestoneBtn", rightPane.transform, new Vector2(0f, -200f), new Vector2(398f, 30f), new Color(0.24f, 0.20f, 0.16f, 0.90f), "", 11, out _pediaMilestoneBtnText, () =>
        {
            int idx = FishingInventoryState.GetNextClaimableMilestoneIndex();
            if (idx >= 0 && FishingInventoryState.TryClaimFishpediaMilestone(idx, out _))
            {
                GameAudioManager.Play(GameSfxCue.ShopBuy);
                _forceModalRefresh = true;
                RefreshFishpediaBook();
            }
        });
        StyleGoldSlotButton(_pediaMilestoneBtn);
        ApplyBestFit(_pediaMilestoneBtnText, 8, 11);
        _pediaMilestoneBtnBg = _pediaMilestoneBtn.GetComponent<Image>();

        _fishpediaRootGo.SetActive(false);
    }

    // ------------------------------------------------------------------ Dynamic Row Builders

    private void AddSectionHeader(string title, string subtitle)
    {
        float h = string.IsNullOrEmpty(subtitle) ? 32f : 52f;
        GameObject row = new GameObject("SectionHeader", typeof(RectTransform), typeof(LayoutElement));
        row.transform.SetParent(_contentRoot, false);
        row.GetComponent<LayoutElement>().preferredHeight = h;

        Text t = MakeText("Title", row.transform, Vector2.zero, new Vector2(838f, 24f), 14, FontStyle.Bold, GrimoireTheme.InkPrimary, TextAnchor.MiddleLeft);
        AnchorTopLeft(t.rectTransform, 6f, -4f, 838f, 24f);
        ApplyBestFit(t, 10, 14);
        t.text = title;

        if (!string.IsNullOrEmpty(subtitle))
        {
            Text sub = MakeText("Sub", row.transform, Vector2.zero, new Vector2(838f, 22f), 12, FontStyle.Normal, GrimoireTheme.InkSecondary, TextAnchor.MiddleLeft);
            AnchorTopLeft(sub.rectTransform, 6f, -26f, 838f, 22f);
            ApplyBestFit(sub, 9, 12);
            sub.text = subtitle;
        }

        _dynamicRows.Add(row);
    }

    private void AddActionBanner(string text, string buttonLabel, Color btnColor, Action onClick)
    {
        GameObject row = new GameObject("ActionBanner", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        row.transform.SetParent(_contentRoot, false);
        row.GetComponent<LayoutElement>().preferredHeight = 56f;
        row.GetComponent<Image>().color = GrimoireTheme.ParchmentMid;

        Text t = MakeText("Text", row.transform, Vector2.zero, new Vector2(612f, 36f), 15, FontStyle.Bold, GrimoireTheme.InkPrimary, TextAnchor.MiddleLeft);
        AnchorTopLeft(t.rectTransform, 14f, -10f, 612f, 36f);
        ApplyBestFit(t, 10, 15);
        t.text = text;

        Button btn = MakeButton("Btn", row.transform, Vector2.zero, new Vector2(204f, 36f), btnColor, buttonLabel, 14, out Text btnTxt, onClick);
        StyleGoldSlotButton(btn);
        AnchorTopLeft((RectTransform)btn.transform, 642f, -10f, 204f, 36f);
        ApplyBestFit(btnTxt, 10, 14);

        _dynamicRows.Add(row);
    }

    private void AddRowCard(string title, Color titleColor, string subtitle, string btnText, Color btnColor, bool interactable, Action onClick)
    {
        GameObject row = new GameObject("RowCard", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        row.transform.SetParent(_contentRoot, false);
        row.GetComponent<LayoutElement>().preferredHeight = 60f;
        row.GetComponent<Image>().color = GrimoireTheme.ParchmentInset;

        Text t = MakeText("Title", row.transform, Vector2.zero, new Vector2(650f, 26f), 15, FontStyle.Bold, titleColor, TextAnchor.MiddleLeft);
        AnchorTopLeft(t.rectTransform, 14f, -6f, 650f, 26f);
        ApplyBestFit(t, 11, 15);
        t.text = title;

        Text sub = MakeText("Sub", row.transform, Vector2.zero, new Vector2(650f, 22f), 12, FontStyle.Normal, GrimoireTheme.InkSecondary, TextAnchor.MiddleLeft);
        AnchorTopLeft(sub.rectTransform, 14f, -32f, 650f, 22f);
        ApplyBestFit(sub, 9, 12);
        sub.text = subtitle;

        Button btn = MakeButton("Btn", row.transform, Vector2.zero, new Vector2(164f, 36f), btnColor, btnText, 13, out Text btnLabel, onClick);
        StyleGoldSlotButton(btn);
        btn.interactable = interactable;
        AnchorTopLeft((RectTransform)btn.transform, 682f, -12f, 164f, 36f);
        ApplyBestFit(btnLabel, 9, 13);

        _dynamicRows.Add(row);
    }

    private void AddDoubleActionRowCard(string title, Color titleColor, string subtitle, string btn1Text, bool btn1Interactable, Action onBtn1, string btn2Text, bool btn2Interactable, Action onBtn2)
    {
        GameObject row = new GameObject("DoubleRowCard", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        row.transform.SetParent(_contentRoot, false);
        row.GetComponent<LayoutElement>().preferredHeight = 60f;
        row.GetComponent<Image>().color = GrimoireTheme.ParchmentInset;

        Text t = MakeText("Title", row.transform, Vector2.zero, new Vector2(540f, 26f), 15, FontStyle.Bold, titleColor, TextAnchor.MiddleLeft);
        AnchorTopLeft(t.rectTransform, 14f, -6f, 540f, 26f);
        ApplyBestFit(t, 11, 15);
        t.text = title;

        Text sub = MakeText("Sub", row.transform, Vector2.zero, new Vector2(540f, 22f), 12, FontStyle.Normal, GrimoireTheme.InkSecondary, TextAnchor.MiddleLeft);
        AnchorTopLeft(sub.rectTransform, 14f, -32f, 540f, 22f);
        ApplyBestFit(sub, 9, 12);
        sub.text = subtitle;

        Button b1 = MakeButton("Btn1", row.transform, Vector2.zero, new Vector2(106f, 34f), new Color(0.18f, 0.42f, 0.48f, 1f), btn1Text, 12, out Text b1Txt, onBtn1);
        StyleGoldSlotButton(b1);
        b1.interactable = btn1Interactable;
        AnchorTopLeft((RectTransform)b1.transform, 570f, -13f, 106f, 34f);
        ApplyBestFit(b1Txt, 8, 12);

        Button b2 = MakeButton("Btn2", row.transform, Vector2.zero, new Vector2(160f, 34f), new Color(0.68f, 0.50f, 0.16f, 1f), btn2Text, 12, out Text b2Txt, onBtn2);
        StyleGoldSlotButton(b2);
        b2.interactable = btn2Interactable;
        AnchorTopLeft((RectTransform)b2.transform, 686f, -13f, 160f, 34f);
        ApplyBestFit(b2Txt, 8, 12);

        _dynamicRows.Add(row);
    }

    private static void ApplyBestFit(Text t, int minSize, int maxSize)
    {
        if (t == null) return;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = minSize;
        t.resizeTextMaxSize = maxSize;
    }

    // ------------------------------------------------------------------ Widget Primitives

    private static GameObject MakePanel(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rt = (RectTransform)go.transform;
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        go.GetComponent<Image>().color = color;
        return go;
    }

    private Text MakeText(string name, Transform parent, Vector2 pos, Vector2 size, int fontSize, FontStyle style, Color color, TextAnchor align)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        RectTransform rt = (RectTransform)go.transform;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        Text t = go.GetComponent<Text>();
        t.font = _font;
        t.fontSize = fontSize;
        t.fontStyle = style;
        t.color = color;
        t.alignment = align;
        t.supportRichText = true;
        t.raycastTarget = false;
        return t;
    }

    private Button MakeButton(string name, Transform parent, Vector2 pos, Vector2 size, Color bgColor, string label, int fontSize, out Text labelText, Action onClick)
    {
        GameObject go = MakePanel(name, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size, bgColor);
        Button btn = go.AddComponent<Button>();
        if (onClick != null) btn.onClick.AddListener(() => onClick());
        labelText = MakeText("Label", go.transform, Vector2.zero, size - new Vector2(8f, 4f), fontSize, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
        labelText.text = label;
        return btn;
    }

    private static Image MakeFillImage(string name, Transform parent, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.sizeDelta = Vector2.zero;
        Image img = go.GetComponent<Image>();
        img.color = color;
        img.type = Image.Type.Filled;
        img.fillMethod = Image.FillMethod.Horizontal;
        img.fillAmount = 1f;
        img.raycastTarget = false;
        return img;
    }

    private static Image MakeVerticalFillImage(string name, Transform parent, Color color)
    {
        Image img = MakeFillImage(name, parent, color);
        img.fillMethod = Image.FillMethod.Vertical;
        img.fillOrigin = 0;
        return img;
    }

    private static void AnchorTopLeft(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(w, h);
    }
}
