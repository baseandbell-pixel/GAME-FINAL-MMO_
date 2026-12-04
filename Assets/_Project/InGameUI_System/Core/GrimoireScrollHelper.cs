using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ตัวช่วยห่อ Container ของ Prefab UI ใดๆ ด้วย ScrollRect + RectMask2D + แถบสไลด์ Scrollbar สีทองเหลืองธีม Grimoire
/// เพื่อป้องกันรายการจำนวนมาก (เช่น เสาวาร์ป 10 จุด, รายชื่อผู้เล่น 10 คน, ข้อความยาว) ทะลุล้นกรอบหน้าจอ
/// โดยไม่กระทบ Reference เดิมใน Prefab และรองรับทั้งลูกกลิ้งเมาส์ + ลากแถบเลื่อน
/// </summary>
public static class GrimoireScrollHelper
{
    public static ScrollRect WrapVerticalScroll(Transform existingContent, float scrollbarWidth = 12f, float scrollSensitivity = 36f)
    {
        if (existingContent == null || existingContent.parent == null) return null;

        var existingScroll = existingContent.GetComponentInParent<ScrollRect>(true);
        if (existingScroll != null && existingScroll.content == existingContent)
            return existingScroll;

        var contentRt = existingContent as RectTransform;
        if (contentRt == null) return null;

        Transform originalParent = contentRt.parent;
        int siblingIdx = contentRt.GetSiblingIndex();

        // 1. สร้าง ScrollHost สืบทอดพิกัดและขนาดจาก Container เดิม 100%
        var hostGo = new GameObject(contentRt.name + "_ScrollView", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(ScrollRect));
        hostGo.transform.SetParent(originalParent, false);
        hostGo.transform.SetSiblingIndex(siblingIdx);

        var hostRt = (RectTransform)hostGo.transform;
        hostRt.anchorMin = contentRt.anchorMin;
        hostRt.anchorMax = contentRt.anchorMax;
        hostRt.pivot = contentRt.pivot;
        hostRt.anchoredPosition = contentRt.anchoredPosition;
        hostRt.sizeDelta = contentRt.sizeDelta;
        hostRt.offsetMin = contentRt.offsetMin;
        hostRt.offsetMax = contentRt.offsetMax;

        // พื้นใสรับ event เลื่อนลูกกลิ้งเมาส์แม้เมาส์อยู่บนช่องว่างระหว่างแถว
        var hostImg = hostGo.GetComponent<Image>();
        hostImg.color = new Color(0f, 0f, 0f, 0.004f);
        hostImg.raycastTarget = true;

        // 2. Viewport ใช้ RectMask2D (คมชัดและเบากว่า Stencil Mask) เว้นขอบขวาให้ Scrollbar
        var vpGo = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
        vpGo.transform.SetParent(hostRt, false);
        var vpRt = (RectTransform)vpGo.transform;
        vpRt.anchorMin = Vector2.zero;
        vpRt.anchorMax = Vector2.one;
        vpRt.offsetMin = Vector2.zero;
        vpRt.offsetMax = new Vector2(-(scrollbarWidth + 6f), 0f);

        // 3. ย้าย Content เดิมเข้าไปใน Viewport และปรับเป็น Top-Stretch + ContentSizeFitter
        contentRt.SetParent(vpRt, false);
        contentRt.anchorMin = new Vector2(0f, 1f);
        contentRt.anchorMax = new Vector2(1f, 1f);
        contentRt.pivot = new Vector2(0.5f, 1f);
        contentRt.anchoredPosition = Vector2.zero;
        contentRt.sizeDelta = new Vector2(0f, 0f);

        var vlg = contentRt.GetComponent<VerticalLayoutGroup>();
        if (vlg != null)
        {
            vlg.childForceExpandHeight = false;
        }
        var csf = contentRt.GetComponent<ContentSizeFitter>();
        if (csf == null) csf = contentRt.gameObject.AddComponent<ContentSizeFitter>();
        csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // 4. แถบสไลด์ Scrollbar สีทองเหลือง Grimoire ด้านขวา
        var sbGo = new GameObject("VerticalScrollbar", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Scrollbar));
        sbGo.transform.SetParent(hostRt, false);
        var sbRt = (RectTransform)sbGo.transform;
        sbRt.anchorMin = new Vector2(1f, 0f);
        sbRt.anchorMax = new Vector2(1f, 1f);
        sbRt.pivot = new Vector2(1f, 0.5f);
        sbRt.offsetMin = new Vector2(-scrollbarWidth, 4f);
        sbRt.offsetMax = new Vector2(0f, -4f);
        var trackImg = sbGo.GetComponent<Image>();
        UITheme.ApplySlicedStyle(trackImg, new Color(0.18f, 0.13f, 0.09f, 0.72f));

        var slidingArea = new GameObject("SlidingArea", typeof(RectTransform));
        slidingArea.transform.SetParent(sbRt, false);
        var saRt = (RectTransform)slidingArea.transform;
        saRt.anchorMin = Vector2.zero;
        saRt.anchorMax = Vector2.one;
        saRt.offsetMin = new Vector2(1f, 2f);
        saRt.offsetMax = new Vector2(-1f, -2f);

        var handleGo = new GameObject("Handle", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        handleGo.transform.SetParent(saRt, false);
        var hdlRt = (RectTransform)handleGo.transform;
        hdlRt.anchorMin = Vector2.zero;
        hdlRt.anchorMax = Vector2.one;
        hdlRt.offsetMin = Vector2.zero;
        hdlRt.offsetMax = Vector2.zero;
        var handleImg = handleGo.GetComponent<Image>();
        UITheme.ApplySlicedStyle(handleImg, GrimoireTheme.BrassGold);

        var scrollbar = sbGo.GetComponent<Scrollbar>();
        scrollbar.direction = Scrollbar.Direction.BottomToTop;
        scrollbar.handleRect = hdlRt;
        scrollbar.targetGraphic = handleImg;

        var sr = hostGo.GetComponent<ScrollRect>();
        sr.viewport = vpRt;
        sr.content = contentRt;
        sr.horizontal = false;
        sr.vertical = true;
        sr.movementType = ScrollRect.MovementType.Clamped;
        sr.scrollSensitivity = scrollSensitivity;
        sr.verticalScrollbar = scrollbar;
        sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

        return sr;
    }
}
