using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(Button))]
public class GreekButtonAnimator : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    [Header("1. ขนาดตอนเด้ง & กระพริบตอนชี้ค้าง")]
    public float hoverScale = 1.06f;      // ขยายใหญ่ขึ้นตอนชี้เมาส์
    public float pressedScale = 0.95f;    // ยุบเล็กลงตอนกดคลิก
    public float animSpeed = 14f;         // ความเร็วในการเด้ง
    public float pulseSpeed = 6f;         // ความเร็วในการกระพริบตอนชี้ค้าง
    [Range(0.1f, 1f)]
    public float minBlinkAlpha = 0.35f;   // ความสว่างต่ำสุดตอนกระพริบ

    [Header("2. กรอบปุ่ม (ลาก Object กรอบมาใส่ เช่น Bg)")]
    public GameObject borderObject;

    private Vector3 _baseScale;
    private Vector3 _targetScale;
    private Button _button;
    private Image _targetImage;
    private Color _baseImageColor;
    private bool _isHovered;
    private bool _isPressed;

    void Awake()
    {
        _baseScale = transform.localScale;
        _targetScale = _baseScale;
        _button = GetComponent<Button>();

        // หา Image จาก borderObject (Bg) ก่อน ถ้าไม่มีค่อยหาจากตัวปุ่มเอง
        if (borderObject != null)
            _targetImage = borderObject.GetComponent<Image>();
        if (_targetImage == null)
            _targetImage = GetComponent<Image>();

        if (_targetImage != null) _baseImageColor = _targetImage.color;

        SetBorderVisible(false);
    }

    void OnEnable()
    {
        _isHovered = false;
        _isPressed = false;
        transform.localScale = _baseScale;
        _targetScale = _baseScale;
        ResetColors();
        SetBorderVisible(false);
    }

    void Update()
    {
        transform.localScale = Vector3.Lerp(transform.localScale, _targetScale, Time.unscaledDeltaTime * animSpeed);

        if (_isHovered && !_isPressed)
        {
            float wave = (Mathf.Sin(Time.unscaledTime * pulseSpeed) + 1f) * 0.5f;
            float alphaFactor = Mathf.Lerp(minBlinkAlpha, 1f, wave);

            if (_targetImage != null)
            {
                Color c = _baseImageColor;
                c.a = _baseImageColor.a * alphaFactor;
                _targetImage.color = c;
            }
        }
        else
        {
            ResetColors();
        }
    }

    private void ResetColors()
    {
        if (_targetImage != null) _targetImage.color = _baseImageColor;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (_button != null && !_button.interactable) return;
        _isHovered = true;
        _targetScale = _baseScale * hoverScale;
        SetBorderVisible(true);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        _isHovered = false;
        _isPressed = false;
        _targetScale = _baseScale;
        SetBorderVisible(false);
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (_button != null && !_button.interactable) return;
        _isPressed = true;
        _targetScale = _baseScale * pressedScale;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (_button != null && !_button.interactable) return;
        _isPressed = false;
        _targetScale = _isHovered ? (_baseScale * hoverScale) : _baseScale;
    }

    private void SetBorderVisible(bool visible)
    {
        if (borderObject != null) borderObject.SetActive(visible);
    }
}