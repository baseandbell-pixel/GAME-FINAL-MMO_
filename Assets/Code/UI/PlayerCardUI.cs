using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One of the 4 slots in the lobby. Has two visual stages:
/// - Blank  : nobody has taken this slot yet (dark obsidian-bronze placeholder, no name).
/// - Filled : a player is in the slot, so the avatar, name, host tag and ready ribbon are shown.
/// </summary>
public class PlayerCardUI : MonoBehaviour
{
    [Header("Blank stage")]
    public GameObject blankRoot;

    [Header("Filled stage")]
    public GameObject filledRoot;
    public Image avatarImage;
    public TMP_Text nameText;
    public TMP_Text readyText;
    public Image readyBadge;
    [Tooltip("Optional 'HOST' tag - shown on the player that owns the room (the one with the PLAY button).")]
    public GameObject hostBadge;

    [Header("Colors")]
    public Color readyColor = new Color(0.14f, 0.48f, 0.28f, 0.96f);
    public Color notReadyColor = new Color(0.54f, 0.14f, 0.16f, 0.94f);
    public Color localHighlight = new Color(1.00f, 0.88f, 0.56f, 1.00f);
    public Image frame;

    static readonly Color FrameIdleTint = new Color(0.76f, 0.70f, 0.62f, 0.94f);
    static readonly Color FrameBlankTint = new Color(0.52f, 0.46f, 0.40f, 0.78f);

    bool _themeApplied;

    void Awake()
    {
        ApplyDarkFantasyStyle();
    }

    void ApplyDarkFantasyStyle()
    {
        if (_themeApplied) return;
        _themeApplied = true;

        // บังคับโทนสีริบบิ้น READY / NOT READY เป็น Dark Fantasy Emerald & Crimson เสมอ (แทนสีแบนเดิมใน Prefab)
        readyColor = new Color(0.14f, 0.48f, 0.28f, 0.96f);
        notReadyColor = new Color(0.54f, 0.14f, 0.16f, 0.94f);
        localHighlight = new Color(1.00f, 0.88f, 0.56f, 1.00f);

        Image targetFrame = frame != null ? frame : GetComponent<Image>();
        if (targetFrame != null)
        {
            Sprite plaque = GrimoireTheme.GetTooltipDarkSprite();
            if (plaque != null)
                GrimoireTheme.ApplySliced(targetFrame, plaque, FrameIdleTint);
        }

        if (nameText != null)
        {
            GameLocalization.EnsureTmpThaiSupport(nameText);
            nameText.color = LobbyGrimoireStyler.IvoryText;
        }
        if (readyText != null)
        {
            GameLocalization.EnsureTmpThaiSupport(readyText);
            readyText.color = LobbyGrimoireStyler.IvoryText;
        }
        if (hostBadge != null)
        {
            var hostTmp = hostBadge.GetComponentInChildren<TMP_Text>(true);
            if (hostTmp != null)
            {
                GameLocalization.EnsureTmpThaiSupport(hostTmp);
                hostTmp.color = LobbyGrimoireStyler.GoldBright;
            }
        }
    }

    /// <summary>Empty seat - waiting for a player.</summary>
    public void ShowBlank()
    {
        ApplyDarkFantasyStyle();
        if (blankRoot) blankRoot.SetActive(true);
        if (filledRoot) filledRoot.SetActive(false);
        if (hostBadge) hostBadge.SetActive(false);

        Image targetFrame = frame != null ? frame : GetComponent<Image>();
        if (targetFrame != null) targetFrame.color = FrameBlankTint;
    }

    /// <summary>Seat taken - show avatar, name, ready state and whether this player owns the room.</summary>
    public void ShowPlayer(Sprite avatar, string playerName, bool isReady, bool isLocal, bool isHost = false)
    {
        ApplyDarkFantasyStyle();

        if (hostBadge) hostBadge.SetActive(isHost);

        if (blankRoot) blankRoot.SetActive(false);
        if (filledRoot) filledRoot.SetActive(true);

        if (avatarImage)
        {
            if (avatar != null) avatarImage.sprite = avatar;
            avatarImage.color = Color.white;
        }

        if (nameText)
        {
            string youTag = GameLocalization.T("(You)", "(คุณ)");
            nameText.text = isLocal ? $"{playerName} {youTag}" : playerName;
            nameText.color = isLocal ? LobbyGrimoireStyler.GoldBright : LobbyGrimoireStyler.IvoryText;
        }

        if (readyText)
            readyText.text = isReady
                ? GameLocalization.T("READY", "พร้อมแล้ว")
                : GameLocalization.T("NOT READY", "ยังไม่พร้อม");

        if (readyBadge)
        {
            Sprite ribbon = isReady ? GrimoireTheme.GetRibbonGreenSprite() : GrimoireTheme.GetRibbonRedSprite();
            if (ribbon != null)
                GrimoireTheme.ApplySliced(readyBadge, ribbon, Color.white);
            else
                readyBadge.color = isReady ? readyColor : notReadyColor;
        }

        Image targetFrame = frame != null ? frame : GetComponent<Image>();
        if (targetFrame != null)
            targetFrame.color = isLocal ? localHighlight : FrameIdleTint;
    }
}
