using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class PasswordPopupUI : MonoBehaviour
{
    [Header("Root")]
    [Tooltip("ตัว Panel ของ Popup นี้ (ปล่อยว่างไว้ได้ ระบบจะใช้ GameObject นี้เอง)")]
    public GameObject panelRoot;

    [Header("UI Elements")]
    public TMP_Text titleText;
    public TMP_InputField passwordInput;
    public Button confirmButton;
    public Button cancelButton;
    public TMP_Text errorText;

    string _expectedPassword;
    bool _expectedIsHashed;
    string _expectedSessionId;
    Action _onPasswordVerified;
    Action<string> _onPasswordVerifiedWithInput;
    bool _themeApplied;
    bool _isOpenRequested;

    void Awake()
    {
        if (panelRoot == null) panelRoot = gameObject;
        ApplyDarkFantasyStyle();
        // สำคัญ: หาก PasswordPopup เริ่มต้นแบบ inactive แล้วถูกสั่ง Open() ครั้งแรก
        // Unity จะเรียก Awake() ระหว่าง panelRoot.SetActive(true) — ห้ามปิดตัวเองทับ!
        if (!_isOpenRequested)
            panelRoot.SetActive(false);
    }

    void ApplyDarkFantasyStyle()
    {
        if (_themeApplied || panelRoot == null) return;
        _themeApplied = true;

        LobbyGrimoireStyler.StyleModalCard(panelRoot, addTopDivider: true);
        LobbyGrimoireStyler.StyleTmpInput(passwordInput);
        LobbyGrimoireStyler.StyleWoodButton(confirmButton, LobbyGrimoireStyler.GoldBright);
        LobbyGrimoireStyler.StyleWoodButton(cancelButton, LobbyGrimoireStyler.IvoryText);

        if (titleText != null)
        {
            GameLocalization.EnsureTmpThaiSupport(titleText);
            titleText.color = LobbyGrimoireStyler.GoldBright;
        }
        if (errorText != null)
        {
            GameLocalization.EnsureTmpThaiSupport(errorText);
            errorText.color = new Color(1f, 0.45f, 0.36f, 1f);
        }
    }

    void OnEnable()
    {
        if (confirmButton) confirmButton.onClick.AddListener(OnClickConfirm);
        if (cancelButton) cancelButton.onClick.AddListener(Close);
        RefreshButtonLabels();
    }

    void OnDisable()
    {
        if (confirmButton) confirmButton.onClick.RemoveListener(OnClickConfirm);
        if (cancelButton) cancelButton.onClick.RemoveListener(Close);
    }

    void Update()
    {
        if (panelRoot == null || !panelRoot.activeSelf) return;
        var kb = Keyboard.current;
        if (kb == null) return;
        if (kb.escapeKey.wasPressedThisFrame)
            Close();
        else if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)
            OnClickConfirm();
    }

    void RefreshButtonLabels()
    {
        if (confirmButton != null)
        {
            var lbl = confirmButton.GetComponentInChildren<TMP_Text>(true);
            if (lbl != null)
            {
                GameLocalization.EnsureTmpThaiSupport(lbl);
                lbl.text = GameLocalization.T("CONFIRM", "ยืนยัน");
            }
        }
        if (cancelButton != null)
        {
            var lbl = cancelButton.GetComponentInChildren<TMP_Text>(true);
            if (lbl != null)
            {
                GameLocalization.EnsureTmpThaiSupport(lbl);
                lbl.text = GameLocalization.T("CANCEL", "ยกเลิก");
            }
        }
    }

    /// <summary>เปิดหน้าต่างกรอกรหัสผ่านสำหรับห้อง Private (Legacy overload)</summary>
    public void Open(string roomDisplayName, string expectedPassword, Action onPasswordVerified)
    {
        OpenInternal(roomDisplayName, expectedPassword, isHashed: false, sessionId: null, onPasswordVerified, null);
    }

    /// <summary>เปิดหน้าต่างกรอกรหัสผ่านสำหรับห้อง Private (รองรับ SHA-256 passwordHash แบบผูก sessionId และส่งรหัสที่ผู้ใช้กรอกกลับให้ JoinRoomAsync)</summary>
    public void Open(string roomDisplayName, string expectedSecret, bool isHashed, Action<string> onPasswordVerified, string sessionId = null)
    {
        OpenInternal(roomDisplayName, expectedSecret, isHashed, sessionId, null, onPasswordVerified);
    }

    void OpenInternal(string roomDisplayName, string expectedSecret, bool isHashed, string sessionId, Action onVerified, Action<string> onVerifiedWithInput)
    {
        _isOpenRequested = true;
        if (panelRoot == null) panelRoot = gameObject;
        if (!gameObject.activeSelf) gameObject.SetActive(true);
        if (!panelRoot.activeSelf) panelRoot.SetActive(true);
        panelRoot.transform.SetAsLastSibling();

        ApplyDarkFantasyStyle();
        RefreshButtonLabels();

        _expectedPassword = expectedSecret ?? "";
        _expectedIsHashed = isHashed;
        _expectedSessionId = sessionId ?? "";
        _onPasswordVerified = onVerified;
        _onPasswordVerifiedWithInput = onVerifiedWithInput;

        if (titleText)
        {
            GameLocalization.EnsureTmpThaiSupport(titleText);
            titleText.text = GameLocalization.Tf("Enter Password: {0}", "ใส่รหัสผ่านห้อง: {0}", roomDisplayName);
        }
        if (passwordInput)
        {
            passwordInput.text = "";
            passwordInput.interactable = true;
        }
        if (errorText) errorText.text = "";

        if (passwordInput)
        {
            passwordInput.Select();
            passwordInput.ActivateInputField();
        }
    }

    public void Close()
    {
        _isOpenRequested = false;
        if (panelRoot == null) panelRoot = gameObject;
        if (panelRoot) panelRoot.SetActive(false);
    }

    void OnClickConfirm()
    {
        string typed = passwordInput ? passwordInput.text.Trim() : "";

        if (string.IsNullOrEmpty(typed))
        {
            if (errorText) errorText.text = GameLocalization.T("Please enter password.", "กรุณากรอกรหัสผ่าน");
            return;
        }

        if (!LobbyNetwork.VerifyRoomPassword(typed, _expectedPassword, _expectedIsHashed, _expectedSessionId))
        {
            if (errorText) errorText.text = GameLocalization.T("Incorrect password!", "รหัสผ่านไม่ถูกต้อง!");
            if (passwordInput)
            {
                passwordInput.text = "";
                passwordInput.ActivateInputField();
            }
            return;
        }

        var callback = _onPasswordVerified;
        var callbackWithInput = _onPasswordVerifiedWithInput;
        Close();
        callback?.Invoke();
        callbackWithInput?.Invoke(typed);
    }
}
