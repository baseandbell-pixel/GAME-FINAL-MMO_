using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class RoomItemUI : MonoBehaviour
{
    public TMP_Text roomNameText;
    public TMP_Text playerCountText;
    public Button joinButton;
    public TMP_Text joinButtonLabel;

    [Header("Private Room Indicator (Optional)")]
    [Tooltip("ไอคอนแม่กุญแจหรือป้าย Private (ถ้าไม่ได้ใส่ ระบบจะเติมคำว่า [Private] ท้ายชื่อห้องให้แทน)")]
    public GameObject lockIcon;

    string _sessionName;
    Action<string> _onJoinClicked;
    bool _themeApplied;

    void ApplyDarkFantasyStyle()
    {
        if (_themeApplied) return;
        _themeApplied = true;

        var bg = GetComponent<Image>();
        Sprite slotBr = GrimoireTheme.GetSlotBronzeSprite();
        if (bg != null && slotBr != null)
            GrimoireTheme.ApplySliced(bg, slotBr, new Color(0.84f, 0.78f, 0.70f, 0.94f));

        if (roomNameText != null)
        {
            GameLocalization.EnsureTmpThaiSupport(roomNameText);
            roomNameText.color = LobbyGrimoireStyler.IvoryText;
            roomNameText.enableAutoSizing = true;
            roomNameText.fontSizeMin = 12f;
            roomNameText.fontSizeMax = 18f;
            roomNameText.textWrappingMode = TextWrappingModes.NoWrap;
            roomNameText.overflowMode = TextOverflowModes.Ellipsis;
            roomNameText.alignment = TextAlignmentOptions.MidlineLeft;
            var nrt = roomNameText.rectTransform;
            nrt.anchorMin = new Vector2(0f, 0.5f);
            nrt.anchorMax = new Vector2(1f, 0.5f);
            nrt.pivot = new Vector2(0f, 0.5f);
            nrt.offsetMin = new Vector2(18f, -24f);
            nrt.offsetMax = new Vector2(-286f, 24f);
        }
        if (playerCountText != null)
        {
            GameLocalization.EnsureTmpThaiSupport(playerCountText);
            playerCountText.color = LobbyGrimoireStyler.GoldBright;
            playerCountText.enableAutoSizing = true;
            playerCountText.fontSizeMin = 13f;
            playerCountText.fontSizeMax = 18f;
            playerCountText.textWrappingMode = TextWrappingModes.NoWrap;
            playerCountText.overflowMode = TextOverflowModes.Overflow;
            playerCountText.alignment = TextAlignmentOptions.Center;
            var prt = playerCountText.rectTransform;
            prt.anchorMin = new Vector2(1f, 0.5f);
            prt.anchorMax = new Vector2(1f, 0.5f);
            prt.pivot = new Vector2(1f, 0.5f);
            prt.anchoredPosition = new Vector2(-190f, 0f);
            prt.sizeDelta = new Vector2(88f, 36f);
        }
        if (joinButton != null)
        {
            var jrt = joinButton.GetComponent<RectTransform>();
            if (jrt != null)
            {
                jrt.anchorMin = new Vector2(1f, 0.5f);
                jrt.anchorMax = new Vector2(1f, 0.5f);
                jrt.pivot = new Vector2(1f, 0.5f);
                jrt.anchoredPosition = new Vector2(-14f, 0f);
                jrt.sizeDelta = new Vector2(164f, 44f);
            }
            LobbyGrimoireStyler.StyleWoodButton(joinButton, LobbyGrimoireStyler.GoldBright);
        }
        if (joinButtonLabel != null)
        {
            GameLocalization.EnsureTmpThaiSupport(joinButtonLabel);
            joinButtonLabel.color = LobbyGrimoireStyler.GoldBright;
            joinButtonLabel.enableAutoSizing = true;
            joinButtonLabel.fontSizeMin = 11f;
            joinButtonLabel.fontSizeMax = 18f;
            joinButtonLabel.margin = new Vector4(8f, 2f, 8f, 2f);
        }
    }

    public void Setup(string sessionName, string displayRoomName, int playerCount, int maxPlayers, bool isOpen, bool isPrivate, Action<string> onJoinClicked, bool isInGame = false)
    {
        ApplyDarkFantasyStyle();

        _sessionName = sessionName;
        _onJoinClicked = onJoinClicked;

        int effectiveMax = maxPlayers > 0 ? maxPlayers : LobbyNetwork.MaxPlayers;
        bool isFull = playerCount >= effectiveMax;
        bool canJoin = isOpen && !isFull;

        if (lockIcon) lockIcon.SetActive(isPrivate);

        if (roomNameText)
        {
            string privBadge = GameLocalization.T("[Private]", "[ส่วนตัว]");
            string statusBadge = isFull
                ? GameLocalization.T("<color=#FF7868>[FULL]</color>", "<color=#FF7868>[เต็ม]</color>")
                : (!isOpen
                    ? GameLocalization.T("<color=#FF7868>[CLOSED]</color>", "<color=#FF7868>[ปิด]</color>")
                    : (isInGame
                        ? GameLocalization.T("<color=#F0A848>[IN GAME]</color>", "<color=#F0A848>[กำลังเล่น]</color>")
                        : GameLocalization.T("<color=#5CE68A>[WAITING]</color>", "<color=#5CE68A>[เปิดรับ]</color>")));

            string privPart = (isPrivate && lockIcon == null) ? $" <color=#F8D975>{privBadge}</color>" : "";
            roomNameText.text = $"{displayRoomName}{privPart}  {statusBadge}";
        }

        var le = GetComponent<LayoutElement>();
        if (le == null) le = gameObject.AddComponent<LayoutElement>();
        le.minHeight = 68f;
        le.preferredHeight = 72f;

        if (playerCountText) playerCountText.text = $"{playerCount} / {effectiveMax}";

        if (joinButton)
        {
            joinButton.interactable = canJoin;
            joinButton.onClick.RemoveAllListeners();
            joinButton.onClick.AddListener(() => _onJoinClicked?.Invoke(_sessionName));
        }

        if (joinButtonLabel)
        {
            if (canJoin)
                joinButtonLabel.text = isInGame
                    ? GameLocalization.T("REJOIN", "เข้าร่วมต่อ")
                    : GameLocalization.T("JOIN", "เข้าร่วม");
            else if (isFull)
                joinButtonLabel.text = GameLocalization.T("FULL", "เต็ม");
            else
                joinButtonLabel.text = GameLocalization.T("CLOSED", "ปิด");
        }
    }
}
