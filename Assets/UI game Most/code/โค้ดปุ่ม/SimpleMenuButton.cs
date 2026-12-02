using UnityEngine;
using UnityEngine.EventSystems; // ใช้ตรวจจับเมาส์

public class SimpleMenuButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    public Animator animator;

    // เอาเมาส์มาชี้ -> เล่นท่า selected
    public void OnPointerEnter(PointerEventData eventData)
    {
        if (animator != null) animator.SetBool("selected", true);
    }

    // เอาเมาส์ออก -> กลับท่า deselected
    public void OnPointerExit(PointerEventData eventData)
    {
        if (animator != null) animator.SetBool("selected", false);
    }

    // กดเมาส์ค้าง -> เล่นท่า pressed
    public void OnPointerDown(PointerEventData eventData)
    {
        if (animator != null) animator.SetBool("pressed", true);
    }

    // ปล่อยเมาส์ -> กลับท่า selected และสั่งทำงาน
    public void OnPointerUp(PointerEventData eventData)
    {
        if (animator != null) animator.SetBool("pressed", false);
        Debug.Log("คลิกปุ่ม: " + gameObject.name);
    }
}
