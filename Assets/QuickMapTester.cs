using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[RequireComponent(typeof(CharacterController))]
public class QuickMapTester : MonoBehaviour
{
    [Header("Movement Settings")]
    public float walkSpeed = 12f;
    public float sprintSpeed = 45f;
    public float jumpHeight = 3.5f;     // ความสูงเวลากระโดด
    public int maxJumps = 2;            // กระโดดได้ 2 จังหวะ (Double Jump)
    public float gravity = -28f;

    [Header("Mouse Look Settings")]
    public float mouseSensitivity = 0.15f;
    public Transform cameraTransform;

    private CharacterController controller;
    private float verticalVelocity;
    private float xRotation = 0f;
    private float groundedTimer = 0f;
    private int jumpCount = 0;
    private bool isFlying = false;      // กดปุ่ม F เพื่อสลับโหมดบินสำรวจแมพ

    void Start()
    {
        controller = GetComponent<CharacterController>();
        if (cameraTransform == null && Camera.main != null)
            cameraTransform = Camera.main.transform;

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void Update()
    {
        bool hasInput = false;
        bool escPressed = false;
        bool leftClickPressed = false;
        Vector2 mouseDelta = Vector2.zero;
        bool flyTogglePressed = false;
        float moveX = 0f;
        float moveZ = 0f;
        bool sprintHeld = false;
        bool spaceHeld = false;
        bool spacePressed = false;
        bool downHeld = false;

#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        if (kb == null || mouse == null) return;

        hasInput = true;
        escPressed = kb.escapeKey.wasPressedThisFrame;
        leftClickPressed = mouse.leftButton.wasPressedThisFrame;
        if (Cursor.lockState == CursorLockMode.Locked)
            mouseDelta = mouse.delta.ReadValue() * mouseSensitivity;

        flyTogglePressed = kb.fKey.wasPressedThisFrame;
        if (kb.aKey.isPressed) moveX -= 1f;
        if (kb.dKey.isPressed) moveX += 1f;
        if (kb.sKey.isPressed) moveZ -= 1f;
        if (kb.wKey.isPressed) moveZ += 1f;

        sprintHeld = kb.leftShiftKey.isPressed;
        spaceHeld = kb.spaceKey.isPressed;
        spacePressed = kb.spaceKey.wasPressedThisFrame;
        downHeld = kb.cKey.isPressed || kb.leftCtrlKey.isPressed;
#elif ENABLE_LEGACY_INPUT_MANAGER
        hasInput = true;
        escPressed = Input.GetKeyDown(KeyCode.Escape);
        leftClickPressed = Input.GetMouseButtonDown(0);
        if (Cursor.lockState == CursorLockMode.Locked)
            mouseDelta = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * (mouseSensitivity * 15f);

        flyTogglePressed = Input.GetKeyDown(KeyCode.F);
        if (Input.GetKey(KeyCode.A)) moveX -= 1f;
        if (Input.GetKey(KeyCode.D)) moveX += 1f;
        if (Input.GetKey(KeyCode.S)) moveZ -= 1f;
        if (Input.GetKey(KeyCode.W)) moveZ += 1f;

        sprintHeld = Input.GetKey(KeyCode.LeftShift);
        spaceHeld = Input.GetKey(KeyCode.Space);
        spacePressed = Input.GetKeyDown(KeyCode.Space);
        downHeld = Input.GetKey(KeyCode.C) || Input.GetKey(KeyCode.LeftControl);
#endif

        if (!hasInput) return;

        // กด Esc เพื่อปลดล็อกเมาส์ / คลิกซ้ายเพื่อล็อกเมาส์กลับ
        if (escPressed)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else if (leftClickPressed && Cursor.lockState != CursorLockMode.Locked)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        // 1. หันกล้องด้วยเมาส์
        if (Cursor.lockState == CursorLockMode.Locked)
        {
            xRotation -= mouseDelta.y;
            xRotation = Mathf.Clamp(xRotation, -85f, 85f);
            if (cameraTransform != null)
                cameraTransform.localRotation = Quaternion.Euler(xRotation, 0f, 0f);
            transform.Rotate(Vector3.up * mouseDelta.x);
        }

        // 2. กดปุ่ม F เพื่อสลับโหมดบิน (Fly Mode)
        if (flyTogglePressed)
        {
            isFlying = !isFlying;
            verticalVelocity = 0f;
        }

        // 3. รับค่าปุ่มเดิน W, A, S, D
        float currentSpeed = sprintHeld ? sprintSpeed : walkSpeed;
        Vector3 horizontalMove = (transform.right * moveX + transform.forward * moveZ).normalized * currentSpeed;

        // 4. คำนวณการกระโดด (Spacebar) และแรงโน้มถ่วง
        if (isFlying)
        {
            // โหมดบิน: กด Spacebar บินขึ้น, กด C หรือ Ctrl บินลง
            verticalVelocity = 0f;
            if (spaceHeld) verticalVelocity = currentSpeed * 0.6f;
            if (downHeld) verticalVelocity = -currentSpeed * 0.6f;
        }
        else
        {
            // เช็คพื้นด้วย Grounded Timer เพื่อให้กดกระโดดติดง่าย 100% แม้พื้นเอียง
            if (controller.isGrounded)
            {
                groundedTimer = 0.2f;
                jumpCount = 0;
                if (verticalVelocity < 0f)
                    verticalVelocity = -2.5f;
            }
            else
            {
                groundedTimer -= Time.deltaTime;
            }

            // กด Spacebar เพื่อกระโดด (รองรับทั้งกระโดดจากพื้น และกระโดดซ้ำกลางอากาศ)
            if (spacePressed && (groundedTimer > 0f || jumpCount < maxJumps))
            {
                verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
                groundedTimer = 0f;
                jumpCount++;
            }

            verticalVelocity += gravity * Time.deltaTime;
        }

        // 5. รวมการเคลื่อนที่แนวราบและแนวดิ่งในคำสั่ง Move เดียว (ทำให้ isGrounded แม่นยำ!)
        Vector3 finalMove = horizontalMove + Vector3.up * verticalVelocity;
        controller.Move(finalMove * Time.deltaTime);
    }
}