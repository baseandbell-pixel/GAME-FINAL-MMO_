using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// หน้าต่าง Fast Travel ของระบบหินเทเลพอร์ต (Where Winds Meet–style)
/// ผูกกับ Editable uGUI Canvas Prefab (UI_WaystoneFastTravel) เพื่อให้ปรับหน้าตาใน Unity Editor ได้ทันที
/// </summary>
[DisallowMultipleComponent]
public sealed class WaystoneFastTravelUI : MonoBehaviour
{
    public static WaystoneFastTravelUI Instance { get; private set; }

    [Header("Editable Unity Canvas References")]
    [SerializeField] private GameObject panelRoot;
    [SerializeField] private TMP_Text headerTitleText;
    [SerializeField] private TMP_Text subtitleText;
    [SerializeField] private Transform rowContainer;
    [SerializeField] private GameObject rowTemplate;
    [SerializeField] private Button closeButton;

    public bool IsOpen { get; private set; }

    private struct WarpRowBinding
    {
        public Button Button;
        public TMP_Text Label;
        public bool IsUnlocked;
        public bool IsHere;
    }

    private TeleportWaystone _sourceWaystone;
    private readonly List<GameObject> _spawnedRows = new List<GameObject>();
    private readonly List<WarpRowBinding> _rowBindings = new List<WarpRowBinding>();
    private ScrollRect _listScrollRect;
    private int _lastCooldownTenths = -1;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        ApplyGrimoireTheme();

        if (closeButton != null) closeButton.onClick.AddListener(Close);
        if (rowTemplate != null) rowTemplate.SetActive(false);
        if (rowContainer != null)
            _listScrollRect = GrimoireScrollHelper.WrapVerticalScroll(rowContainer);
        if (panelRoot != null) panelRoot.SetActive(false);
    }

    private void ApplyGrimoireTheme()
    {
        if (panelRoot != null)
        {
            var bg = panelRoot.GetComponent<Image>();
            Sprite leather = GrimoireTheme.GetLeatherCoverSprite();
            if (bg != null && leather != null)
                GrimoireTheme.ApplySliced(bg, leather, Color.white);

            var headerBar = panelRoot.transform.Find("HeaderBar")?.GetComponent<Image>();
            if (headerBar != null)
                headerBar.color = new Color(0.16f, 0.11f, 0.07f, 0.95f);
        }

        if (headerTitleText != null) headerTitleText.color = GrimoireTheme.BrassGoldBright;
        if (subtitleText != null) subtitleText.color = GrimoireTheme.ParchmentMid;

        if (closeButton != null)
        {
            var img = closeButton.GetComponent<Image>();
            if (img != null) GrimoireTheme.ApplySpriteSwapWoodButton(closeButton, img);
            var lbl = closeButton.GetComponentInChildren<TMP_Text>();
            if (lbl != null) lbl.color = GrimoireTheme.WaxSealText;
        }
    }

    private void OnDisable()
    {
        if (IsOpen) Close();
    }

    private void OnDestroy()
    {
        if (IsOpen) GameplayInput.PopBlocker("WaystoneFastTravelUI");
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (!IsOpen) return;

        var local = PlayerCombat.Local;
        if (local == null || !local.IsSpawned || local.IsDead)
        {
            Close();
            return;
        }

        var kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame && !GrimoireConfirmModalUI.IsAnyOpen && !GameplayInput.WasEscapeConsumedThisFrame)
        {
            GameplayInput.MarkEscapeConsumed();
            Close();
            return;
        }

        RefreshCooldownButtonsIfNeeded(force: false);
    }

    private void RefreshCooldownButtonsIfNeeded(bool force)
    {
        float remain = TeleportWaystone.FastTravelCooldownRemaining;
        bool inFlight = PlayerCapsule.Local != null && PlayerCapsule.Local.IsTeleportInFlight;
        int tenths = inFlight ? Mathf.Max(1, Mathf.CeilToInt(remain * 10f)) : Mathf.CeilToInt(remain * 10f);
        if (!force && tenths == _lastCooldownTenths) return;
        _lastCooldownTenths = tenths;

        bool cooling = tenths > 0;
        int sec = Mathf.Max(1, Mathf.CeilToInt(tenths * 0.1f));
        string waitText = GameLocalization.Tf("WAIT {0}s", "รอ {0} วิ", sec);
        string warpText = GameLocalization.T("WARP", "วาร์ป");
        string hereText = GameLocalization.T("HERE", "อยู่ที่นี่");
        string lockedText = GameLocalization.T("LOCKED", "ล็อก");

        for (int i = 0; i < _rowBindings.Count; i++)
        {
            var b = _rowBindings[i];
            if (b.Button == null) continue;
            bool canWarp = b.IsUnlocked && !b.IsHere && !cooling;
            b.Button.interactable = canWarp;
            if (b.Label != null)
            {
                b.Label.text = b.IsHere
                    ? hereText
                    : (!b.IsUnlocked ? lockedText : (cooling ? waitText : warpText));
                b.Label.color = canWarp ? GrimoireTheme.BrassGoldBright : new Color(0.76f, 0.72f, 0.66f, 0.85f);
            }
        }
    }

    public static void OpenFromWaystone(TeleportWaystone source)
    {
        if (Instance == null)
        {
            Debug.LogWarning("[WaystoneFastTravelUI] UI_WaystoneFastTravel panel not found in scene Canvas.");
            return;
        }
        Instance.Open(source);
    }

    public void Open(TeleportWaystone source)
    {
        if (IsOpen)
        {
            _sourceWaystone = source;
            RebuildList();
            return;
        }
        if (GameplayInput.IsBlocked) return;

        _sourceWaystone = source;
        IsOpen = true;
        GameplayInput.PushBlocker("WaystoneFastTravelUI");
        GameAudioManager.Play(GameSfxCue.UiOpen);
        if (panelRoot != null)
        {
            panelRoot.SetActive(true);
            UIModalAnimator.PlayOpen(panelRoot);
        }
        RebuildList();
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        _sourceWaystone = null;
        if (panelRoot != null) panelRoot.SetActive(false);
        GameplayInput.PopBlocker("WaystoneFastTravelUI");
        GameAudioManager.Play(GameSfxCue.UiClose);
    }

    private void RebuildList()
    {
        for (int i = 0; i < _spawnedRows.Count; i++)
        {
            if (_spawnedRows[i] != null) Destroy(_spawnedRows[i]);
        }
        _spawnedRows.Clear();
        _rowBindings.Clear();
        _lastCooldownTenths = -1;

        if (headerTitleText != null)
        {
            GameLocalization.EnsureTmpThaiSupport(headerTitleText);
            headerTitleText.text = _sourceWaystone != null
                ? GameLocalization.Tf("FAST TRAVEL  •  {0}", "แท่นวาร์ป  •  {0}", _sourceWaystone.DisplayName)
                : GameLocalization.T("FAST TRAVEL WAYSTONES", "จุดเทเลพอร์ตทั้งหมด");
        }

        int total = TeleportWaystone.All.Count;
        int unlocked = 0;
        for (int i = 0; i < total; i++)
            if (TeleportWaystone.All[i] != null && TeleportWaystone.All[i].IsUnlocked) unlocked++;

        if (subtitleText != null)
        {
            GameLocalization.EnsureTmpThaiSupport(subtitleText);
            subtitleText.text = GameLocalization.Tf(
                "Attuned Waystones: {0} / {1}   •   Tip: You can also click unlocked shrines on [M] World Map",
                "จุดวาร์ปที่ปลดล็อกแล้ว: {0} / {1}   •   สามารถคลิกจุดวาร์ปบนแผนที่ [M] ได้เช่นกัน",
                unlocked, total);
        }

        if (closeButton != null)
        {
            var closeLbl = closeButton.GetComponentInChildren<TMP_Text>();
            if (closeLbl != null)
            {
                GameLocalization.EnsureTmpThaiSupport(closeLbl);
                closeLbl.text = GameLocalization.T("Close [Esc]", "ปิด [Esc]");
            }
        }

        if (rowContainer == null || rowTemplate == null) return;

        var sorted = new List<TeleportWaystone>(TeleportWaystone.All);
        sorted.Sort((a, b) =>
        {
            if (a == null || b == null) return 0;
            int uCmp = b.IsUnlocked.CompareTo(a.IsUnlocked);
            if (uCmp != 0) return uCmp;
            return string.Compare(a.DisplayName, b.DisplayName, System.StringComparison.OrdinalIgnoreCase);
        });

        Vector3 playerPos = PlayerCombat.Local != null ? PlayerCombat.Local.transform.position : Vector3.zero;

        Sprite plaque = GrimoireTheme.GetTooltipDarkSprite();
        for (int i = 0; i < sorted.Count; i++)
        {
            TeleportWaystone ws = sorted[i];
            if (ws == null || !ws.isActiveAndEnabled) continue;

            GameObject row = Instantiate(rowTemplate, rowContainer);
            row.name = $"WaystoneRow_{ws.WaystoneId}";
            row.SetActive(true);
            var rowRt = row.GetComponent<RectTransform>();
            var rowLe = row.GetComponent<LayoutElement>();
            if (rowLe == null) rowLe = row.AddComponent<LayoutElement>();
            if (rowLe.preferredHeight <= 1f)
                rowLe.preferredHeight = (rowRt != null && rowRt.sizeDelta.y > 10f) ? rowRt.sizeDelta.y : 68f;
            _spawnedRows.Add(row);

            var rowBg = row.GetComponent<Image>();
            if (rowBg != null && plaque != null)
                GrimoireTheme.ApplySliced(rowBg, plaque, new Color(0.95f, 0.90f, 0.84f, 0.95f));

            bool isUnlocked = ws.IsUnlocked;
            bool isHere = _sourceWaystone == ws;
            float dist = Vector3.Distance(new Vector3(playerPos.x, 0f, playerPos.z), new Vector3(ws.transform.position.x, 0f, ws.transform.position.z));

            var titleTmp = row.transform.Find("TitleText")?.GetComponent<TMP_Text>();
            var subTmp = row.transform.Find("SubtitleText")?.GetComponent<TMP_Text>();
            var btn = row.transform.Find("WarpButton")?.GetComponent<Button>();
            var btnTmp = btn != null ? btn.GetComponentInChildren<TMP_Text>() : null;

            if (titleTmp != null)
            {
                GameLocalization.EnsureTmpThaiSupport(titleTmp);
                titleTmp.text = isUnlocked
                    ? $"•  {ws.DisplayName}"
                    : GameLocalization.Tf("-  {0}  (Locked)", "-  {0}  (ยังไม่ปลดล็อก)", ws.DisplayName);
                titleTmp.color = isUnlocked ? GrimoireTheme.BrassGoldBright : new Color(0.68f, 0.64f, 0.58f);
            }
            if (subTmp != null)
            {
                GameLocalization.EnsureTmpThaiSupport(subTmp);
                subTmp.text = GameLocalization.Tf("{0}  •  {1:0}m away", "{0}  •  ห่าง {1:0} ม.", ws.RegionSubtitle, dist);
                subTmp.color = GrimoireTheme.ParchmentMid;
            }
            if (btn != null)
            {
                var btnImg = btn.GetComponent<Image>();
                if (btnImg != null) GrimoireTheme.ApplySpriteSwapWoodButton(btn, btnImg);
                btn.interactable = isUnlocked && !isHere;
                if (btnTmp != null)
                {
                    GameLocalization.EnsureTmpThaiSupport(btnTmp);
                    btnTmp.text = isHere
                        ? GameLocalization.T("HERE", "อยู่ที่นี่")
                        : (isUnlocked ? GameLocalization.T("WARP", "วาร์ป") : GameLocalization.T("LOCKED", "ล็อก"));
                    btnTmp.color = isUnlocked && !isHere ? GrimoireTheme.BrassGoldBright : new Color(0.76f, 0.72f, 0.66f, 0.85f);
                }

                TeleportWaystone captured = ws;
                btn.onClick.RemoveAllListeners();
                btn.onClick.AddListener(() =>
                {
                    TeleportWaystone.TryFastTravelTo(captured, out _);
                    RefreshCooldownButtonsIfNeeded(force: true);
                });

                _rowBindings.Add(new WarpRowBinding
                {
                    Button = btn,
                    Label = btnTmp,
                    IsUnlocked = isUnlocked,
                    IsHere = isHere
                });
            }
        }

        RefreshCooldownButtonsIfNeeded(force: true);
    }
}
