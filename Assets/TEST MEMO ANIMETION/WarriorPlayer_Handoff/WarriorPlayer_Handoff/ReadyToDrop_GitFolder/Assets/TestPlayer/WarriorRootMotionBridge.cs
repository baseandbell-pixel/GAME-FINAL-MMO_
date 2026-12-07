using UnityEngine;

/// <summary>
/// Attached directly to CharacterModel (same GameObject as Animator).
/// Intercepts Unity's OnAnimatorMove so Root Motion clips drive the parent CharacterController
/// without ever drifting or snapping CharacterModel away from Player.
/// </summary>
[RequireComponent(typeof(Animator))]
public class WarriorRootMotionBridge : MonoBehaviour
{
    [Header("References")]
    public WarriorPlayerController controller;
    public Animator animator;

    [Header("Root Motion Control")]
    [Tooltip("Enabled automatically by WarriorPlayerController during Root Motion attacks, skills, and hit reactions.")]
    public bool useRootMotion;

    [Tooltip("Optional root rotation forwarding (usually false since orientation is controlled by the FSM).")]
    public bool applyRootRotation;

    [Header("Local Alignment Lock")]
    [Tooltip("Keep CharacterModel.localPosition strictly locked at (0, lockedLocalY, 0) so zero drift occurs.")]
    public bool lockLocalPosition = true;

    public float lockedLocalY;

    private void Awake()
    {
        ResolveReferences();
        if (Mathf.Approximately(lockedLocalY, 0f))
        {
            lockedLocalY = transform.localPosition.y;
        }
    }

    private void OnEnable()
    {
        ResolveReferences();
    }

    private void ResolveReferences()
    {
        if (animator == null)
        {
            animator = GetComponent<Animator>();
        }

        if (controller == null)
        {
            controller = GetComponentInParent<WarriorPlayerController>();
        }
    }

    /// <summary>
    /// Called by SetupWarriorPlayer after aligning the model's feet to the CharacterController bottom.
    /// </summary>
    public void SetLockedLocalY(float localY)
    {
        lockedLocalY = localY;
        transform.localPosition = new Vector3(0f, lockedLocalY, 0f);
    }

    private void OnAnimatorMove()
    {
        if (animator == null)
        {
            return;
        }

        if (controller != null && useRootMotion)
        {
            Vector3 deltaPos = animator.deltaPosition;
            Quaternion deltaRot = applyRootRotation ? animator.deltaRotation : Quaternion.identity;
            controller.ApplyRootMotionDelta(deltaPos, deltaRot);
        }

        if (lockLocalPosition)
        {
            transform.localPosition = new Vector3(0f, lockedLocalY, 0f);
        }
    }
}
