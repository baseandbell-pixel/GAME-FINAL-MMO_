using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// แผงแนะนำปุ่มควบคุมสำหรับผู้เล่นใหม่ (Controls Hint มุมขวาล่าง + หน้าต่างคู่มือปุ่มทั้งหมด [H])
/// สร้างเป็น uGUI Canvas Prefab ที่แก้ไขข้อความ ตำแหน่ง ฟอนต์ และสีได้โดยตรงใน Unity Editor
/// </summary>
[DisallowMultipleComponent]
public sealed class ControlsGuideUI : MonoBehaviour
{
    public static ControlsGuideUI Instance { get; private set; }

    [Header("Editable Unity Canvas References")]
    [SerializeField] private Key toggleKey = Key.H;
    [SerializeField] private GameObject cornerHintRoot;
    [SerializeField] private TMP_Text cornerHintText;
    [SerializeField] private GameObject fullGuideModalRoot;
    [SerializeField] private Button closeButton;

    public bool IsModalOpen { get; private set; }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        ApplyGrimoireTheme();

        if (closeButton != null)
            closeButton.onClick.AddListener(() => SetModalOpen(false));
        if (fullGuideModalRoot != null)
            fullGuideModalRoot.SetActive(false);
    }

    private void ApplyGrimoireTheme()
    {
        if (cornerHintRoot != null)
        {
            var hintImg = cornerHintRoot.GetComponent<Image>();
            Sprite plaque = GrimoireTheme.GetTooltipDarkSprite();
            if (hintImg != null && plaque != null)
                GrimoireTheme.ApplySliced(hintImg, plaque, new Color(0.94f, 0.90f, 0.84f, 0.92f));
            var topAccent = cornerHintRoot.transform.Find("TopAccent")?.GetComponent<Image>();
            if (topAccent != null) topAccent.color = GrimoireTheme.BrassGold;
        }

        if (fullGuideModalRoot != null)
        {
            var modalImg = fullGuideModalRoot.GetComponent<Image>();
            Sprite leather = GrimoireTheme.GetLeatherCoverSprite();
            if (modalImg != null && leather != null)
                GrimoireTheme.ApplySliced(modalImg, leather, Color.white);

            var headerBar = fullGuideModalRoot.transform.Find("HeaderBar")?.GetComponent<Image>();
            if (headerBar != null)
                headerBar.color = new Color(0.16f, 0.11f, 0.07f, 0.95f);

            var titleTmp = fullGuideModalRoot.transform.Find("HeaderBar/TitleText")?.GetComponent<TMP_Text>();
            if (titleTmp != null) titleTmp.color = GrimoireTheme.BrassGoldBright;

            var bodyTmp = fullGuideModalRoot.transform.Find("BodyText")?.GetComponent<TMP_Text>();
            if (bodyTmp != null) bodyTmp.color = GrimoireTheme.ParchmentLight;
        }

        if (closeButton != null)
        {
            var closeImg = closeButton.GetComponent<Image>();
            if (closeImg != null) GrimoireTheme.ApplySpriteSwapWoodButton(closeButton, closeImg);
            var closeLbl = closeButton.GetComponentInChildren<TMP_Text>();
            if (closeLbl != null) closeLbl.color = GrimoireTheme.WaxSealText;
        }
    }

    private void OnDisable()
    {
        if (IsModalOpen) SetModalOpen(false);
    }

    private void OnDestroy()
    {
        if (IsModalOpen) GameplayInput.PopBlocker("ControlsGuideUI");
        if (Instance == this) Instance = null;
    }

    private int _lastCornerHintState = -1;

    private void Update()
    {
        var local = PlayerCombat.Local;
        bool localDead = local != null && local.IsSpawned && local.IsDead;
        if (IsModalOpen && localDead)
            SetModalOpen(false);

        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb[toggleKey].wasPressedThisFrame)
            {
                if (IsModalOpen)
                    SetModalOpen(false);
                else if (!GameplayInput.IsBlocked && !localDead)
                    SetModalOpen(true);
            }
            else if (IsModalOpen && kb.escapeKey.wasPressedThisFrame)
            {
                GameplayInput.MarkEscapeConsumed();
                SetModalOpen(false);
            }
        }

        // อัปเดตป้ายมุมจอแบบเรียลไทม์: ซ่อนอัตโนมัติเมื่อเปิดหน้าต่าง Modal ใดๆ (สมุด / ร้านค้า / ตีบวก / เมนู) เพื่อไม่ให้ลอยทับ
        if (cornerHintRoot != null && cornerHintText != null)
        {
            var player = PlayerCombat.Local;
            bool showHint = player != null && player.IsSpawned && !IsModalOpen && !GameplayInput.IsBlocked;
            if (cornerHintRoot.activeSelf != showHint)
                cornerHintRoot.SetActive(showHint);

            if (showHint)
            {
                bool inSafe = player.IsInSafeZone || SafeZone.IsPointInAnySafeZone(player.transform.position);
                int hintState = inSafe ? 2 : (player.IsWeaponDrawn ? 1 : 0);
                if (hintState != _lastCornerHintState)
                {
                    _lastCornerHintState = hintState;
                    string weaponHint = inSafe
                        ? "<color=#42F5C8>[Safe Zone]</color> Free Sprint  |  <color=#FFD166>[G]</color> Shop & Blacksmith NPC"
                        : (player.IsWeaponDrawn
                            ? "<color=#FFD166>[1]</color> Sheathe  |  <color=#FFD166>[LMB/R]</color> Attack  |  <color=#FF6B6B>[Q]</color> Cyclone  |  <color=#FFB347>[X]</color> Breaker  |  <color=#FFD166>[F]</color> Block"
                            : "<color=#FF9F43>[1] Draw GreatSword to Fight!</color>");

                    cornerHintText.text =
                        $"{weaponHint}\n" +
                        "<color=#D0DCE8>[E]</color> Loot / Waystone   <color=#D0DCE8>[G]</color> NPC / Hold Revive\n" +
                        "<color=#D0DCE8>[I]</color> Bag   <color=#D0DCE8>[M]</color> Map   <color=#D0DCE8>[P]</color> Party   <color=#FFD166>[H]</color> Help   <color=#D0DCE8>[Esc]</color> Menu   <color=#D0DCE8>[F8]</color> FPS";
                }
            }
        }
    }

    public void SetModalOpen(bool open)
    {
        if (open == IsModalOpen) return;
        if (open && GameplayInput.IsBlocked) return;

        IsModalOpen = open;
        if (fullGuideModalRoot != null)
        {
            fullGuideModalRoot.SetActive(open);
            if (open) UIModalAnimator.PlayOpen(fullGuideModalRoot);
        }

        if (open) GameplayInput.PushBlocker("ControlsGuideUI");
        else GameplayInput.PopBlocker("ControlsGuideUI");
    }
}
