using System.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerController : NetworkBehaviour
{
    public NetworkVariable<int> playerClass = new NetworkVariable<int>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    [Header("Movement & Class Data")]
    public CharacterData[] allClassData;
    private float currentMoveSpeed = 7f;
    private float currentRotationSpeed = 10f;
    private Vector2 moveInput;

    public bool IsGrounded => isGrounded;

    [System.Serializable]
    public struct DirectionalStrideProfile
    {
        public int totalFrames;
        public int startFrame;
        public int endFrame;
        [Range(0f, 1f)] public float offWindowSpeedFactor;
    }

    [Header("Directional Stride Tuning")]
    public DirectionalStrideProfile forwardStride = new DirectionalStrideProfile { totalFrames = 24, startFrame = 1, endFrame = 12, offWindowSpeedFactor = 0.25f };
    public DirectionalStrideProfile backwardStride = new DirectionalStrideProfile { totalFrames = 24, startFrame = 1, endFrame = 10, offWindowSpeedFactor = 0.0f };
    public DirectionalStrideProfile strafeStride = new DirectionalStrideProfile { totalFrames = 24, startFrame = 1, endFrame = 24, offWindowSpeedFactor = 1.0f };
    [Header("Vertical Physics Time Scale")]
    [Tooltip("Makes jump/launch/fall motion faster without changing peak height. 1 = normal, 2 = 2x faster, 3 = 3x faster.")]
    [Range(1f, 4f)]
    public float verticalTimeScale = 2.0f;

    public float VerticalTimeScale => verticalTimeScale;
   public float VerticalGravityMultiplier => verticalTimeScale * verticalTimeScale;
   [Header("Apex Hang Time (Aerial Attack Window)")]
[Tooltip("Reduced gravity near jump apex so aerial attacks are easier to land")]
public bool enableApexHang = true;

[Tooltip("Vertical speed (m/s) below which apex hang kicks in")]
public float apexVelocityThreshold = 3f;

[Tooltip("Gravity scale at zero velocity. 0.35 = 35% gravity at peak. Lower = more hang.")]
[Range(0.1f, 1f)]
public float apexMinGravityScale = 0.35f;

[Tooltip("Air-control multiplier near apex (1 = no boost). Higher = more drift on the way to the target.")]
[Range(1f, 2f)]
public float apexAirControlBoost = 1.25f;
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
    private const float UNGROUNDED_THRESHOLD = 0.15f;

    [Header("Fast Fall & Crouch Settings")]
    public float fastFallSpeed = -20f;
    private bool isCrouching;
    private bool isFastFalling;
    [Header("Cinematic Grab References")]
public UnityEngine.Playables.PlayableDirector grabTimelineDirector;
    private Transform camTransform;
    private Rigidbody rb;
    private bool isGrounded;
    private int jumpsRemaining;
    private bool jumpRequested;
    private PlayerAudio playerAudio;

    [Header("Sprint Settings")]
    public float sprintSpeedMultiplier = 1.5f;
    private bool isSprinting;
    public float sprintTurnSpeed = 7f;

    public bool IsSprinting => isSprinting && moveInput.y > 0.1f && isGrounded && !isCrouching;
    public bool IsCrouching => isCrouching;

    private void Start()
    {
        rb = GetComponent<Rigidbody>();
        playerAudio = GetComponent<PlayerAudio>();   // ✅ ADD
        ResetControllerState();
    }

    public override void OnNetworkSpawn()
    {
        rb = GetComponent<Rigidbody>();
        bool isDummy = TryGetComponent<DummyAI>(out var ai) && ai.enabled;

        if (IsOwner && !isDummy)
        {
            TargetingCamera rig = GameObject.FindFirstObjectByType<TargetingCamera>();
            if (rig != null) rig.playerTarget = this.transform;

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

    private void Update()
    {
        if (!IsOwner || !this.enabled) return;

    Vector3 checkPos = groundCheckPoint != null ? groundCheckPoint.position : transform.position + (Vector3.down * 0.1f);
    LayerMask effectiveLayer = groundLayer.value == 0 ? ~(1 << gameObject.layer) : groundLayer;
    bool rawGrounded = Physics.CheckSphere(checkPos, groundCheckRadius, effectiveLayer);

    // --- BUG FIX: Check if character is currently locked in hit reactions ---
    bool isCombatLocked = false;
    if (TryGetComponent<PlayerCombat>(out var combat))
    {
        isCombatLocked = combat.CurrentState == PlayerCombat.CombatState.Launched ||
                         combat.CurrentState == PlayerCombat.CombatState.Hitstun  ||
                         combat.CurrentState == PlayerCombat.CombatState.Downed   ||
                         combat.CurrentState == PlayerCombat.CombatState.Grabbed;
    }

    // ONLY reset jumps & grounded state if NOT locked in a reaction state!
    if (rawGrounded && rb.linearVelocity.y <= 0.2f && !isCombatLocked)
    {
        isGrounded = true;
        ungroundedTimer = 0f;
        jumpsRemaining = maxJumps; // Jumps won't reset mid-air while falling in Launched state!
    }
    else
    {
        ungroundedTimer += Time.deltaTime;
        if (ungroundedTimer >= UNGROUNDED_THRESHOLD || rb.linearVelocity.y > 0.2f || isCombatLocked)
        {
            isGrounded = false;
        }
    }

        bool isDummy = TryGetComponent<DummyAI>(out var ai) && ai.enabled;
        if (!isDummy && camTransform == null)
        {
            GameObject rig = GameObject.Find("CameraRig");
            if (rig != null) camTransform = rig.transform;
        }

        Animator anim = GetComponentInChildren<Animator>();
        if (anim != null)
        {
            if (HasParameter(anim, "IsGrounded")) anim.SetBool("IsGrounded", isGrounded);
            if (HasParameter(anim, "VerticalVelocity")) anim.SetFloat("VerticalVelocity", rb.linearVelocity.y);
            if (HasParameter(anim, "IsSprinting")) anim.SetBool("IsSprinting", IsSprinting);
        }
    }

private void FixedUpdate()
{
    if (!IsOwner || !this.enabled) return;

    ApplyScaledGravity();     // ← add this line
    MovePlayer();
    HandleJumpPhysics();
}

private void ApplyScaledGravity()
{
    if (rb == null || !rb.useGravity) return;
    if (verticalTimeScale <= 1.0001f && !enableApexHang) return;

    float apexScale = 1f;
    if (enableApexHang && !isGrounded)
    {
        bool inLockedState = false;
        if (TryGetComponent<PlayerCombat>(out var combat))
        {
            inLockedState =
                combat.CurrentState == PlayerCombat.CombatState.Launched ||
                combat.CurrentState == PlayerCombat.CombatState.Hitstun   ||
                combat.CurrentState == PlayerCombat.CombatState.Downed    ||
                combat.IsHitstopped;
        }

        if (!inLockedState)
        {
            float absVelY = Mathf.Abs(rb.linearVelocity.y);
            if (absVelY < apexVelocityThreshold)
            {
                // 0 at apex → apexMinGravityScale; threshold → 1 (normal)
                float t = Mathf.Clamp01(absVelY / apexVelocityThreshold);
                apexScale = Mathf.Lerp(apexMinGravityScale, 1f, t);
            }
        }
    }

    float effectiveMultiplier = VerticalGravityMultiplier * apexScale;
    float extraGravity = Physics.gravity.y * (effectiveMultiplier - 1f);
    rb.AddForce(new Vector3(0f, extraGravity, 0f), ForceMode.Acceleration);
}

    private void MovePlayer()
    {
        if (TryGetComponent<PlayerCombat>(out PlayerCombat combat))
        {
                    if (combat.IsHitstopped
            || combat.CurrentState == PlayerCombat.CombatState.Hitstun
            || combat.CurrentState == PlayerCombat.CombatState.Launched
            || combat.CurrentState == PlayerCombat.CombatState.Downed)
        {
            Debug.Log($"[KB-X] MovePlayer state={combat.CurrentState} " +
                    $"hitstopped={combat.IsHitstopped} vel={rb.linearVelocity}");
        }
            // 1. Freeze linear velocity during Hitstop freeze
            if (combat.IsHitstopped)
            {
                rb.linearVelocity = Vector3.zero;
                return;
            }

          
            if (combat.CurrentState == PlayerCombat.CombatState.Hitstun || combat.CurrentState == PlayerCombat.CombatState.Downed|| combat.CurrentState == PlayerCombat.CombatState.Launched)   // ← add this)
            {
                return;
            }

            if (!combat.CanMove)
            {
                if (combat.CurrentMove.animStateName == "Ability_Air")
                {
                    if (!isGrounded)
                    {
                        rb.linearVelocity = (transform.forward * 8f) + (Vector3.down * 18f);
                    }
                    else if (combat.CurrentMove.carriesMomentum)
                    {
                        Vector3 slideVel = combat.GetDecayingSlideVelocity(Time.fixedDeltaTime);
                        rb.linearVelocity = new Vector3(slideVel.x, rb.linearVelocity.y, slideVel.z);
                    }
                    return;
                }

                if (combat.CurrentMove.hasForwardDash || combat.CurrentMove.hasBackwardDash || combat.CurrentMove.carriesMomentum)
                {
                    Vector3 slideVel = combat.GetDecayingSlideVelocity(Time.fixedDeltaTime);
                    rb.linearVelocity = new Vector3(slideVel.x, rb.linearVelocity.y, slideVel.z);
                }
                else
                {
                    rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
                }
                return;
            }
        }

        Vector3 forward = transform.forward;
        Vector3 right = transform.right;

        if (camTransform != null)
        {
            forward = camTransform.forward;
            right = camTransform.right;
            forward.y = 0; right.y = 0;
            forward.Normalize(); right.Normalize();
        }

        Vector3 moveDirection = (forward * moveInput.y + right * moveInput.x).normalized;

        Animator anim = GetComponentInChildren<Animator>();
        if (anim != null)
        {
            if (HasParameter(anim, "IsGrounded")) anim.SetBool("IsGrounded", isGrounded);
            if (HasParameter(anim, "VerticalVelocity")) anim.SetFloat("VerticalVelocity", rb.linearVelocity.y);
            if (HasParameter(anim, "IsSprinting")) anim.SetBool("IsSprinting", IsSprinting);
            if (HasParameter(anim, "IsCrouching")) anim.SetBool("IsCrouching", isCrouching);
        }

        float speedMultiplier = 1.0f;
        if (TryGetComponent<PlayerCombat>(out PlayerCombat combatScript) && combatScript.IsMaskBroken)
        {
            speedMultiplier = 1.10f;
        }

        float baseSpeed = IsSprinting ? (currentMoveSpeed * sprintSpeedMultiplier) : (currentMoveSpeed * speedMultiplier);
        float directionalSpeedMult = GetDirectionalSpeedMultiplier(anim, moveInput);
        // AFTER
        float airControl = airControlFactor;
        if (enableApexHang && !isGrounded && Mathf.Abs(rb.linearVelocity.y) < apexVelocityThreshold)
            airControl *= apexAirControlBoost;

        float effectiveSpeed = isGrounded ? (baseSpeed * directionalSpeedMult) : (currentMoveSpeed * airControl);
        if (isGrounded && isCrouching) effectiveSpeed = 0f;

        if (IsSprinting)
        {
            // Rotation allowed only when not crouching or downed
            if (moveDirection.sqrMagnitude > 0.001f && !isCrouching)
            {
                Quaternion targetRotation = Quaternion.LookRotation(moveDirection);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, sprintTurnSpeed * Time.fixedDeltaTime);
            }

            Vector3 sprintForwardVelocity = transform.forward * effectiveSpeed;
            Vector3 newVelocity = new Vector3(sprintForwardVelocity.x, rb.linearVelocity.y, sprintForwardVelocity.z);

            if (!isGrounded)
            {
                if (isFastFalling) newVelocity.y = Mathf.Min(rb.linearVelocity.y, fastFallSpeed);
                else if (rb.linearVelocity.y < 0) newVelocity.y += Physics.gravity.y * (fastFallGravityMultiplier - 1f) * Time.fixedDeltaTime;
            }
            else isFastFalling = false;

            rb.linearVelocity = newVelocity;
        }
        else
        {
            Vector3 newVelocity = new Vector3(moveDirection.x * effectiveSpeed, rb.linearVelocity.y, moveDirection.z * effectiveSpeed);

            if (!isGrounded)
            {
                if (isFastFalling) newVelocity.y = Mathf.Min(rb.linearVelocity.y, fastFallSpeed);
                else if (rb.linearVelocity.y < 0) newVelocity.y += Physics.gravity.y * (fastFallGravityMultiplier - 1f) * Time.fixedDeltaTime;
            }
            else isFastFalling = false;

            rb.linearVelocity = newVelocity;

            // Rotation Lock Guard: Completely disables auto-rotation while crouching or downed
            bool canRotate = !isCrouching && (combatScript == null || combatScript.CurrentState != PlayerCombat.CombatState.Downed);
            if (canRotate)
            {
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
                else if (forward.sqrMagnitude > 0.001f)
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

    private float GetDirectionalSpeedMultiplier(Animator anim, Vector2 input)
    {
        if (anim == null || input.sqrMagnitude < 0.01f) return 1f;

        DirectionalStrideProfile activeProfile = input.y > 0.3f ? forwardStride : (input.y < -0.3f ? backwardStride : strafeStride);
        if (activeProfile.offWindowSpeedFactor >= 0.99f) return 1f;

        AnimatorStateInfo stateInfo = anim.GetCurrentAnimatorStateInfo(0);
        if (stateInfo.IsName("Locomotion") || stateInfo.IsName("Walk") || stateInfo.IsName("Run"))
        {
            float normalizedTime = stateInfo.normalizedTime % 1f;
            int currentFrame = Mathf.FloorToInt(normalizedTime * activeProfile.totalFrames) + 1;
            bool inDriveWindow = (currentFrame >= activeProfile.startFrame && currentFrame <= activeProfile.endFrame);
            return inDriveWindow ? 1f : activeProfile.offWindowSpeedFactor;
        }
        return 1f;
    }

private void HandleJumpPhysics()
{
    if (jumpRequested)
    {
        jumpRequested = false;
        if (isGrounded || jumpsRemaining > 0)
        {
            bool isFirstJump = jumpsRemaining == maxJumps;
            jumpsRemaining--;
            Vector3 currentVel = rb.linearVelocity;
            currentVel.y = 0f;
            rb.linearVelocity = currentVel;

            float forceToApply = (jumpsRemaining == maxJumps - 1) ? jumpForce : doubleJumpForce;
            forceToApply *= verticalTimeScale;                    // ← scale by k

            rb.AddForce(Vector3.up * forceToApply, ForceMode.Impulse);

            Animator anim = GetComponentInChildren<Animator>();
            if (anim != null)
            {
                anim.ResetTrigger("Jump");
                anim.SetTrigger("Jump");
            }
            if (playerAudio != null)
            {
                if (isFirstJump) playerAudio.PlayJumpLaunch();
                else             playerAudio.PlayAirJump();
            }
            
        }
    }
}
    public void OnSprint(InputAction.CallbackContext context)
    {
        if (!IsOwner || !this.enabled) return;
        isSprinting = context.started || context.performed;
    }

    public void OnCrouch(InputValue value) => ProcessCrouchInput(value.isPressed);
    public void OnCrouch(InputAction.CallbackContext context)
    {
        if (context.started || context.performed) ProcessCrouchInput(true);
        else if (context.canceled) ProcessCrouchInput(false);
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
            isFastFalling = true;
        }
    }

    public void OnJump(InputValue value) { if (value.isPressed) TriggerJumpInput(); }
    public void OnJump(InputAction.CallbackContext context) { if (context.started) TriggerJumpInput(); }

    private void TriggerJumpInput()
{
    if (!IsOwner || !this.enabled) return;

    // Gate jump inputs while being launched or in hitstun
    if (TryGetComponent<PlayerCombat>(out var combat))
    {
        if (combat.CurrentState == PlayerCombat.CombatState.Launched ||
            combat.CurrentState == PlayerCombat.CombatState.Hitstun  ||
            combat.CurrentState == PlayerCombat.CombatState.Downed)
        {
            return;
        }
    }

    jumpRequested = true;
}
    public Vector2 GetMoveInput() => moveInput.sqrMagnitude < 0.01f ? Vector2.zero : moveInput;
    public void OnMove(InputAction.CallbackContext context) => moveInput = context.canceled ? Vector2.zero : context.ReadValue<Vector2>();
    public void OnMove(InputValue value) => moveInput = value.Get<Vector2>();

    private bool HasParameter(Animator animator, string paramName)
    {
        foreach (AnimatorControllerParameter param in animator.parameters)
        {
            if (param.name == paramName) return true;
        }
        return false;
    }

    private IEnumerator InitializePlayer()
    {
        while (LobbyDataStore.Instance == null || !LobbyDataStore.Instance.IsSpawned) yield return null;
        yield return new WaitForSeconds(0.1f);

        if (IsServer)
        {
            if (SpawnManager.Instance != null)
            {
                transform.position = SpawnManager.Instance.GetNextSpawnPoint();
            }

            int chosenIndex = LobbyDataStore.Instance.GetPlayerClass(OwnerClientId);
            playerClass.Value = chosenIndex;

            if (TryGetComponent<Health>(out Health hpScript) && allClassData != null && chosenIndex < allClassData.Length)
            {
                hpScript.InitializeHealth(allClassData[chosenIndex].maxHealth);
            }
        }
    }

    private void ResetControllerState()
    {
        if (IsOwner)
        {
            bool isDummy = TryGetComponent<DummyAI>(out var ai) && ai.enabled;
            this.enabled = true;
            moveInput = Vector2.zero;
            jumpsRemaining = maxJumps;

            if (!isDummy && TryGetComponent<PlayerInput>(out PlayerInput input))
            {
                input.enabled = true;
            }
        }
    }

private float ghostEmitTimer = 0f;

    private void LateUpdate()
    {
        UpdateVelocityGhostTrail();
    }

    /// <summary>
    /// Emits ghost snapshots when character speed exceeds the velocity threshold, 
    /// scaling initial alpha linearly with speed.
    /// </summary>
    private void UpdateVelocityGhostTrail()
    {
        if (GhostTrailPool.Instance == null || rb == null) return;

        float currentSpeed = rb.linearVelocity.magnitude;
        float threshold = GhostTrailPool.Instance.velocityThreshold;

        if (currentSpeed >= threshold)
        {
            ghostEmitTimer += Time.deltaTime;
            if (ghostEmitTimer >= GhostTrailPool.Instance.spawnInterval)
            {
                ghostEmitTimer = 0f;

                // Scale alpha based on speed relative to maxVelocity
                float t = Mathf.InverseLerp(
                    threshold,
                    GhostTrailPool.Instance.maxVelocity,
                    currentSpeed
                );

                float dynamicAlpha = Mathf.Lerp(
                    GhostTrailPool.Instance.minAlpha,
                    GhostTrailPool.Instance.maxAlpha,
                    t
                );

                Color currentTrailColor = GhostTrailPool.Instance.trailColor;
                currentTrailColor.a = dynamicAlpha;

                GhostTrailPool.Instance.SpawnGhostSnapshot(
                    gameObject,
                    currentTrailColor,
                    GhostTrailPool.Instance.ghostFadeLifetime
                );
            }
        }
        else
        {
            ghostEmitTimer = 0f;
        }
    }
public void SetAIJumpHeld(bool held) { /* no-op; jump is impulse-based */ }
public void SetAIMoveInput(Vector2 input) => moveInput = input;
public void SetAICrouchInput(bool crouch) => isCrouching = crouch;

// ⬇️ NEW — required by v3 DummyAI
public void SetAISprintInput(bool sprint) => isSprinting = sprint;
public void SetAIJumpInput()              => jumpRequested = true;
}