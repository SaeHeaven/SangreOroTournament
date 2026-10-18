using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using System.Collections;

public class PlayerController : NetworkBehaviour
{
    public NetworkVariable<int> playerClass = new NetworkVariable<int>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    [Header("Movement & Class Data")]
    public CharacterData[] allClassData;
    private float currentMoveSpeed = 7f;
    private float currentRotationSpeed = 10f;
    private Vector2 moveInput;
    // Add to PlayerController.cs
    public bool IsGrounded => isGrounded;
    [Header("Frame-Accurate Stride Windows")]
[Tooltip("Total frames in your walking/movement animation clip")]
public int totalWalkAnimationFrames = 24;

[Tooltip("Start frame where forward/backward movement force begins")]
public int strideStartFrame = 1;

[Tooltip("End frame where movement force stops")]
public int strideEndFrame = 12;

[Tooltip("If checked, completely stops movement outside the stride window. If unchecked, allows slight coasting.")]
public bool strictFrameLock = true;
[System.Serializable]
public struct DirectionalStrideProfile
{
    [Tooltip("Total frames in this specific direction animation clip")]
    public int totalFrames;
    [Tooltip("Frame where drive force starts")]
    public int startFrame;
    [Tooltip("Frame where drive force ends")]
    public int endFrame;
    [Tooltip("0 = Full Stop outside window, 1 = Continuous speed outside window")]
    [Range(0f, 1f)]
    public float offWindowSpeedFactor; 
}

[Header("Directional Stride Tuning")]
[Tooltip("Forward Walk: Slight coasting between strides (e.g. 0.25 speed factor)")]
public DirectionalStrideProfile forwardStride = new DirectionalStrideProfile { totalFrames = 24, startFrame = 1, endFrame = 12, offWindowSpeedFactor = 0.25f };

[Tooltip("Backwards Walk: Hard stop outside window (0.0 speed factor)")]
public DirectionalStrideProfile backwardStride = new DirectionalStrideProfile { totalFrames = 24, startFrame = 1, endFrame = 10, offWindowSpeedFactor = 0.0f };

[Tooltip("Strafe Left/Right: Set offWindowSpeedFactor to 1.0 for continuous lateral movement")]
public DirectionalStrideProfile strafeStride = new DirectionalStrideProfile { totalFrames = 24, startFrame = 1, endFrame = 24, offWindowSpeedFactor = 1.0f };


/// <summary>
/// Evaluates movement direction and returns the effective speed multiplier 
/// based on the current frame of the active directional animation.
/// </summary>

    [Header("Platformer Jump Settings")]
    public float jumpForce = 12f;
    public float doubleJumpForce = 10f;
    public int maxJumps = 2;
    public float airControlFactor = 0.75f;
    public float fastFallGravityMultiplier = 2.5f;

[Header("Grounded Checks")]
public Transform groundCheckPoint;
public float groundCheckRadius = 0.35f;
public LayerMask groundLayer;
private float ungroundedTimer = 0f;
private const float UNGROUNDED_THRESHOLD = 0.15f; // Must be in mid-air for 0.15s before triggering air animations
    [Header("Fast Fall & Crouch Settings")]
    public float fastFallSpeed = -20f; // Instant terminal downward velocity when fast-falling
    private bool isCrouching;
    private bool isFastFalling;

    // Internal Movement State
    private Transform camTransform;
    private Rigidbody rb;
    private bool isGrounded;
    private int jumpsRemaining;
    private bool jumpRequested;
    [Header("Sprint Settings")]
public float sprintSpeedMultiplier = 1.5f;
private bool isSprinting;
[Tooltip("Controls how fast the character turns towards input direction while sprinting (lower = wider car turns, higher = sharp turns).")]
public float sprintTurnSpeed = 7f;
public bool IsSprinting => isSprinting && moveInput.y > 0.1f && isGrounded && !isCrouching;

    private void Start()
    {
        rb = GetComponent<Rigidbody>();
        ResetControllerState();
    }
    public override void OnNetworkSpawn()
    {
        rb = GetComponent<Rigidbody>();

        bool isDummy = TryGetComponent<DummyAI>(out var ai) && ai.enabled;

        if (IsOwner && !isDummy)
        {
            TargetingCamera rig = GameObject.FindFirstObjectByType<TargetingCamera>();
            if (rig != null)
            {
                rig.playerTarget = this.transform;
            }
            if (TryGetComponent<PlayerInput>(out PlayerInput input))
            {
                input.enabled = true;
                input.ActivateInput();
                input.SwitchCurrentActionMap("Player");
            }
            this.enabled = true;
        }
        else
        {
            if (TryGetComponent<PlayerInput>(out PlayerInput input))
                input.enabled = false;
        }

        StartCoroutine(InitializePlayer());
    }

void Update()
{
    if (!IsOwner || !this.enabled) return;
    if (TryGetComponent<DummyAI>(out var ai) && ai.enabled) return;

    // 1. Raw Physics Check
    Vector3 checkPos = groundCheckPoint != null ? groundCheckPoint.position : transform.position + (Vector3.down * 0.1f);
    LayerMask effectiveLayer = groundLayer.value == 0 ? ~(1 << gameObject.layer) : groundLayer;
    bool rawGrounded = Physics.CheckSphere(checkPos, groundCheckRadius, effectiveLayer);

    // 2. Grounded Buffer Hysteresis (Prevents walking/landing animation flickering)
    if (rawGrounded)
    {
        isGrounded = true;
        ungroundedTimer = 0f;
        jumpsRemaining = maxJumps;
    }
    else
    {
        ungroundedTimer += Time.deltaTime;
        if (ungroundedTimer >= UNGROUNDED_THRESHOLD)
        {
            isGrounded = false;
        }
    }

    if (camTransform == null)
    {
        GameObject rig = GameObject.Find("CameraRig");
        if (rig != null) camTransform = rig.transform;
    }

    // 4. Update Animator parameters safely
    Animator anim = GetComponentInChildren<Animator>();
    if (anim != null)
    {
        if (HasParameter(anim, "IsGrounded")) anim.SetBool("IsGrounded", isGrounded);
        if (HasParameter(anim, "VerticalVelocity")) anim.SetFloat("VerticalVelocity", rb.linearVelocity.y);
        if (HasParameter(anim, "IsSprinting")) anim.SetBool("IsSprinting", IsSprinting);
    }
}

    void FixedUpdate()
    {
        if (!IsOwner || !this.enabled) return;
        if (TryGetComponent<DummyAI>(out var ai) && ai.enabled) return;

        MovePlayer();
        HandleJumpPhysics();
    }
    // --- INPUT CALLBACKS ---
// --- SPRINT INPUT ---
public void OnSprint(InputAction.CallbackContext context)
{
    if (!IsOwner || !this.enabled) return;

    if (context.started || context.performed)
    {
        isSprinting = true;
    }
    else if (context.canceled)
    {
        isSprinting = false;
    }
}
    // 1. Direct Input System Action Callback for Crouch
    public void OnCrouch(InputValue value)
    {
        ProcessCrouchInput(value.isPressed);
    }

    public void OnCrouch(InputAction.CallbackContext context)
    {
        if (context.started || context.performed)
            ProcessCrouchInput(true);
        else if (context.canceled)
            ProcessCrouchInput(false);
    }

    private void ProcessCrouchInput(bool isPressed)
    {
        if (!IsOwner || !this.enabled) return;

        if (isGrounded)
        {
            isCrouching = isPressed;
            isFastFalling = false;
        }
        else if (isPressed && !isGrounded && rb.linearVelocity.y < 0f)
        {
            // Trigger Fast Fall if falling in mid-air and pressing Crouch
            isFastFalling = true;
            Debug.Log("[PlayerController] FAST FALL INITIATED!");
        }
    }
private void HandleJumpPhysics()
{
    if (jumpRequested)
    {
        jumpRequested = false;

        if (isGrounded || jumpsRemaining > 0)
        {
            jumpsRemaining--;

            Vector3 currentVel = rb.linearVelocity;
            currentVel.y = 0f;
            rb.linearVelocity = currentVel;
            float forceToApply = (jumpsRemaining == maxJumps - 1) ? jumpForce : doubleJumpForce;
            rb.AddForce(Vector3.up * forceToApply, ForceMode.Impulse);

            Animator anim = GetComponentInChildren<Animator>();
            if (anim != null)
            {
                anim.ResetTrigger("Jump"); // Flush lingering trigger
                anim.SetTrigger("Jump");   // Fire clean trigger
            }
        }
    }
}
    

    private void TriggerJumpInput()
    {
        if (!IsOwner || !this.enabled) return;
        Debug.Log("[PlayerController] Jump Input Detected!");
        jumpRequested = true;
    }

    // Input Callbacks for both Send Messages and Unity Events
    public void OnJump(InputValue value)
    {
        if (value.isPressed)
        {
            TriggerJumpInput();
        }
    }

    public void OnJump(InputAction.CallbackContext context)
    {
        if (context.started)
        {
            TriggerJumpInput();
        }
    }
public Vector2 GetMoveInput()
{
    if (moveInput.sqrMagnitude < 0.01f) return Vector2.zero;
    return moveInput;
}

public void OnMove(InputAction.CallbackContext context)
{
    if (!IsOwner || !this.enabled) return;
    if (context.canceled)
    {
        moveInput = Vector2.zero;
    }
    else
    {
        moveInput = context.ReadValue<Vector2>();
    }
}

public void OnMove(InputValue value)
{
    if (!IsOwner || !this.enabled) return;
    moveInput = value.Get<Vector2>();
}

// Ensure GetMoveInput falls back to zero if no keys are down
    /// <summary>
    /// Checks if the walk animation is currently within the active drive frames.
    /// </summary>
    private bool IsInStrideWindow(Animator anim)
    {
        if (anim == null) return true;

        AnimatorStateInfo stateInfo = anim.GetCurrentAnimatorStateInfo(0);
        
        // Only enforce frame windows when actively playing movement clips
        if (stateInfo.IsName("Locomotion") || stateInfo.IsName("Walk") || stateInfo.IsName("Run"))
        {
            // Convert normalized time (0.0 to 1.0) into current frame number (1 to totalFrames)
            float normalizedTime = stateInfo.normalizedTime % 1f; // Loop safety
            int currentFrame = Mathf.FloorToInt(normalizedTime * totalWalkAnimationFrames) + 1;

            // Check if current frame is within the permitted stride window
            return (currentFrame >= strideStartFrame && currentFrame <= strideEndFrame);
        }

        return true; // Default to true for non-walking states
    }
void MovePlayer()
{if (TryGetComponent<PlayerCombat>(out PlayerCombat combat))
    {
        if (combat.CurrentState == PlayerCombat.CombatState.Hitstun) return;

        // Handle attacks when standard movement is locked
        if (!combat.CanMove)
        {
            // 1. Specific Move Override: Air Dive (Chain-Weighted Drop)
            if (combat.CurrentMove.animStateName == "Ability_Air")
            {
                if (!isGrounded)
                {
                    Vector3 diveVelocity = (transform.forward * 8f) + (Vector3.down * 18f);
                    rb.linearVelocity = diveVelocity;
                }
                else if (combat.CurrentMove.carriesMomentum)
                {
                    Vector3 slideVel = combat.GetDecayingSlideVelocity(Time.fixedDeltaTime);
                    rb.linearVelocity = new Vector3(slideVel.x, rb.linearVelocity.y, slideVel.z);
                }
                return;
            }

            // 2. Generic Move Physics: Forward Dash / Backward Recovery Dash / Momentum Slide / Dead Stop
            if (combat.CurrentMove.hasForwardDash || combat.CurrentMove.hasBackwardDash || combat.CurrentMove.carriesMomentum)
            {
                Vector3 slideVel = combat.GetDecayingSlideVelocity(Time.fixedDeltaTime);
                rb.linearVelocity = new Vector3(slideVel.x, rb.linearVelocity.y, slideVel.z);
            }
            else
            {
                // Dead stop when movement/dashes are disabled
                rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
            }
            return;
        }
    }
    if (camTransform == null) return;

    Vector3 forward = camTransform.forward;
    Vector3 right = camTransform.right;
    forward.y = 0; right.y = 0;
    forward.Normalize(); right.Normalize();

    Vector3 moveDirection = (forward * moveInput.y + right * moveInput.x).normalized;
    Animator anim = GetComponentInChildren<Animator>();
    if (anim != null)
    {
        if (HasParameter(anim, "IsGrounded")) anim.SetBool("IsGrounded", isGrounded);
        if (HasParameter(anim, "VerticalVelocity")) anim.SetFloat("VerticalVelocity", rb.linearVelocity.y);
        if (HasParameter(anim, "IsSprinting")) anim.SetBool("IsSprinting", IsSprinting);
    }

    // Determine active movement speed
    float speedMultiplier = 1.0f;
    if (TryGetComponent<PlayerCombat>(out PlayerCombat combatScript) && combatScript.IsMaskBroken)
    {
        speedMultiplier = 1.10f; // +10% movement & 3D strafe speed in Father's Resolve
    }

    float baseSpeed = IsSprinting ? (currentMoveSpeed * sprintSpeedMultiplier) : (currentMoveSpeed * speedMultiplier);
    float directionalSpeedMult = GetDirectionalSpeedMultiplier(anim, moveInput);
    float effectiveSpeed = isGrounded ? (baseSpeed * directionalSpeedMult) : (currentMoveSpeed * airControlFactor);
    if (isGrounded && isCrouching)
    {
        effectiveSpeed = 0f;
    }

    if (IsSprinting)
    {
        // --- CAR-LIKE SPRINT STEERING ---
        // 1. Smoothly rotate character toward input direction (W + A/D)
        if (moveDirection.sqrMagnitude > 0.001f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(moveDirection);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, sprintTurnSpeed * Time.fixedDeltaTime);
        }

        // 2. Drive velocity strictly in the direction the character is currently facing (no lateral strafe sliding)
        Vector3 sprintForwardVelocity = transform.forward * effectiveSpeed;
        Vector3 newVelocity = new Vector3(sprintForwardVelocity.x, rb.linearVelocity.y, sprintForwardVelocity.z);

        // Fast Fall Physics Application
        if (!isGrounded)
        {
            if (isFastFalling)
            {
                newVelocity.y = Mathf.Min(rb.linearVelocity.y, fastFallSpeed);
            }
            else if (rb.linearVelocity.y < 0)
            {
                newVelocity.y += Physics.gravity.y * (fastFallGravityMultiplier - 1f) * Time.fixedDeltaTime;
            }
        }
        else
        {
            isFastFalling = false;
        }

        rb.linearVelocity = newVelocity;
    }
    else
    {
        // --- STANDARD MOVEMENT (WALKING / STRAFING) ---
        Vector3 newVelocity = new Vector3(moveDirection.x * effectiveSpeed, rb.linearVelocity.y, moveDirection.z * effectiveSpeed);

        // Fast Fall Physics Application
        if (!isGrounded)
        {
            if (isFastFalling)
            {
                newVelocity.y = Mathf.Min(rb.linearVelocity.y, fastFallSpeed);
            }
            else if (rb.linearVelocity.y < 0)
            {
                newVelocity.y += Physics.gravity.y * (fastFallGravityMultiplier - 1f) * Time.fixedDeltaTime;
            }
        }
        else
        {
            isFastFalling = false;
        }

        rb.linearVelocity = newVelocity;

        // Rotation & Camera Lock Handling
        TargetingCamera targetCam = TargetingCamera.Instance;
        if (targetCam != null && targetCam.IsLockedOn && targetCam.LockTarget != null)
        {
            Vector3 dirToTarget = (targetCam.LockTarget.position - transform.position);
            dirToTarget.y = 0f;
            if (dirToTarget.sqrMagnitude > 0.001f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(dirToTarget);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, currentRotationSpeed * Time.fixedDeltaTime);
            }
        }
        else
        {
            if (forward.sqrMagnitude > 0.001f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(forward);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, currentRotationSpeed * Time.fixedDeltaTime);
            }
        }
    }

    if (anim != null)
    {
        if (HasParameter(anim, "MoveX")) anim.SetFloat("MoveX", moveInput.x, 0.05f, Time.fixedDeltaTime);
        if (HasParameter(anim, "MoveZ")) anim.SetFloat("MoveZ", moveInput.y, 0.05f, Time.fixedDeltaTime);
    }
}
/// <summary>
/// Evaluates movement direction and returns the effective speed multiplier 
/// based on the current frame of the active directional animation.
/// </summary>
private float GetDirectionalSpeedMultiplier(Animator anim, Vector2 input)
{
    if (anim == null || input.sqrMagnitude < 0.01f) return 1f;

    // Determine primary movement axis (Forward vs Backward vs Strafe)
    DirectionalStrideProfile activeProfile;

    if (input.y > 0.3f)
    {
        // Moving Forward
        activeProfile = forwardStride;
    }
    else if (input.y < -0.3f)
    {
        // Moving Backward
        activeProfile = backwardStride;
    }
    else
    {
        // Strafe (Left / Right)
        activeProfile = strafeStride;
    }

    // If configured for full continuous speed, skip frame calculations
    if (activeProfile.offWindowSpeedFactor >= 0.99f) return 1f;

    AnimatorStateInfo stateInfo = anim.GetCurrentAnimatorStateInfo(0);
    
    if (stateInfo.IsName("Locomotion") || stateInfo.IsName("Walk") || stateInfo.IsName("Run"))
    {
        float normalizedTime = stateInfo.normalizedTime % 1f; // Loop protection
        int currentFrame = Mathf.FloorToInt(normalizedTime * activeProfile.totalFrames) + 1;

        bool inDriveWindow = (currentFrame >= activeProfile.startFrame && currentFrame <= activeProfile.endFrame);

        return inDriveWindow ? 1f : activeProfile.offWindowSpeedFactor;
    }

    return 1f;
}

    private bool HasParameter(Animator animator, string paramName)
    {
        foreach (AnimatorControllerParameter param in animator.parameters)
        {
            if (param.name == paramName) return true;
        }
        return false;
    }

    void UpdateStats()
    {
        if (allClassData == null || playerClass.Value >= allClassData.Length) return;

        CharacterData data = allClassData[playerClass.Value];
        currentMoveSpeed = data.moveSpeed;
        rb.mass = data.bodyMass;

        if (TryGetComponent<Renderer>(out Renderer rend))
        {
            rend.material.color = data.characterColor;
        }
    }

    private IEnumerator InitializePlayer()
    {
        while (LobbyDataStore.Instance == null || !LobbyDataStore.Instance.IsSpawned)
        {
            yield return null;
        }

        yield return new WaitForSeconds(0.1f);

        if (IsServer)
        {
            if (SpawnManager.Instance != null)
            {
                Vector3 spawnPos = SpawnManager.Instance.GetNextSpawnPoint();
                transform.position = spawnPos;
            }

            int chosenIndex = 0;
            if (LobbyDataStore.Instance != null)
            {
                chosenIndex = LobbyDataStore.Instance.GetPlayerClass(OwnerClientId);
                int backupClass = ClassSelectionManager.GetClass(OwnerClientId);
                if (backupClass != 0 && chosenIndex == 0)
                    chosenIndex = backupClass;
            }
            else
            {
                chosenIndex = ClassSelectionManager.GetClass(OwnerClientId);
            }

            playerClass.Value = chosenIndex;

            if (TryGetComponent<Health>(out Health hpScript))
            {
                CharacterData data = allClassData[chosenIndex];
                hpScript.InitializeHealth(data.maxHealth);
            }
        }

        playerClass.OnValueChanged += (oldVal, newVal) => UpdateStats();
        UpdateStats();
    }

    private void ResetControllerState()
{
    if (IsOwner)
    {
        bool isDummy = TryGetComponent<DummyAI>(out var ai) && ai.enabled;
        this.enabled = true;
        moveInput = Vector2.zero;
        jumpsRemaining = maxJumps;

        // Never give the AI dummy a live PlayerInput
        if (!isDummy && TryGetComponent<PlayerInput>(out PlayerInput input))
        {
            input.enabled = true;
        }
    }
}

    public void SetAIMoveInput(Vector2 input)
    {
        moveInput = input;
    }

    void OnDrawGizmosSelected()
    {
        Vector3 checkPos = groundCheckPoint != null ? groundCheckPoint.position : transform.position + (Vector3.down * 0.1f);
        Gizmos.color = isGrounded ? Color.green : Color.red;
        Gizmos.DrawWireSphere(checkPos, groundCheckRadius);
    }
}