using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class MonsterOverheadHPBar : MonoBehaviour
{
    [Header("UI References")]
    [SerializeField] private TMP_Text infoText;
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private Image hpFillImage;
    [SerializeField] private TMP_Text hpValueText;
    [SerializeField] private CanvasGroup canvasGroup;

    [Header("Display Settings")]
    [SerializeField] private bool billboardToCamera = true;
    [SerializeField] private float maxVisibleDistance = 35f;

    private Camera _cachedCam;

    private void LateUpdate()
    {
        if (!billboardToCamera) return;
        if (_cachedCam == null) _cachedCam = Camera.main;
        if (_cachedCam == null) return;

        transform.forward = _cachedCam.transform.forward;

        if (canvasGroup != null && maxVisibleDistance > 0f)
        {
            float sqrDist = (_cachedCam.transform.position - transform.position).sqrMagnitude;
            canvasGroup.alpha = sqrDist <= maxVisibleDistance * maxVisibleDistance ? 1f : 0f;
        }
    }

    public void SetMonsterInfo(string monsterName, int level, string monsterTag, int currentHp, int maxHp)
    {
        if (infoText != null)
            infoText.text = string.IsNullOrEmpty(monsterTag) ? $"Lv.{level}" : $"Lv.{level} • {monsterTag}";

        if (nameText != null)
            nameText.text = string.IsNullOrEmpty(monsterName) ? "Monster" : monsterName;

        UpdateHealth(currentHp, maxHp);
    }

    public void UpdateHealth(int currentHp, int maxHp)
    {
        int safeMax = Mathf.Max(1, maxHp);
        int safeCur = Mathf.Clamp(currentHp, 0, safeMax);

        if (hpFillImage != null)
            hpFillImage.fillAmount = safeCur / (float)safeMax;

        if (hpValueText != null)
            hpValueText.text = $"{safeCur:N0} / {safeMax:N0}";
    }

#if UNITY_EDITOR
    public void EditorBind(TMP_Text info, TMP_Text monsterName, Image hpFill, TMP_Text hpVal, CanvasGroup group)
    {
        infoText = info;
        nameText = monsterName;
        hpFillImage = hpFill;
        hpValueText = hpVal;
        canvasGroup = group;
    }
#endif
}