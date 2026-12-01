using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// หน้าต่าง Popup เลือก Profile & ตัวละครก่อนเกิด (Pre-Spawn Character Profile Selection):
///   - บังคับเลือกก่อน Spawn เท่านั้น (เมื่อเข้าสู่โลกแล้วจะถูกล็อกถาวร ไม่สามารถเปิดสลับตัวแก้ทางไปๆมาๆ ในเกมได้)
///   - รองรับ 3 ช่อง Profile (Slot 1–3) แต่ละ Profile ล็อกตัวละครถาวร (Aurelia หรือ Elara) และแยกไฟล์เซฟเริ่มใหม่ Lv.1 100%
///   - สร้างเป็น Editable Unity uGUI Prefab (Assets/_Project/Prefabs/UI/UI_CharacterSelectPopup.prefab) ให้ทีม UI แต่งต่อได้ทันที
/// </summary>
[DisallowMultipleComponent]
public sealed class CharacterSelectPopupUI : MonoBehaviour
{
    public static CharacterSelectPopupUI Instance { get; private set; }

    [Serializable]
    public struct ProfileSlotWidgets
    {
        public GameObject cardRoot;
        public Image cardBorderImage;
        public Image accentBarImage;
        public RawImage portraitImage;
        public TMP_Text slotHeaderText;
        public TMP_Text profileNameText;
        public TMP_Text characterClassText;
        public TMP_Text statsText;
        public TMP_Text badgeText;
        public Button primaryButton;
        public TMP_Text primaryButtonLabel;
        public Button deleteButton;
        public TMP_Text deleteButtonLabel;
    }

    [Serializable]
    public struct CharacterCardWidgets
    {
        public CharacterIdentityId characterId;
        public Button selectButton;
        public Image cardBorderImage;
        public Image accentBarImage;
        public TMP_Text nameText;
        public TMP_Text roleText;
        public TMP_Text descriptionText;
        public TMP_Text badgeText;
    }

    [Header("Editable Unity Canvas References")]
    [SerializeField] private GameObject popupRoot;
    [SerializeField] private TMP_Text mainTitleText;
    [SerializeField] private TMP_Text mainSubtitleText;
    [SerializeField] private TMP_Text ruleNoticeText;
    [SerializeField] private TMP_Text statusErrorText;

    [Header("View A: Profile Slots (3 Independent Profiles)")]
    [SerializeField] private GameObject profileListView;
    [SerializeField] private ProfileSlotWidgets[] slotWidgets = new ProfileSlotWidgets[CharacterProfileManager.MaxProfileSlots];

    [Header("View B: Create New Profile + Live 3D Model Preview")]
    [SerializeField] private GameObject createProfileView;
    [SerializeField] private TMP_Text createHeaderText;
    [SerializeField] private TMP_InputField profileNameInput;
    [SerializeField] private RawImage livePreviewImage;
    [SerializeField] private TMP_Text previewHeroNameText;
    [SerializeField] private TMP_Text previewHintText;
    [SerializeField] private GameObject aureliaPreviewPrefab;
    [SerializeField] private GameObject elaraPreviewPrefab;
    [SerializeField] private CharacterCardWidgets[] characterCards = new CharacterCardWidgets[2];
    [SerializeField] private Button confirmCreateButton;
    [SerializeField] private TMP_Text confirmCreateLabel;
    [SerializeField] private Button backButton;
    [SerializeField] private TMP_Text backButtonLabel;

    public bool IsOpen => popupRoot != null && popupRoot.activeSelf;
    public bool IsInCreateView => createProfileView != null && createProfileView.activeSelf;
    public bool HasActivePreviewStudio => _previewStudio != null && _previewStudio.LiveTexture != null;

    private const string BlockerName = "CharacterSelectPopup";
    private CharacterPreviewStudio _previewStudio;
    private int _pendingCreateSlot = -1;
    private CharacterIdentityId _selectedNewCharacter = CharacterIdentityId.Aurelia;
    private int _pendingDeleteConfirmSlot = -1;
    private float _deleteConfirmExpireTime = -1f;
    private bool _listenersWired;

    private static readonly Color BorderIdle = new Color(0.42f, 0.36f, 0.26f, 0.92f);
    private static readonly Color BorderSelected = new Color(1.00f, 0.80f, 0.24f, 1.00f);
    private static readonly Color BorderEmpty = new Color(0.28f, 0.30f, 0.36f, 0.85f);

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        ApplyThaiFontSupport();
        WireButtonListeners();
        if (popupRoot != null) popupRoot.SetActive(false);
    }

    private void OnDestroy()
    {
        DisposePreviewStudio();
        GameplayInput.PopBlocker(BlockerName);
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (!IsOpen) return;

        // คงเคอร์เซอร์เมาส์ให้คลิกเลือกตัวละครได้สะดวกเสมอ และกันปุ่ม [Esc] เปิด System Menu ซ้อนทับหน้าเลือกตัว
        if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            GameplayInput.MarkEscapeConsumed();
            if (IsInCreateView) ShowProfileListView();
        }

        if (_pendingDeleteConfirmSlot >= 0 && Time.unscaledTime > _deleteConfirmExpireTime)
        {
            _pendingDeleteConfirmSlot = -1;
            RefreshProfileSlots();
        }
    }

    /// <summary>
    /// เปิด Popup เลือก Profile ก่อน Spawn เท่านั้น (ปฏิเสธทันทีหากล็อกตัวละครเข้าสู่โลกไปแล้ว)
    /// </summary>
    public bool OpenForPreSpawn()
    {
        if (CharacterProfileManager.IsLockedInWorld || CharacterProfileManager.HasSelectedProfileForSession)
            return false;

        if (popupRoot == null) return false;
        WireButtonListeners();
        ApplyThaiFontSupport();

        GameplayInput.PushBlocker(BlockerName);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        popupRoot.SetActive(true);
        EnsurePreviewStudioReady();
        SetErrorText("");
        _pendingDeleteConfirmSlot = -1;
        ShowProfileListView();
        return true;
    }

    public void ClosePopup()
    {
        if (popupRoot != null) popupRoot.SetActive(false);
        DisposePreviewStudio();
        GameplayInput.PopBlocker(BlockerName);
    }

    private void EnsurePreviewStudioReady()
    {
        if (_previewStudio != null && _previewStudio.LiveTexture != null) return;

        GameObject aureliaSrc = aureliaPreviewPrefab;
        GameObject elaraSrc = elaraPreviewPrefab;
        if (aureliaSrc == null || elaraSrc == null)
        {
            var gsc = FindAnyObjectByType<GameSceneController>();
            if (gsc != null)
            {
                if (aureliaSrc == null && gsc.aureliaPrefab != null) aureliaSrc = gsc.aureliaPrefab.gameObject;
                if (elaraSrc == null && gsc.elaraPrefab != null) elaraSrc = gsc.elaraPrefab.gameObject;
            }
        }

        if (aureliaSrc == null && elaraSrc == null) return;

        if (_previewStudio == null)
        {
            _previewStudio = gameObject.GetComponent<CharacterPreviewStudio>();
            if (_previewStudio == null)
                _previewStudio = gameObject.AddComponent<CharacterPreviewStudio>();
        }

        _previewStudio.Initialize(aureliaSrc, elaraSrc);

        if (livePreviewImage != null)
        {
            livePreviewImage.texture = _previewStudio.LiveTexture;
            livePreviewImage.color = Color.white;
            livePreviewImage.raycastTarget = true;
            var drag = livePreviewImage.GetComponent<CharacterPreviewDragHandler>();
            if (drag == null) drag = livePreviewImage.gameObject.AddComponent<CharacterPreviewDragHandler>();
            drag.studio = _previewStudio;
        }
    }

    private void DisposePreviewStudio()
    {
        if (livePreviewImage != null)
            livePreviewImage.texture = null;

        if (slotWidgets != null)
        {
            for (int i = 0; i < slotWidgets.Length; i++)
            {
                if (slotWidgets[i].portraitImage != null)
                    slotWidgets[i].portraitImage.texture = null;
            }
        }

        if (_previewStudio != null)
        {
            _previewStudio.DisposeStudio();
            Destroy(_previewStudio);
            _previewStudio = null;
        }
    }

    /// <summary>ใช้เรียกจากสคริปต์/ปุ่มเพื่อยืนยันเข้าเล่นด้วยช่อง Profile ที่มีอยู่แล้ว</summary>
    public bool SelectAndEnterProfile(int slotIndex)
    {
        if (!CharacterProfileManager.TryConfirmProfileForSession(slotIndex, out string err))
        {
            SetErrorText(err);
            return false;
        }
        GameAudioManager.Play(GameSfxCue.UiClick);
        ClosePopup();
        return true;
    }

    /// <summary>ใช้เรียกจากสคริปต์/ปุ่มเพื่อสร้าง Profile ใหม่และเข้าเล่นทันที</summary>
    public bool CreateAndEnterProfile(int slotIndex, CharacterIdentityId characterId, string customName = null)
    {
        if (!CharacterProfileManager.TryCreateProfile(slotIndex, characterId, customName, out string createErr))
        {
            SetErrorText(createErr);
            return false;
        }
        if (!CharacterProfileManager.TryConfirmProfileForSession(slotIndex, out string confirmErr))
        {
            SetErrorText(confirmErr);
            return false;
        }
        GameAudioManager.Play(GameSfxCue.UiOpen);
        ClosePopup();
        return true;
    }

    // ------------------------------------------------------------------ Internal UI Flow

    private void WireButtonListeners()
    {
        if (_listenersWired) return;
        _listenersWired = true;

        if (slotWidgets != null)
        {
            for (int i = 0; i < slotWidgets.Length; i++)
            {
                int slotIdx = i;
                if (slotWidgets[i].primaryButton != null)
                    slotWidgets[i].primaryButton.onClick.AddListener(() => OnClickSlotPrimary(slotIdx));
                if (slotWidgets[i].deleteButton != null)
                    slotWidgets[i].deleteButton.onClick.AddListener(() => OnClickSlotDelete(slotIdx));
            }
        }

        if (characterCards != null)
        {
            for (int i = 0; i < characterCards.Length; i++)
            {
                CharacterIdentityId cid = characterCards[i].characterId;
                if (characterCards[i].selectButton != null)
                    characterCards[i].selectButton.onClick.AddListener(() => OnClickPickNewCharacter(cid));
            }
        }

        if (confirmCreateButton != null)
            confirmCreateButton.onClick.AddListener(OnClickConfirmCreate);
        if (backButton != null)
            backButton.onClick.AddListener(ShowProfileListView);
    }

    private void ShowProfileListView()
    {
        _pendingCreateSlot = -1;
        SetErrorText("");
        if (profileListView != null) profileListView.SetActive(true);
        if (createProfileView != null) createProfileView.SetActive(false);
        _previewStudio?.SetLiveRenderingActive(false);

        if (mainTitleText != null)
            mainTitleText.text = GameLocalization.T("SELECT CHARACTER PROFILE", "เลือกโปรไฟล์ตัวละครก่อนเข้าสู่โลก");
        if (mainSubtitleText != null)
            mainSubtitleText.text = GameLocalization.T(
                "Choose an existing profile or create a new profile to start fresh with another hero.",
                "เลือกโปรไฟล์เดิมเพื่อเล่นต่อ หรือสร้างโปรไฟล์ใหม่เพื่อเริ่มเล่นตัวละครอีกตัวตั้งแต่ Lv.1");
        if (ruleNoticeText != null)
            ruleNoticeText.text = GameLocalization.T(
                "Rule: 1 Profile = 1 Locked Character (no in-game character swapping). Create Profile #2 to play another hero from Lv.1.",
                "กติกา: 1 โปรไฟล์ = ล็อกตัวละคร 1 ตัวถาวร (กันเปลี่ยนตัวแก้ทางในเกม) • หากต้องการเล่นอีกตัวละคร ให้สร้างโปรไฟล์ใหม่เพื่อเริ่มใหม่ทั้งหมด");

        RefreshProfileSlots();
    }

    public void ShowCreateProfileView(int slotIndex)
    {
        _pendingCreateSlot = Mathf.Clamp(slotIndex, 0, CharacterProfileManager.MaxProfileSlots - 1);
        _selectedNewCharacter = PickRecommendedCharacterForSlot(_pendingCreateSlot);
        SetErrorText("");

        if (profileListView != null) profileListView.SetActive(false);
        if (createProfileView != null) createProfileView.SetActive(true);
        EnsurePreviewStudioReady();
        _previewStudio?.ShowHero(_selectedNewCharacter, resetYaw: true);

        if (mainTitleText != null)
            mainTitleText.text = GameLocalization.T("CREATE NEW PROFILE", "สร้างโปรไฟล์ใหม่ (เริ่มตั้งแต่ Lv.1)");
        if (mainSubtitleText != null)
            mainSubtitleText.text = GameLocalization.T(
                "This profile will be permanently bound to the hero you choose below.",
                "โปรไฟล์นี้จะผูกกับตัวละครที่คุณเลือกอย่างถาวร และเริ่มต้นใหม่ทั้งหมด (Lv.1 • 0 Gold)");
        if (createHeaderText != null)
            createHeaderText.text = GameLocalization.Tf("Profile Slot #{0} — Choose Your Hero", "โปรไฟล์ช่องที่ {0} — เลือกตัวละครของคุณ", _pendingCreateSlot + 1);
        if (profileNameInput != null)
            profileNameInput.text = "";
        if (backButtonLabel != null)
            backButtonLabel.text = GameLocalization.T("← Back", "← ย้อนกลับ");

        RefreshCharacterCards();
    }

    private CharacterIdentityId PickRecommendedCharacterForSlot(int slotIndex)
    {
        // ถ้าช่องอื่นมี Aurelia อยู่แล้ว ให้ไฮไลต์ Elara เป็นตัวเลือกแนะนำ (แต่ผู้เล่นคลิกเลือกได้ทั้งคู่!)
        var manifest = CharacterProfileManager.LoadOrCreateManifest();
        bool hasAurelia = false;
        bool hasElara = false;
        for (int i = 0; i < manifest.slots.Count; i++)
        {
            if (!manifest.slots[i].isCreated) continue;
            if (manifest.slots[i].CharacterIdentity == CharacterIdentityId.Aurelia) hasAurelia = true;
            else if (manifest.slots[i].CharacterIdentity == CharacterIdentityId.Elara) hasElara = true;
        }
        if (hasAurelia && !hasElara) return CharacterIdentityId.Elara;
        return CharacterIdentityId.Aurelia;
    }

    private void RefreshProfileSlots()
    {
        if (slotWidgets == null) return;

        for (int i = 0; i < slotWidgets.Length; i++)
        {
            var w = slotWidgets[i];
            if (w.cardRoot == null) continue;

            CharacterProfileSummary info = CharacterProfileManager.GetSlotSummary(i);
            if (w.slotHeaderText != null)
                w.slotHeaderText.text = GameLocalization.Tf("PROFILE SLOT {0}", "โปรไฟล์ช่องที่ {0}", i + 1);

            if (info.IsCreated)
            {
                var roster = CharacterRosterCatalog.Get(info.CharacterId);
                if (w.cardBorderImage != null) w.cardBorderImage.color = BorderIdle;
                if (w.accentBarImage != null) w.accentBarImage.color = roster.AccentColor;
                if (w.portraitImage != null)
                {
                    Texture2D snap = _previewStudio != null ? _previewStudio.GetPortraitSnapshot(info.CharacterId) : null;
                    w.portraitImage.texture = snap;
                    w.portraitImage.gameObject.SetActive(snap != null);
                }
                if (w.profileNameText != null) w.profileNameText.text = string.IsNullOrWhiteSpace(info.ProfileName) ? roster.DisplayName : info.ProfileName;
                if (w.characterClassText != null)
                    w.characterClassText.text = $"{roster.DisplayName} • {GameLocalization.T(roster.RoleEn, roster.RoleTh)}";
                if (w.statsText != null)
                    w.statsText.text = info.HasSaveFile
                        ? GameLocalization.Tf("Level {0}  •  {1:N0} Gold", "เลเวล {0}  •  {1:N0} Gold", info.Level, info.Gold)
                        : GameLocalization.T("Level 1  •  Fresh Journey", "เลเวล 1  •  เริ่มต้นการเดินทางใหม่");
                if (w.badgeText != null)
                {
                    w.badgeText.text = GameLocalization.Tf("LOCKED: {0}", "ล็อกตัวละคร: {0}", roster.DisplayName.ToUpperInvariant());
                    w.badgeText.color = roster.AccentColor;
                }
                if (w.primaryButtonLabel != null)
                    w.primaryButtonLabel.text = GameLocalization.T("ENTER WORLD", "เข้าสู่โลก");
                if (w.deleteButton != null)
                    w.deleteButton.gameObject.SetActive(true);
                if (w.deleteButtonLabel != null)
                {
                    bool confirming = _pendingDeleteConfirmSlot == i;
                    w.deleteButtonLabel.text = confirming
                        ? GameLocalization.T("Confirm?", "ยืนยันลบ?")
                        : GameLocalization.T("Delete", "ลบโปรไฟล์");
                }
            }
            else
            {
                if (w.cardBorderImage != null) w.cardBorderImage.color = BorderEmpty;
                if (w.accentBarImage != null) w.accentBarImage.color = new Color(0.32f, 0.34f, 0.40f, 0.85f);
                if (w.portraitImage != null)
                {
                    w.portraitImage.texture = null;
                    w.portraitImage.gameObject.SetActive(false);
                }
                if (w.profileNameText != null) w.profileNameText.text = GameLocalization.T("Empty Profile Slot", "ช่องโปรไฟล์ว่าง");
                if (w.characterClassText != null)
                    w.characterClassText.text = GameLocalization.T("Select Aurelia or Elara", "เลือกเล่น Aurelia หรือ Elara");
                if (w.statsText != null)
                    w.statsText.text = GameLocalization.T("Starts fresh at Lv.1 • 0 Gold • Isolated Save", "เริ่มใหม่ตั้งแต่ Lv.1 • 0 Gold • แยกเซฟอิสระ");
                if (w.badgeText != null)
                {
                    w.badgeText.text = GameLocalization.T("NEW PROFILE", "สร้างโปรไฟล์ใหม่");
                    w.badgeText.color = new Color(0.76f, 0.80f, 0.86f, 0.9f);
                }
                if (w.primaryButtonLabel != null)
                    w.primaryButtonLabel.text = GameLocalization.T("+ CREATE PROFILE", "+ สร้างโปรไฟล์ใหม่");
                if (w.deleteButton != null)
                    w.deleteButton.gameObject.SetActive(false);
            }
        }
    }

    private void RefreshCharacterCards()
    {
        if (characterCards == null) return;
        for (int i = 0; i < characterCards.Length; i++)
        {
            var c = characterCards[i];
            var roster = CharacterRosterCatalog.Get(c.characterId);
            bool selected = _selectedNewCharacter == c.characterId;

            if (c.cardBorderImage != null)
                c.cardBorderImage.color = selected ? BorderSelected : BorderIdle;
            if (c.accentBarImage != null)
                c.accentBarImage.color = roster.AccentColor;
            if (c.nameText != null)
                c.nameText.text = $"{roster.DisplayName}  —  {roster.Title}";
            if (c.roleText != null)
                c.roleText.text = GameLocalization.T(roster.RoleEn, roster.RoleTh);
            if (c.descriptionText != null)
                c.descriptionText.text = GameLocalization.T(roster.DescriptionEn, roster.DescriptionTh);
            if (c.badgeText != null)
            {
                c.badgeText.text = selected
                    ? GameLocalization.Tf("[SELECTED] • {0}", "[เลือกตัวนี้] • {0}", GameLocalization.T(roster.BadgeTextEn, roster.BadgeTextTh))
                    : GameLocalization.T(roster.BadgeTextEn, roster.BadgeTextTh);
                c.badgeText.color = selected ? BorderSelected : roster.AccentColor;
            }
        }

        if (confirmCreateLabel != null)
        {
            var chosen = CharacterRosterCatalog.Get(_selectedNewCharacter);
            confirmCreateLabel.text = GameLocalization.Tf("CREATE & PLAY {0}", "สร้างและเข้าเล่น {0}", chosen.DisplayName.ToUpperInvariant());
            if (previewHeroNameText != null)
                previewHeroNameText.text = $"{chosen.DisplayName} — {chosen.Title}";
            if (previewHintText != null)
                previewHintText.text = GameLocalization.T("Drag model to rotate 360°", "ลากที่ตัวละครเพื่อหมุนดู 360°");
        }
        _previewStudio?.ShowHero(_selectedNewCharacter, resetYaw: true);
    }

    private void OnClickSlotPrimary(int slotIndex)
    {
        var summary = CharacterProfileManager.GetSlotSummary(slotIndex);
        if (summary.IsCreated)
        {
            SelectAndEnterProfile(slotIndex);
        }
        else
        {
            GameAudioManager.Play(GameSfxCue.UiClick);
            ShowCreateProfileView(slotIndex);
        }
    }

    private void OnClickSlotDelete(int slotIndex)
    {
        if (_pendingDeleteConfirmSlot != slotIndex)
        {
            _pendingDeleteConfirmSlot = slotIndex;
            _deleteConfirmExpireTime = Time.unscaledTime + 4.0f;
            GameAudioManager.Play(GameSfxCue.Warning);
            RefreshProfileSlots();
            return;
        }

        _pendingDeleteConfirmSlot = -1;
        if (!CharacterProfileManager.TryDeleteProfile(slotIndex, out string err))
        {
            SetErrorText(err);
            return;
        }
        GameAudioManager.Play(GameSfxCue.UiClose);
        RefreshProfileSlots();
    }

    public void SelectNewHeroForPreview(CharacterIdentityId cid)
    {
        _selectedNewCharacter = cid;
        RefreshCharacterCards();
    }

    private void OnClickPickNewCharacter(CharacterIdentityId cid)
    {
        _selectedNewCharacter = cid;
        GameAudioManager.Play(GameSfxCue.UiClick);
        RefreshCharacterCards();
    }

    private void OnClickConfirmCreate()
    {
        if (_pendingCreateSlot < 0) return;
        string customName = profileNameInput != null ? profileNameInput.text : string.Empty;
        CreateAndEnterProfile(_pendingCreateSlot, _selectedNewCharacter, customName);
    }

    private void SetErrorText(string msg)
    {
        if (statusErrorText == null) return;
        statusErrorText.text = msg ?? string.Empty;
        statusErrorText.gameObject.SetActive(!string.IsNullOrEmpty(msg));
    }

    private void ApplyThaiFontSupport()
    {
        GameLocalization.EnsureTmpThaiSupport(mainTitleText);
        GameLocalization.EnsureTmpThaiSupport(mainSubtitleText);
        GameLocalization.EnsureTmpThaiSupport(ruleNoticeText);
        GameLocalization.EnsureTmpThaiSupport(statusErrorText);
        GameLocalization.EnsureTmpThaiSupport(createHeaderText);
        GameLocalization.EnsureTmpThaiSupport(previewHeroNameText);
        GameLocalization.EnsureTmpThaiSupport(previewHintText);
        GameLocalization.EnsureTmpThaiSupport(confirmCreateLabel);
        GameLocalization.EnsureTmpThaiSupport(backButtonLabel);

        if (slotWidgets != null)
        {
            for (int i = 0; i < slotWidgets.Length; i++)
            {
                GameLocalization.EnsureTmpThaiSupport(slotWidgets[i].slotHeaderText);
                GameLocalization.EnsureTmpThaiSupport(slotWidgets[i].profileNameText);
                GameLocalization.EnsureTmpThaiSupport(slotWidgets[i].characterClassText);
                GameLocalization.EnsureTmpThaiSupport(slotWidgets[i].statsText);
                GameLocalization.EnsureTmpThaiSupport(slotWidgets[i].badgeText);
                GameLocalization.EnsureTmpThaiSupport(slotWidgets[i].primaryButtonLabel);
                GameLocalization.EnsureTmpThaiSupport(slotWidgets[i].deleteButtonLabel);
            }
        }

        if (characterCards != null)
        {
            for (int i = 0; i < characterCards.Length; i++)
            {
                GameLocalization.EnsureTmpThaiSupport(characterCards[i].nameText);
                GameLocalization.EnsureTmpThaiSupport(characterCards[i].roleText);
                GameLocalization.EnsureTmpThaiSupport(characterCards[i].descriptionText);
                GameLocalization.EnsureTmpThaiSupport(characterCards[i].badgeText);
            }
        }
    }
}
