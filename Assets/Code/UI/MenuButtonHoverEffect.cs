using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

public class MenuButtonHoverEffect : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [Header("ตั้งค่าการเลื่อน")]
    public float slideOffsetX = 25f;     // ระยะเลื่อนไปทางขวาตอนชี้ (พิกเซล)
    public float slideSpeed = 12f;       // ความเร็วในการเลื่อน

    [Header("ตั้งค่ากรอบกระพริบ")]
    public float blinkSpeed = 6f;        // ความเร็วในการกระพริบของกรอบ
    [Range(0f, 1f)]
    public float minAlpha = 0.35f;       // ความจางต่ำสุดตอนกระพริบ
    [Range(0f, 1f)]
    public float maxAlpha = 1f;          // ความสว่างสูงสุดตอนกระพริบ

    private Image _frameImage;
    private RectTransform _rect;
    private Vector2 _originalPos;
    private bool _isHovered;

    void Awake()
    {
        _frameImage = GetComponent<Image>();
        _rect = GetComponent<RectTransform>();
        _originalPos = _rect.anchoredPosition;

        // ซ่อนกรอบพื้นหลังตอนเริ่มต้น (ให้เห็นเฉพาะตัวหนังสือ)
        SetFrameAlpha(0f);
    }

    void OnEnable()
    {
        _isHovered = false;
        if (_rect != null) _rect.anchoredPosition = _originalPos;
        SetFrameAlpha(0f);
    }

    void Update()
    {
        // เลื่อนตำแหน่งปุ่มแบบนุ่มนวล
        Vector2 targetPos = _isHovered
            ? _originalPos + new Vector2(slideOffsetX, 0f)
            : _originalPos;
        _rect.anchoredPosition = Vector2.Lerp(_rect.anchoredPosition, targetPos, Time.unscaledDeltaTime * slideSpeed);

        // จัดการความโปร่งใสและการกระพริบของกรอบ
        if (_isHovered)
        {
            float wave = (Mathf.Sin(Time.unscaledTime * blinkSpeed) + 1f) * 0.5f;
            float alpha = Mathf.Lerp(minAlpha, maxAlpha, wave);
            SetFrameAlpha(alpha);
        }
        else
        {
            SetFrameAlpha(0f);
        }
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        _isHovered = true;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        _isHovered = false;
    }

    private void SetFrameAlpha(float alpha)
    {
        if (_frameImage == null) return;
        Color c = _frameImage.color;
        c.a = alpha;
        _frameImage.color = c;
    }
}