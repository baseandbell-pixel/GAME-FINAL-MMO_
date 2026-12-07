using System;
using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[RequireComponent(typeof(CharacterController))]
public class WarriorPlayerController : MonoBehaviour
{
    public enum WarriorState
    {
        Locomotion,
        Jump,
        LightAttack,
        HeavyAttack,
        Skill,
        Guard,
        GuardHit,
        Hit,
        Emote
    }

    [Serializable]
    public struct KeybindEntry
    {
        public string key;
        public string label;
    }

    [Header("References")]
    public Animator animator;
    public Transform modelTransform;
    public Transform cameraTransform;
    public WarriorRootMotionBridge rootMotionBridge;
    public Renderer[] weaponRenderers;

    [Header("Movement Settings")]
    public float walkSpeed = 2.4f;
    public float runSpeed = 5.6f;
    public float sprintSpeed = 8.8f;
    public float guardWalkSpeed = 2.1f;
    public float airControlMultiplier = 0.65f;
    public float rotationSpeed = 12f;
    public float speedDampTime = 0.12f;

    [Header("Jump & Gravity (Matched to OneHand_Up_Jump_B)")]
    public float jumpForce = 7.6f;
    public float gravity = -24f;
    public float minJumpAirTime = 0.20f;
    public float coyoteTime = 0.10f;
    public float groundProbeExtra = 0.12f;
    public LayerMask groundLayers = ~0;

    [Header("Third-Person Orbit Camera")]
    public float cameraTargetHeight = 1.45f;
    public float cameraDistance = 4.5f;
    public float cameraMinDistance = 2.2f;
    public float cameraMaxDistance = 9.0f;
    public float cameraZoomSpeed = 1.2f;
    public float mouseSensitivity = 0.16f;
    public float minPitch = -25f;
    public float maxPitch = 70f;
    public float cameraCollisionRadius = 0.25f;
    public float cameraCollisionBuffer = 0.12f;
    public LayerMask cameraCollisionMask = ~0;

    [Header("Combat Timing (Normalized Clip Progress)")]
    public float attackTurnDuration = 0.12f;
    public float comboBufferStart = 0.30f;
    public float comboBufferEnd = 0.92f;
    public float comboChainTime = 0.58f;
    public float attackMoveCancelTime = 0.78f;
    public float attackGuardCancelTime = 0.75f;
    public float guardLayerBlendSpeed = 10f;

    [Header("Mapped Capabilities (Auto-Populated by Setup Tool)")]
    public float jumpDuration = 1.33f;
    public int lightAttackCount = 3;
    public float[] lightAttackDurations = new float[] { 2.29f, 2.41f, 1.89f };
    public int heavyAttackCount = 3;
    public float[] heavyAttackDurations = new float[] { 2.88f, 2.12f, 2.12f };
    public bool hasOverheadSkill = true;
    public float overheadSkillDuration = 1.97f;
    public bool hasChargeSkill = true;
    public float chargeSkillDuration = 2.27f;
    public bool hasGuardClip = true;
    public bool hasGuardHitClip = true;
    public float guardHitDuration = 0.80f;
    public bool hasUpperBodyGuardLayer = true;
    public int hitReactionCount = 2;
    public float[] hitReactionDurations = new float[] { 1.93f, 0.57f };
    public bool hasActionEmote = true;
    public float actionEmoteDuration = 4.00f;
    public bool hasDialogueEmote = true;
    public float dialogueEmoteDuration = 3.33f;
    public List<KeybindEntry> mappedKeybinds = new List<KeybindEntry>();

    [Header("HUD Overlay")]
    public bool showControlsOverlay = true;

    // Exact Animator parameter & state hashes (driven directly via CrossFadeInFixedTime)
    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int LocomotionHash = Animator.StringToHash("Locomotion");
    private static readonly int JumpHash = Animator.StringToHash("Jump");
    private static readonly int GuardIdleHash = Animator.StringToHash("Guard_Idle");
    private static readonly int GuardHitHash = Animator.StringToHash("Guard_Hit");
    private static readonly int SkillOverheadHash = Animator.StringToHash("Skill_Overhead");
    private static readonly int SkillChargeHash = Animator.StringToHash("Skill_Charge");
    private static readonly int EmoteActionHash = Animator.StringToHash("Emote_Action");
    private static readonly int EmoteDialogueHash = Animator.StringToHash("Emote_Dialogue");

    private static readonly int[] LightAttackHashes =
    {
        Animator.StringToHash("Attack_A_1"),
        Animator.StringToHash("Attack_A_2"),
        Animator.StringToHash("Attack_A_3")
    };

    private static readonly int[] HeavyAttackHashes =
    {
        Animator.StringToHash("Attack_B_1"),
        Animator.StringToHash("Attack_B_2"),
        Animator.StringToHash("Attack_B_3")
    };

    private static readonly int[] HitReactionHashes =
    {
        Animator.StringToHash("Hit_1"),
        Animator.StringToHash("Hit_2")
    };

    private const int BaseLayerIndex = 0;
    private const int GuardUpperLayerIndex = 1;

    private CharacterController controller;
    private WarriorState currentState = WarriorState.Locomotion;

    // Active animation state tracking
    private int activeStateHash;
    private float activeStateFallbackDuration = 1f;
    private float stateElapsed;
    private bool useRootMotionThisState;
    private bool rootMotionMovedThisFrame;
    private float lastDeltaTime = 0.016f;

    // Locomotion & Jump state
    private bool walkToggle;
    private float verticalVelocity;
    private bool isGrounded = true;
    private float coyoteTimer;
    private bool hasJumpedThisAirborne;
    private float jumpLockoutTimer;
    private Vector3 airHorizontalVelocity;

    // Combat combo & guard state
    private int currentComboIndex; // 0-based
    private bool bufferedLight;
    private bool bufferedHeavy;
    private bool isGuardWalking;
    private float currentGuardLayerWeight;
    private float targetGuardLayerWeight;
    private int nextHitIndex;
    private bool weaponsCurrentlyVisible = true;

    // Camera state
    private float cameraYaw;
    private float cameraPitch = 14f;
    private float currentCameraDistance;

    // OnGUI cache
    private Texture2D panelBgTex;
    private Texture2D accentBarTex;
    private GUIStyle panelStyle;
    private GUIStyle headerStyle;
    private GUIStyle statusStyle;
    private GUIStyle keyStyle;
    private GUIStyle descStyle;

    // Zero-alloc raycast buffer
    private readonly RaycastHit[] raycastBuffer = new RaycastHit[16];

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        AutoResolveReferences();
        currentCameraDistance = Mathf.Clamp(cameraDistance, cameraMinDistance, cameraMaxDistance);
    }

    private void Start()
    {
        AutoResolveReferences();

        if (cameraTransform != null)
        {
            Vector3 flatFwd = cameraTransform.forward;
            flatFwd.y = 0f;
            if (flatFwd.sqrMagnitude > 0.001f)
            {
                cameraYaw = Quaternion.LookRotation(flatFwd.normalized, Vector3.up).eulerAngles.y;
            }
            else if (modelTransform != null)
            {
                cameraYaw = modelTransform.eulerAngles.y;
            }
        }
        else if (modelTransform != null)
        {
            cameraYaw = modelTransform.eulerAngles.y;
        }

        currentCameraDistance = Mathf.Clamp(cameraDistance, cameraMinDistance, cameraMaxDistance);

        if (animator != null)
        {
            // Root motion is strictly intercepted by WarriorRootMotionBridge.OnAnimatorMove()
            animator.applyRootMotion = rootMotionBridge != null;
            animator.SetFloat(SpeedHash, 0f);
            if (animator.layerCount > GuardUpperLayerIndex)
            {
                animator.SetLayerWeight(GuardUpperLayerIndex, 0f);
            }
        }

        if (rootMotionBridge != null)
        {
            rootMotionBridge.controller = this;
            rootMotionBridge.useRootMotion = false;
        }

        SetWeaponsVisible(true);
        LockCursor(true);
        UpdateGroundState(0f);
    }

    private void OnDisable()
    {
        SetWeaponsVisible(true);
        if (rootMotionBridge != null)
        {
            rootMotionBridge.useRootMotion = false;
        }
    }

    private void OnDestroy()
    {
        if (panelBgTex != null) Destroy(panelBgTex);
        if (accentBarTex != null) Destroy(accentBarTex);
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0.00001f)
        {
            return;
        }

        lastDeltaTime = dt;
        rootMotionMovedThisFrame = false;

        InputFrame input = ReadInput();

        // Cursor lock & HUD toggle
        if (input.escPressed)
        {
            LockCursor(false);
        }
        else if (input.leftClickPressed && Cursor.lockState != CursorLockMode.Locked)
        {
            LockCursor(true);
            input.leftClickPressed = false;
        }

        if (input.tabPressed)
        {
            showControlsOverlay = !showControlsOverlay;
        }

        if (input.altPressed)
        {
            walkToggle = !walkToggle;
        }

        // Camera orbit & zoom input
        if (Cursor.lockState == CursorLockMode.Locked)
        {
            cameraYaw += input.mouseDelta.x;
            cameraPitch = Mathf.Clamp(cameraPitch - input.mouseDelta.y, minPitch, maxPitch);
        }

        if (Mathf.Abs(input.scrollDelta) > 0.001f)
        {
            cameraDistance = Mathf.Clamp(cameraDistance - input.scrollDelta * cameraZoomSpeed, cameraMinDistance, cameraMaxDistance);
        }

        if (jumpLockoutTimer > 0f)
        {
            jumpLockoutTimer -= dt;
        }

        // Update ground detection
        UpdateGroundState(dt);

        Vector3 moveDir = ComputeCameraRelativeMoveDir(input.moveX, input.moveZ);
        bool hasMoveInput = moveDir.sqrMagnitude > 0.01f;

        // Global Hit reaction test hotkey (X)
        if (input.hitPressed && hitReactionCount > 0 && currentState != WarriorState.Jump)
        {
            EnterHitReaction();
        }

        // Run active FSM state
        Vector3 horizontalMoveVel = Vector3.zero;
        float targetSpeedParam = 0f;

        switch (currentState)
        {
            case WarriorState.Locomotion:
                UpdateLocomotion(dt, input, moveDir, hasMoveInput, out horizontalMoveVel, out targetSpeedParam);
                break;

            case WarriorState.Jump:
                UpdateJump(dt, moveDir, hasMoveInput, out horizontalMoveVel, out targetSpeedParam);
                break;

            case WarriorState.LightAttack:
                UpdateAttackState(dt, input, moveDir, hasMoveInput, isHeavy: false);
                break;

            case WarriorState.HeavyAttack:
                UpdateAttackState(dt, input, moveDir, hasMoveInput, isHeavy: true);
                break;

            case WarriorState.Skill:
                UpdateSkillState(dt, input, moveDir, hasMoveInput);
                break;

            case WarriorState.Guard:
                UpdateGuardState(dt, input, moveDir, hasMoveInput, out horizontalMoveVel, out targetSpeedParam);
                break;

            case WarriorState.GuardHit:
                UpdateGuardHitState(dt, input);
                break;

            case WarriorState.Hit:
                UpdateHitState(dt, moveDir, hasMoveInput);
                break;

            case WarriorState.Emote:
                UpdateEmoteState(dt, input, moveDir, hasMoveInput);
                break;
        }

        // Sync Root Motion Bridge enable flag
        if (rootMotionBridge != null)
        {
            rootMotionBridge.useRootMotion = useRootMotionThisState;
        }

        // Smoothly drive 1D Locomotion Blend Tree parameter with 0.12s damp
        if (animator != null && animator.isInitialized)
        {
            animator.SetFloat(SpeedHash, targetSpeedParam, speedDampTime, dt);
            if (targetSpeedParam < 0.001f && animator.GetFloat(SpeedHash) < 0.005f)
            {
                animator.SetFloat(SpeedHash, 0f);
            }

            // Smoothly blend Upper-Body Guard Layer weight (used during Guard Walk)
            if (animator.layerCount > GuardUpperLayerIndex)
            {
                currentGuardLayerWeight = Mathf.MoveTowards(
                    currentGuardLayerWeight,
                    targetGuardLayerWeight,
                    guardLayerBlendSpeed * dt);
                animator.SetLayerWeight(GuardUpperLayerIndex, currentGuardLayerWeight);
            }
        }

        // Update gravity
        if (isGrounded && verticalVelocity < 0f && jumpLockoutTimer <= 0f)
        {
            verticalVelocity = -2.5f;
        }
        else
        {
            verticalVelocity += gravity * dt;
            if (verticalVelocity < -45f) verticalVelocity = -45f;
        }

        // When NOT using Root Motion, move CharacterController directly here.
        // When using Root Motion, WarriorRootMotionBridge.OnAnimatorMove() calls ApplyRootMotionDelta() right after Animator updates.
        if (!useRootMotionThisState)
        {
            ExecuteControllerMove(horizontalMoveVel * dt);
        }
    }

    private void LateUpdate()
    {
        // Safety fallback in case Animator was disabled/skipped while in a Root Motion state
        if (useRootMotionThisState && !rootMotionMovedThisFrame && lastDeltaTime > 0.00001f)
        {
            ExecuteControllerMove(Vector3.zero);
        }

        UpdateOrbitCamera(Time.deltaTime);
    }

    /// <summary>
    /// Called from WarriorRootMotionBridge.OnAnimatorMove() during Root Motion states (Attacks, Skills, GuardHit, Hit).
    /// Applies horizontal animator.deltaPosition cleanly to the parent CharacterController alongside gravity.
    /// </summary>
    public void ApplyRootMotionDelta(Vector3 animatorDeltaPosition, Quaternion animatorDeltaRotation)
    {
        if (!useRootMotionThisState || controller == null || !controller.enabled)
        {
            return;
        }

        Vector3 horizontalDelta = new Vector3(animatorDeltaPosition.x, 0f, animatorDeltaPosition.z);
        ExecuteControllerMove(horizontalDelta);
        rootMotionMovedThisFrame = true;

        if (modelTransform != null && modelTransform != transform && animatorDeltaRotation != Quaternion.identity)
        {
            Vector3 euler = animatorDeltaRotation.eulerAngles;
            modelTransform.Rotate(0f, euler.y, 0f, Space.World);
        }
    }

    private void ExecuteControllerMove(Vector3 horizontalWorldDelta)
    {
        Vector3 totalDelta = horizontalWorldDelta + Vector3.up * (verticalVelocity * lastDeltaTime);
        controller.Move(totalDelta);

        if (jumpLockoutTimer <= 0f)
        {
            bool groundedAfter = CheckGroundedNow();
            if (groundedAfter && verticalVelocity <= 0.25f)
            {
                isGrounded = true;
                coyoteTimer = coyoteTime;
                hasJumpedThisAirborne = false;
            }
        }
    }

    // =========================================================================
    // FSM State Entries & Updates
    // =========================================================================

    private void EnterLocomotion(float blendDuration)
    {
        currentState = WarriorState.Locomotion;
        activeStateHash = LocomotionHash;
        stateElapsed = 0f;
        useRootMotionThisState = false;
        isGuardWalking = false;
        targetGuardLayerWeight = 0f;
        bufferedLight = false;
        bufferedHeavy = false;
        SetWeaponsVisible(true);

        CrossFadeBase(LocomotionHash, blendDuration);
    }

    private void UpdateLocomotion(
        float dt,
        InputFrame input,
        Vector3 moveDir,
        bool hasMoveInput,
        out Vector3 horizontalVel,
        out float targetSpeedParam)
    {
        horizontalVel = Vector3.zero;
        targetSpeedParam = 0f;
        targetGuardLayerWeight = 0f;
        useRootMotionThisState = false;

        // Grounded combat / guard / skill / emote transitions
        if (isGrounded)
        {
            // Shield Guard (RMB Hold)
            if (input.guardHeld && hasGuardClip)
            {
                EnterGuard(hasMoveInput);
                return;
            }

            // Heavy Attack Combo (Q or Shift + LMB)
            bool wantsHeavy = input.heavyPressed || (input.sprintHeld && input.leftClickPressed);
            if (wantsHeavy && heavyAttackCount > 0)
            {
                EnterAttack(isHeavy: true, comboIndex: 0, moveDir: moveDir, blendDuration: 0.10f);
                return;
            }

            // Light Attack Combo (LMB)
            if (input.leftClickPressed && lightAttackCount > 0)
            {
                EnterAttack(isHeavy: false, comboIndex: 0, moveDir: moveDir, blendDuration: 0.08f);
                return;
            }

            // Warrior Skills (1 = Overhead Slam, 2 = Charge Slash)
            if (input.skill1Pressed && hasOverheadSkill)
            {
                EnterSkill(SkillOverheadHash, overheadSkillDuration, moveDir);
                return;
            }

            if (input.skill2Pressed && hasChargeSkill)
            {
                EnterSkill(SkillChargeHash, chargeSkillDuration, moveDir);
                return;
            }

            // Unarmed Emotes (3 = Action_A, 4 = Dialogue) — hides Sword & Shield
            if (input.emote3Pressed && hasActionEmote)
            {
                EnterEmote(EmoteActionHash, actionEmoteDuration);
                return;
            }

            if (input.emote4Pressed && hasDialogueEmote)
            {
                EnterEmote(EmoteDialogueHash, dialogueEmoteDuration);
                return;
            }
        }

        // Clean Single-Clip Jump (NO double jump)
        if (input.jumpPressed && !hasJumpedThisAirborne && coyoteTimer > 0f)
        {
            EnterJump(moveDir, hasMoveInput, input.sprintHeld);
            horizontalVel = airHorizontalVelocity;
            return;
        }

        // Smooth camera-relative movement & character Slerp rotation
        if (hasMoveInput)
        {
            float moveSpeed;
            if (input.sprintHeld && !walkToggle)
            {
                moveSpeed = sprintSpeed;
                targetSpeedParam = 1.5f;
            }
            else if (walkToggle)
            {
                moveSpeed = walkSpeed;
                targetSpeedParam = 0.5f;
            }
            else
            {
                moveSpeed = runSpeed;
                targetSpeedParam = 1.0f;
            }

            if (isGrounded)
            {
                horizontalVel = moveDir * moveSpeed;
                airHorizontalVelocity = horizontalVel;
            }
            else
            {
                Vector3 desiredAir = moveDir * moveSpeed;
                airHorizontalVelocity = Vector3.Lerp(airHorizontalVelocity, desiredAir, 1f - Mathf.Exp(-6f * airControlMultiplier * dt));
                horizontalVel = airHorizontalVelocity;
            }

            RotateModelToward(moveDir, dt, rotationSpeed);
        }
        else
        {
            if (isGrounded)
            {
                airHorizontalVelocity = Vector3.zero;
            }
            else
            {
                airHorizontalVelocity = Vector3.Lerp(airHorizontalVelocity, Vector3.zero, 1f - Mathf.Exp(-2f * dt));
                horizontalVel = airHorizontalVelocity;
            }
        }
    }

    private void EnterJump(Vector3 moveDir, bool hasMoveInput, bool sprintHeld)
    {
        currentState = WarriorState.Jump;
        activeStateHash = JumpHash;
        activeStateFallbackDuration = jumpDuration > 0.1f ? jumpDuration : 1.33f;
        stateElapsed = 0f;
        useRootMotionThisState = false;
        targetGuardLayerWeight = 0f;
        SetWeaponsVisible(true);

        verticalVelocity = jumpForce;
        hasJumpedThisAirborne = true;
        coyoteTimer = 0f;
        isGrounded = false;
        jumpLockoutTimer = minJumpAirTime;

        if (hasMoveInput)
        {
            float baseSpeed = sprintHeld && !walkToggle ? sprintSpeed : (walkToggle ? walkSpeed : runSpeed);
            airHorizontalVelocity = moveDir * baseSpeed;
        }

        CrossFadeBase(JumpHash, 0.08f);
    }

    private void UpdateJump(
        float dt,
        Vector3 moveDir,
        bool hasMoveInput,
        out Vector3 horizontalVel,
        out float targetSpeedParam)
    {
        stateElapsed += dt;
        targetSpeedParam = hasMoveInput ? (walkToggle ? 0.5f : 1.0f) : 0f;

        // Smooth horizontal air control while airborne
        if (hasMoveInput)
        {
            float targetAirSpeed = walkToggle ? walkSpeed : runSpeed;
            Vector3 desired = moveDir * targetAirSpeed;
            airHorizontalVelocity = Vector3.Lerp(airHorizontalVelocity, desired, 1f - Mathf.Exp(-6f * airControlMultiplier * dt));
            RotateModelToward(moveDir, dt, rotationSpeed * 0.55f);
        }
        else
        {
            airHorizontalVelocity = Vector3.Lerp(airHorizontalVelocity, Vector3.zero, 1f - Mathf.Exp(-1.8f * dt));
        }

        horizontalVel = airHorizontalVelocity;

        float normTime = GetTrackedNormalizedTime(JumpHash, activeStateFallbackDuration);

        // Smooth blend (0.14s) back to Locomotion once grounded after min air time or clip end
        if (isGrounded && (stateElapsed >= minJumpAirTime || normTime >= 0.95f))
        {
            EnterLocomotion(0.14f);
        }
    }

    private void EnterAttack(bool isHeavy, int comboIndex, Vector3 moveDir, float blendDuration)
    {
        int[] hashes = isHeavy ? HeavyAttackHashes : LightAttackHashes;
        float[] durations = isHeavy ? heavyAttackDurations : lightAttackDurations;
        int maxCount = isHeavy ? Mathf.Min(heavyAttackCount, hashes.Length) : Mathf.Min(lightAttackCount, hashes.Length);
        if (maxCount <= 0)
        {
            EnterLocomotion(0.12f);
            return;
        }

        currentComboIndex = Mathf.Clamp(comboIndex, 0, maxCount - 1);
        currentState = isHeavy ? WarriorState.HeavyAttack : WarriorState.LightAttack;
        activeStateHash = hashes[currentComboIndex];
        activeStateFallbackDuration = GetArrayValue(durations, currentComboIndex, 2.0f);
        stateElapsed = 0f;
        bufferedLight = false;
        bufferedHeavy = false;
        useRootMotionThisState = true;
        targetGuardLayerWeight = 0f;
        isGuardWalking = false;
        SetWeaponsVisible(true);

        // Initial orientation toward input or camera forward
        Vector3 aimDir = ResolveCombatAimDir(moveDir);
        RotateModelToward(aimDir, 0.05f, rotationSpeed * 2.2f);

        CrossFadeBase(activeStateHash, blendDuration);
    }

    private void UpdateAttackState(
        float dt,
        InputFrame input,
        Vector3 moveDir,
        bool hasMoveInput,
        bool isHeavy)
    {
        stateElapsed += dt;
        float normTime = GetTrackedNormalizedTime(activeStateHash, activeStateFallbackDuration);

        // Allow smooth face-to-input/camera turn during the first 0.12s of each swing
        if (stateElapsed <= attackTurnDuration)
        {
            RotateModelToward(ResolveCombatAimDir(moveDir), dt, rotationSpeed * 1.8f);
        }

        // Input buffering during 0.30..0.92 normalized time
        if (normTime >= comboBufferStart && normTime <= comboBufferEnd)
        {
            if (input.heavyPressed || (input.sprintHeld && input.leftClickPressed))
            {
                bufferedHeavy = true;
            }
            else if (input.leftClickPressed)
            {
                bufferedLight = true;
            }
        }

        // Seamless chain at normalizedTime >= 0.58f via CrossFadeInFixedTime(nextHash, 0.10f)
        if (normTime >= comboChainTime)
        {
            if (isHeavy)
            {
                if (bufferedHeavy && currentComboIndex + 1 < heavyAttackCount)
                {
                    EnterAttack(isHeavy: true, comboIndex: currentComboIndex + 1, moveDir: moveDir, blendDuration: 0.10f);
                    return;
                }
            }
            else
            {
                if (bufferedHeavy && heavyAttackCount > 0)
                {
                    EnterAttack(isHeavy: true, comboIndex: 0, moveDir: moveDir, blendDuration: 0.10f);
                    return;
                }

                if (bufferedLight && currentComboIndex + 1 < lightAttackCount)
                {
                    EnterAttack(isHeavy: false, comboIndex: currentComboIndex + 1, moveDir: moveDir, blendDuration: 0.10f);
                    return;
                }
            }
        }

        // Guard cancel late recovery
        if (normTime >= attackGuardCancelTime && input.guardHeld && hasGuardClip)
        {
            EnterGuard(hasMoveInput);
            return;
        }

        // Early Move Cancel when WASD pressed at normalizedTime >= 0.78f
        if (normTime >= attackMoveCancelTime && hasMoveInput)
        {
            EnterLocomotion(0.16f);
            return;
        }

        // Natural clip finish
        if (normTime >= 0.94f)
        {
            EnterLocomotion(0.16f);
        }
    }

    private void EnterSkill(int stateHash, float duration, Vector3 moveDir)
    {
        currentState = WarriorState.Skill;
        activeStateHash = stateHash;
        activeStateFallbackDuration = duration;
        stateElapsed = 0f;
        bufferedLight = false;
        bufferedHeavy = false;
        useRootMotionThisState = true;
        targetGuardLayerWeight = 0f;
        isGuardWalking = false;
        SetWeaponsVisible(true);

        RotateModelToward(ResolveCombatAimDir(moveDir), 0.05f, rotationSpeed * 2.2f);
        CrossFadeBase(stateHash, 0.10f);
    }

    private void UpdateSkillState(float dt, InputFrame input, Vector3 moveDir, bool hasMoveInput)
    {
        stateElapsed += dt;
        float normTime = GetTrackedNormalizedTime(activeStateHash, activeStateFallbackDuration);

        if (stateElapsed <= attackTurnDuration)
        {
            RotateModelToward(ResolveCombatAimDir(moveDir), dt, rotationSpeed * 1.8f);
        }

        if (normTime >= attackGuardCancelTime && input.guardHeld && hasGuardClip)
        {
            EnterGuard(hasMoveInput);
            return;
        }

        if (normTime >= attackMoveCancelTime && hasMoveInput)
        {
            EnterLocomotion(0.16f);
            return;
        }

        if (normTime >= 0.94f)
        {
            EnterLocomotion(0.16f);
        }
    }

    private void EnterGuard(bool movingNow)
    {
        currentState = WarriorState.Guard;
        stateElapsed = 0f;
        useRootMotionThisState = false;
        SetWeaponsVisible(true);

        bool canGuardWalk = hasUpperBodyGuardLayer && animator != null && animator.layerCount > GuardUpperLayerIndex;
        if (movingNow && canGuardWalk)
        {
            isGuardWalking = true;
            activeStateHash = LocomotionHash;
            targetGuardLayerWeight = 1f;
            CrossFadeBase(LocomotionHash, 0.12f);
        }
        else
        {
            isGuardWalking = false;
            activeStateHash = GuardIdleHash;
            targetGuardLayerWeight = 0f;
            CrossFadeBase(GuardIdleHash, 0.12f);
        }
    }

    private void UpdateGuardState(
        float dt,
        InputFrame input,
        Vector3 moveDir,
        bool hasMoveInput,
        out Vector3 horizontalVel,
        out float targetSpeedParam)
    {
        horizontalVel = Vector3.zero;
        targetSpeedParam = 0f;
        stateElapsed += dt;

        // Release RMB or leave ground -> smoothly return to Locomotion
        if (!input.guardHeld || !isGrounded)
        {
            EnterLocomotion(0.14f);
            return;
        }

        // Guard Hit test (G while guarding)
        if (input.guardHitPressed && hasGuardHitClip)
        {
            EnterGuardHit();
            return;
        }

        // Counter-attack straight out of Guard
        if ((input.heavyPressed || (input.sprintHeld && input.leftClickPressed)) && heavyAttackCount > 0)
        {
            EnterAttack(isHeavy: true, comboIndex: 0, moveDir: moveDir, blendDuration: 0.10f);
            return;
        }

        if (input.leftClickPressed && lightAttackCount > 0)
        {
            EnterAttack(isHeavy: false, comboIndex: 0, moveDir: moveDir, blendDuration: 0.08f);
            return;
        }

        // Always keep shield aimed toward camera forward while guarding
        RotateModelToward(GetCameraFlatForward(), dt, rotationSpeed * 1.15f);

        // Clean Guard Walk using Upper-Body AvatarMask Layer 1 over Base Layer Walk
        bool canGuardWalk = hasUpperBodyGuardLayer && animator != null && animator.layerCount > GuardUpperLayerIndex;
        if (canGuardWalk && hasMoveInput)
        {
            if (!isGuardWalking)
            {
                isGuardWalking = true;
                activeStateHash = LocomotionHash;
                CrossFadeBase(LocomotionHash, 0.14f);
            }

            targetGuardLayerWeight = 1f;
            horizontalVel = moveDir * guardWalkSpeed;
            targetSpeedParam = 0.5f;
        }
        else
        {
            if (isGuardWalking)
            {
                isGuardWalking = false;
                activeStateHash = GuardIdleHash;
                CrossFadeBase(GuardIdleHash, 0.14f);
            }

            targetGuardLayerWeight = 0f;
        }
    }

    private void EnterGuardHit()
    {
        currentState = WarriorState.GuardHit;
        activeStateHash = GuardHitHash;
        activeStateFallbackDuration = guardHitDuration;
        stateElapsed = 0f;
        useRootMotionThisState = true;
        isGuardWalking = false;
        targetGuardLayerWeight = 0f;
        SetWeaponsVisible(true);

        if (animator != null && animator.layerCount > GuardUpperLayerIndex)
        {
            currentGuardLayerWeight = 0f;
            animator.SetLayerWeight(GuardUpperLayerIndex, 0f);
        }

        CrossFadeBase(GuardHitHash, 0.05f);
    }

    private void UpdateGuardHitState(float dt, InputFrame input)
    {
        stateElapsed += dt;
        float normTime = GetTrackedNormalizedTime(GuardHitHash, activeStateFallbackDuration);

        if (normTime >= 0.90f)
        {
            if (input.guardHeld && hasGuardClip)
            {
                currentState = WarriorState.Guard;
                activeStateHash = GuardIdleHash;
                stateElapsed = 0f;
                useRootMotionThisState = false;
                isGuardWalking = false;
                targetGuardLayerWeight = 0f;
                CrossFadeBase(GuardIdleHash, 0.15f);
            }
            else
            {
                EnterLocomotion(0.15f);
            }
        }
    }

    private void EnterHitReaction()
    {
        int maxCount = Mathf.Min(hitReactionCount, HitReactionHashes.Length);
        if (maxCount <= 0)
        {
            return;
        }

        int idx = nextHitIndex % maxCount;
        nextHitIndex = (nextHitIndex + 1) % maxCount;

        currentState = WarriorState.Hit;
        activeStateHash = HitReactionHashes[idx];
        activeStateFallbackDuration = GetArrayValue(hitReactionDurations, idx, 1.0f);
        stateElapsed = 0f;
        useRootMotionThisState = true;
        isGuardWalking = false;
        targetGuardLayerWeight = 0f;
        SetWeaponsVisible(true);

        if (animator != null && animator.layerCount > GuardUpperLayerIndex)
        {
            currentGuardLayerWeight = 0f;
            animator.SetLayerWeight(GuardUpperLayerIndex, 0f);
        }

        CrossFadeBase(activeStateHash, 0.06f);
    }

    private void UpdateHitState(float dt, Vector3 moveDir, bool hasMoveInput)
    {
        stateElapsed += dt;
        float normTime = GetTrackedNormalizedTime(activeStateHash, activeStateFallbackDuration);

        if (normTime >= 0.80f && hasMoveInput)
        {
            EnterLocomotion(0.16f);
            return;
        }

        if (normTime >= 0.94f)
        {
            EnterLocomotion(0.16f);
        }
    }

    private void EnterEmote(int emoteHash, float duration)
    {
        currentState = WarriorState.Emote;
        activeStateHash = emoteHash;
        activeStateFallbackDuration = duration;
        stateElapsed = 0f;
        useRootMotionThisState = false;
        isGuardWalking = false;
        targetGuardLayerWeight = 0f;

        // Hide Sword & Shield during unarmed Action_A / Dialogue emotes
        SetWeaponsVisible(false);
        CrossFadeBase(emoteHash, 0.14f);
    }

    private void UpdateEmoteState(float dt, InputFrame input, Vector3 moveDir, bool hasMoveInput)
    {
        stateElapsed += dt;
        float normTime = GetTrackedNormalizedTime(activeStateHash, activeStateFallbackDuration);

        // Instant cancel via movement, jump, guard, or attack — immediately restores Sword & Shield
        if (hasMoveInput || input.jumpPressed)
        {
            SetWeaponsVisible(true);
            EnterLocomotion(0.14f);
            return;
        }

        if (input.guardHeld && hasGuardClip)
        {
            SetWeaponsVisible(true);
            EnterGuard(false);
            return;
        }

        if ((input.heavyPressed || (input.sprintHeld && input.leftClickPressed)) && heavyAttackCount > 0)
        {
            SetWeaponsVisible(true);
            EnterAttack(isHeavy: true, comboIndex: 0, moveDir: moveDir, blendDuration: 0.10f);
            return;
        }

        if (input.leftClickPressed && lightAttackCount > 0)
        {
            SetWeaponsVisible(true);
            EnterAttack(isHeavy: false, comboIndex: 0, moveDir: moveDir, blendDuration: 0.08f);
            return;
        }

        if (normTime >= 0.94f)
        {
            SetWeaponsVisible(true);
            EnterLocomotion(0.16f);
        }
    }

    // =========================================================================
    // Animator, Ground, Camera & Weapon Helpers
    // =========================================================================

    private void CrossFadeBase(int stateHash, float fixedTransitionDuration)
    {
        if (animator == null || !animator.isInitialized)
        {
            return;
        }

        animator.CrossFadeInFixedTime(stateHash, fixedTransitionDuration, BaseLayerIndex, 0f);
    }

    /// <summary>
    /// Reads normalizedTime safely even while inside a CrossFadeInFixedTime transition
    /// (prevents reading the previous state's normalizedTime on frame 1 of a combo chain).
    /// </summary>
    private float GetTrackedNormalizedTime(int expectedStateHash, float fallbackDuration)
    {
        if (animator != null && animator.isInitialized)
        {
            if (animator.IsInTransition(BaseLayerIndex))
            {
                AnimatorStateInfo next = animator.GetNextAnimatorStateInfo(BaseLayerIndex);
                if (next.shortNameHash == expectedStateHash)
                {
                    return next.normalizedTime;
                }
            }

            AnimatorStateInfo curr = animator.GetCurrentAnimatorStateInfo(BaseLayerIndex);
            if (curr.shortNameHash == expectedStateHash)
            {
                return curr.normalizedTime;
            }
        }

        return fallbackDuration > 0.01f ? (stateElapsed / fallbackDuration) : 0f;
    }

    private void SetWeaponsVisible(bool visible)
    {
        if (weaponsCurrentlyVisible == visible)
        {
            return;
        }

        weaponsCurrentlyVisible = visible;
        if (weaponRenderers == null)
        {
            return;
        }

        for (int i = 0; i < weaponRenderers.Length; i++)
        {
            if (weaponRenderers[i] != null)
            {
                weaponRenderers[i].enabled = visible;
            }
        }
    }

    private void UpdateGroundState(float dt)
    {
        if (jumpLockoutTimer > 0f)
        {
            isGrounded = false;
            return;
        }

        bool groundedNow = CheckGroundedNow();
        if (groundedNow && verticalVelocity <= 0.25f)
        {
            isGrounded = true;
            coyoteTimer = coyoteTime;
            hasJumpedThisAirborne = false;
        }
        else
        {
            isGrounded = false;
            coyoteTimer = Mathf.Max(0f, coyoteTimer - dt);
        }
    }

    private bool CheckGroundedNow()
    {
        if (controller == null)
        {
            return true;
        }

        if (controller.isGrounded)
        {
            return true;
        }

        float scaleY = Mathf.Abs(transform.lossyScale.y);
        float radius = Mathf.Max(0.1f, controller.radius * 0.85f * scaleY);
        float bottomY = controller.bounds.min.y;
        Vector3 origin = new Vector3(transform.position.x, bottomY + radius + 0.05f, transform.position.z);
        float castDist = groundProbeExtra + 0.05f;

        int hitCount = Physics.SphereCastNonAlloc(
            origin,
            radius,
            Vector3.down,
            raycastBuffer,
            castDist,
            GetEffectiveLayerMask(groundLayers),
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < hitCount; i++)
        {
            Collider hitCol = raycastBuffer[i].collider;
            if (hitCol != null && hitCol.transform != transform && !hitCol.transform.IsChildOf(transform))
            {
                return true;
            }
        }

        return false;
    }

    private void UpdateOrbitCamera(float dt)
    {
        if (cameraTransform == null)
        {
            ResolveCameraReference();
            if (cameraTransform == null)
            {
                return;
            }
        }

        Vector3 pivot = transform.position + Vector3.up * (cameraTargetHeight * Mathf.Abs(transform.lossyScale.y));
        Quaternion orbitRot = Quaternion.Euler(cameraPitch, cameraYaw, 0f);
        Vector3 desiredOffset = orbitRot * new Vector3(0f, 0f, -cameraDistance);
        float desiredDist = desiredOffset.magnitude;
        Vector3 desiredDir = desiredDist > 0.001f ? (desiredOffset / desiredDist) : -Vector3.forward;

        float targetDist = desiredDist;
        int hitCount = Physics.SphereCastNonAlloc(
            pivot,
            cameraCollisionRadius,
            desiredDir,
            raycastBuffer,
            desiredDist,
            GetEffectiveLayerMask(cameraCollisionMask),
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = raycastBuffer[i];
            if (hit.collider == null || hit.collider.transform == transform || hit.collider.transform.IsChildOf(transform))
            {
                continue;
            }

            float safeDist = Mathf.Max(0.45f, hit.distance - cameraCollisionBuffer);
            if (safeDist < targetDist)
            {
                targetDist = safeDist;
            }
        }

        if (targetDist < currentCameraDistance)
        {
            currentCameraDistance = targetDist;
        }
        else
        {
            float easeT = 1f - Mathf.Exp(-8f * Mathf.Max(0.0001f, dt));
            currentCameraDistance = Mathf.Lerp(currentCameraDistance, targetDist, easeT);
        }

        Vector3 finalPos = pivot + desiredDir * currentCameraDistance;
        cameraTransform.position = finalPos;
        cameraTransform.rotation = Quaternion.LookRotation(pivot - finalPos, Vector3.up);
    }

    private Vector3 GetCameraFlatForward()
    {
        Vector3 fwd = Quaternion.Euler(0f, cameraYaw, 0f) * Vector3.forward;
        fwd.y = 0f;
        return fwd.sqrMagnitude > 0.001f ? fwd.normalized : Vector3.forward;
    }

    private Vector3 ComputeCameraRelativeMoveDir(float moveX, float moveZ)
    {
        if (Mathf.Abs(moveX) < 0.001f && Mathf.Abs(moveZ) < 0.001f)
        {
            return Vector3.zero;
        }

        Quaternion yawRot = Quaternion.Euler(0f, cameraYaw, 0f);
        Vector3 dir = yawRot * Vector3.forward * moveZ + yawRot * Vector3.right * moveX;
        dir.y = 0f;
        return dir.sqrMagnitude > 1f ? dir.normalized : dir;
    }

    private Vector3 ResolveCombatAimDir(Vector3 moveDir)
    {
        return moveDir.sqrMagnitude > 0.01f ? moveDir.normalized : GetCameraFlatForward();
    }

    private void RotateModelToward(Vector3 worldDir, float dt, float speed)
    {
        if (modelTransform == null || modelTransform == transform || worldDir.sqrMagnitude < 0.0001f)
        {
            return;
        }

        worldDir.y = 0f;
        if (worldDir.sqrMagnitude < 0.0001f)
        {
            return;
        }

        Quaternion targetRot = Quaternion.LookRotation(worldDir.normalized, Vector3.up);
        float t = 1f - Mathf.Exp(-Mathf.Max(0.01f, speed) * dt);
        modelTransform.rotation = Quaternion.Slerp(modelTransform.rotation, targetRot, t);
    }

    private static float GetArrayValue(float[] array, int index, float fallback)
    {
        if (array != null && index >= 0 && index < array.Length && array[index] > 0.05f)
        {
            return array[index];
        }
        return fallback;
    }

    private static void LockCursor(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    private void AutoResolveReferences()
    {
        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>();
        }

        if (modelTransform == null && animator != null && animator.transform != transform)
        {
            modelTransform = animator.transform;
        }

        if (rootMotionBridge == null && animator != null)
        {
            rootMotionBridge = animator.GetComponent<WarriorRootMotionBridge>();
        }

        ResolveCameraReference();

        if ((weaponRenderers == null || weaponRenderers.Length == 0) && modelTransform != null)
        {
            var found = new List<Renderer>();
            Renderer[] allRenderers = modelTransform.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < allRenderers.Length; i++)
            {
                Transform cur = allRenderers[i].transform;
                while (cur != null && cur != modelTransform)
                {
                    string n = cur.name;
                    if (n.IndexOf("Sword", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Shield", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Wep", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        found.Add(allRenderers[i]);
                        break;
                    }
                    cur = cur.parent;
                }
            }
            weaponRenderers = found.ToArray();
        }
    }

    private void ResolveCameraReference()
    {
        if (cameraTransform != null)
        {
            return;
        }

        Camera cam = GetComponentInChildren<Camera>();
        if (cam == null)
        {
            cam = Camera.main;
        }

        if (cam == null && Camera.allCamerasCount > 0)
        {
            Camera[] allCams = Camera.allCameras;
            for (int i = 0; i < allCams.Length; i++)
            {
                if (allCams[i] != null && allCams[i].isActiveAndEnabled)
                {
                    cam = allCams[i];
                    break;
                }
            }
        }

        if (cam != null)
        {
            cameraTransform = cam.transform;
        }
    }

    private int GetEffectiveLayerMask(LayerMask configuredMask)
    {
        int mask = configuredMask.value;
        if (mask == 0)
        {
            mask = ~0;
        }

        // Ignore Unity's built-in "Ignore Raycast" layer (layer 2)
        mask &= ~(1 << 2);

        // If Player is assigned a dedicated custom layer (non-Default), exclude it from self-casts
        // (never exclude Default layer 0, since terrain/floors commonly use layer 0)
        int selfLayer = gameObject.layer;
        if (selfLayer > 0 && selfLayer < 32)
        {
            mask &= ~(1 << selfLayer);
        }

        return mask;
    }

    // =========================================================================
    // Input Abstraction (Unity 6 Input System + Legacy Fallback)
    // =========================================================================

    private struct InputFrame
    {
        public float moveX;
        public float moveZ;
        public Vector2 mouseDelta;
        public float scrollDelta;
        public bool sprintHeld;
        public bool altPressed;
        public bool jumpPressed;
        public bool leftClickPressed;
        public bool heavyPressed;
        public bool guardHeld;
        public bool guardHitPressed;
        public bool hitPressed;
        public bool skill1Pressed;
        public bool skill2Pressed;
        public bool emote3Pressed;
        public bool emote4Pressed;
        public bool tabPressed;
        public bool escPressed;
    }

    private InputFrame ReadInput()
    {
        InputFrame f = default;

#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        Mouse mouse = Mouse.current;

        if (kb != null)
        {
            if (kb.aKey.isPressed) f.moveX -= 1f;
            if (kb.dKey.isPressed) f.moveX += 1f;
            if (kb.sKey.isPressed) f.moveZ -= 1f;
            if (kb.wKey.isPressed) f.moveZ += 1f;

            f.sprintHeld = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
            f.altPressed = kb.leftAltKey.wasPressedThisFrame;
            f.jumpPressed = kb.spaceKey.wasPressedThisFrame;
            f.heavyPressed = kb.qKey.wasPressedThisFrame;
            f.guardHitPressed = kb.gKey.wasPressedThisFrame;
            f.hitPressed = kb.xKey.wasPressedThisFrame;
            f.skill1Pressed = kb.digit1Key.wasPressedThisFrame;
            f.skill2Pressed = kb.digit2Key.wasPressedThisFrame;
            f.emote3Pressed = kb.digit3Key.wasPressedThisFrame;
            f.emote4Pressed = kb.digit4Key.wasPressedThisFrame;
            f.tabPressed = kb.tabKey.wasPressedThisFrame;
            f.escPressed = kb.escapeKey.wasPressedThisFrame;
        }

        if (mouse != null)
        {
            f.mouseDelta = mouse.delta.ReadValue() * mouseSensitivity;
            f.scrollDelta = mouse.scroll.ReadValue().y * 0.005f;
            f.leftClickPressed = mouse.leftButton.wasPressedThisFrame;
            f.guardHeld = mouse.rightButton.isPressed;
        }
#else
        if (Input.GetKey(KeyCode.A)) f.moveX -= 1f;
        if (Input.GetKey(KeyCode.D)) f.moveX += 1f;
        if (Input.GetKey(KeyCode.S)) f.moveZ -= 1f;
        if (Input.GetKey(KeyCode.W)) f.moveZ += 1f;

        f.mouseDelta = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * (mouseSensitivity * 14f);
        f.scrollDelta = Input.mouseScrollDelta.y * 0.5f;

        f.sprintHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        f.altPressed = Input.GetKeyDown(KeyCode.LeftAlt);
        f.jumpPressed = Input.GetKeyDown(KeyCode.Space);
        f.leftClickPressed = Input.GetMouseButtonDown(0);
        f.heavyPressed = Input.GetKeyDown(KeyCode.Q);
        f.guardHeld = Input.GetMouseButton(1);
        f.guardHitPressed = Input.GetKeyDown(KeyCode.G);
        f.hitPressed = Input.GetKeyDown(KeyCode.X);
        f.skill1Pressed = Input.GetKeyDown(KeyCode.Alpha1);
        f.skill2Pressed = Input.GetKeyDown(KeyCode.Alpha2);
        f.emote3Pressed = Input.GetKeyDown(KeyCode.Alpha3);
        f.emote4Pressed = Input.GetKeyDown(KeyCode.Alpha4);
        f.tabPressed = Input.GetKeyDown(KeyCode.Tab);
        f.escPressed = Input.GetKeyDown(KeyCode.Escape);
#endif

        return f;
    }

    // =========================================================================
    // Minimal Dark-Mode Controls Overlay (Bottom-Left, Tab to Toggle)
    // =========================================================================

    private void OnGUI()
    {
        if (!showControlsOverlay)
        {
            return;
        }

        EnsureGuiStyles();

        int rowCount = mappedKeybinds != null && mappedKeybinds.Count > 0 ? mappedKeybinds.Count : 8;
        const float width = 330f;
        const float rowHeight = 19f;
        const float headerHeight = 46f;
        const float padding = 12f;
        float height = headerHeight + rowCount * rowHeight + padding * 2f;

        Rect panelRect = new Rect(16f, Screen.height - height - 16f, width, height);
        GUI.Box(panelRect, GUIContent.none, panelStyle);
        GUI.DrawTexture(new Rect(panelRect.x, panelRect.y, panelRect.width, 2f), accentBarTex);

        float x = panelRect.x + padding;
        float y = panelRect.y + padding;
        float innerWidth = panelRect.width - padding * 2f;

        GUI.Label(new Rect(x, y, innerWidth, 18f), "WARRIOR CONTROLS  [Tab: Hide]", headerStyle);
        y += 19f;

        string animClip = GetActiveAnimatorClipName();
        string rmTag = useRootMotionThisState ? "RM" : "InPlace";
        string status = "State: " + currentState + " | " + animClip + " [" + rmTag + "]";
        GUI.Label(new Rect(x, y, innerWidth, 18f), status, statusStyle);
        y += 23f;

        if (mappedKeybinds != null && mappedKeybinds.Count > 0)
        {
            for (int i = 0; i < mappedKeybinds.Count; i++)
            {
                KeybindEntry entry = mappedKeybinds[i];
                GUI.Label(new Rect(x, y, 102f, rowHeight), entry.key, keyStyle);
                GUI.Label(new Rect(x + 104f, y, innerWidth - 104f, rowHeight), entry.label, descStyle);
                y += rowHeight;
            }
        }
    }

    private string GetActiveAnimatorClipName()
    {
        if (animator == null || !animator.isInitialized)
        {
            return "None";
        }

        AnimatorClipInfo[] clips = animator.IsInTransition(BaseLayerIndex)
            ? animator.GetNextAnimatorClipInfo(BaseLayerIndex)
            : animator.GetCurrentAnimatorClipInfo(BaseLayerIndex);

        if (clips != null && clips.Length > 0 && clips[0].clip != null)
        {
            return clips[0].clip.name;
        }

        return currentState.ToString();
    }

    private void EnsureGuiStyles()
    {
        if (panelBgTex == null)
        {
            panelBgTex = MakeSolidTexture(new Color(0.06f, 0.07f, 0.10f, 0.80f));
        }

        if (accentBarTex == null)
        {
            accentBarTex = MakeSolidTexture(new Color(0.86f, 0.67f, 0.28f, 0.90f));
        }

        if (panelStyle == null)
        {
            panelStyle = new GUIStyle(GUI.skin.box);
            panelStyle.normal.background = panelBgTex;
            panelStyle.border = new RectOffset(2, 2, 2, 2);
        }

        if (headerStyle == null)
        {
            headerStyle = new GUIStyle(GUI.skin.label);
            headerStyle.fontSize = 12;
            headerStyle.fontStyle = FontStyle.Bold;
            headerStyle.normal.textColor = new Color(0.95f, 0.82f, 0.45f, 1f);
            headerStyle.padding = new RectOffset(0, 0, 0, 0);
        }

        if (statusStyle == null)
        {
            statusStyle = new GUIStyle(GUI.skin.label);
            statusStyle.fontSize = 11;
            statusStyle.normal.textColor = new Color(0.68f, 0.84f, 0.96f, 0.95f);
            statusStyle.padding = new RectOffset(0, 0, 0, 0);
        }

        if (keyStyle == null)
        {
            keyStyle = new GUIStyle(GUI.skin.label);
            keyStyle.fontSize = 11;
            keyStyle.fontStyle = FontStyle.Bold;
            keyStyle.normal.textColor = new Color(0.96f, 0.96f, 0.98f, 0.95f);
            keyStyle.padding = new RectOffset(0, 0, 0, 0);
        }

        if (descStyle == null)
        {
            descStyle = new GUIStyle(GUI.skin.label);
            descStyle.fontSize = 11;
            descStyle.normal.textColor = new Color(0.78f, 0.80f, 0.85f, 0.92f);
            descStyle.padding = new RectOffset(0, 0, 0, 0);
        }
    }

    private static Texture2D MakeSolidTexture(Color color)
    {
        Texture2D tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        tex.SetPixel(0, 0, color);
        tex.Apply();
        tex.hideFlags = HideFlags.HideAndDontSave;
        return tex;
    }
}
