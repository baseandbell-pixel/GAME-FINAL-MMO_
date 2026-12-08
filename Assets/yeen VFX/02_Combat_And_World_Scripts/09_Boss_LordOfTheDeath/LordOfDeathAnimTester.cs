using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Lightweight animation tester for Boss "Lord of the Death" (Humanoid Rig + Lord.controller).
/// Press 1-7 in Play Mode to preview every animation state cleanly.
/// </summary>
public class LordOfDeathAnimTester : MonoBehaviour
{
    public Animator animator;
    public bool enableKeyboardTest = true;
    public bool showHud = true;

    private float _currentSpeed;
    private bool _isDead;

    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int AttackHash = Animator.StringToHash("Attack");
    private static readonly int AttackIndexHash = Animator.StringToHash("AttackIndex");
    private static readonly int CastHash = Animator.StringToHash("Cast");
    private static readonly int ChargeHash = Animator.StringToHash("Charge");
    private static readonly int HitHash = Animator.StringToHash("Hit");
    private static readonly int DieHash = Animator.StringToHash("Die");

    private void Awake()
    {
        if (animator == null)
            animator = GetComponent<Animator>() ?? GetComponentInChildren<Animator>();
    }

    private void Update()
    {
        if (!enableKeyboardTest || animator == null) return;

        if (WasPressed(KeyCode.Alpha1))
        {
            _isDead = false;
            animator.SetInteger(AttackIndexHash, 0);
            animator.SetTrigger(AttackHash);
        }
        else if (WasPressed(KeyCode.Alpha2))
        {
            _isDead = false;
            animator.SetInteger(AttackIndexHash, 1);
            animator.SetTrigger(AttackHash);
        }
        else if (WasPressed(KeyCode.Alpha3))
        {
            _isDead = false;
            animator.SetTrigger(CastHash);
        }
        else if (WasPressed(KeyCode.Alpha4))
        {
            _isDead = false;
            animator.SetTrigger(ChargeHash);
        }
        else if (WasPressed(KeyCode.Alpha5))
        {
            _isDead = false;
            _currentSpeed = _currentSpeed < 0.2f ? 1.5f : (_currentSpeed < 3.0f ? 4.5f : 0f);
            animator.SetFloat(SpeedHash, _currentSpeed);
        }
        else if (WasPressed(KeyCode.Alpha6))
        {
            _isDead = false;
            animator.SetTrigger(HitHash);
        }
        else if (WasPressed(KeyCode.Alpha7))
        {
            _isDead = !_isDead;
            if (_isDead)
                animator.SetTrigger(DieHash);
            else
                animator.Play("Idle", 0, 0f);
        }
    }

#if UNITY_EDITOR
    private void OnGUI()
    {
        if (!showHud || animator == null) return;

        Rect r = new Rect(14f, 140f, 360f, 132f);
        GUI.color = new Color(0.08f, 0.06f, 0.12f, 0.80f);
        GUI.Box(r, GUIContent.none);
        GUI.color = Color.white;

        GUILayout.BeginArea(new Rect(r.x + 10f, r.y + 8f, r.width - 20f, r.height - 16f));
        GUIStyle title = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
        title.normal.textColor = new Color(0.75f, 0.62f, 1f);
        GUILayout.Label("[Lord of the Death] Humanoid Animation Tester", title);
        GUILayout.Label("1: Attack Melee  |  2: Attack1 (Heavy)  |  3: Casting Attack");
        GUILayout.Label("4: Charge -> Charge Attack  |  5: Idle/Walk/Run");
        GUILayout.Label("6: Hit  |  7: Dead / Revive");
        GUILayout.Label($"Current Move Speed: {_currentSpeed:F1}");
        GUILayout.EndArea();
    }
#endif

    private static bool WasPressed(KeyCode kc)
    {
        bool pressed = false;
#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            switch (kc)
            {
                case KeyCode.Alpha1: pressed = kb.digit1Key.wasPressedThisFrame; break;
                case KeyCode.Alpha2: pressed = kb.digit2Key.wasPressedThisFrame; break;
                case KeyCode.Alpha3: pressed = kb.digit3Key.wasPressedThisFrame; break;
                case KeyCode.Alpha4: pressed = kb.digit4Key.wasPressedThisFrame; break;
                case KeyCode.Alpha5: pressed = kb.digit5Key.wasPressedThisFrame; break;
                case KeyCode.Alpha6: pressed = kb.digit6Key.wasPressedThisFrame; break;
                case KeyCode.Alpha7: pressed = kb.digit7Key.wasPressedThisFrame; break;
            }
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (!pressed && Input.GetKeyDown(kc)) pressed = true;
#endif
        return pressed;
    }
}
