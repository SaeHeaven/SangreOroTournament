using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerCombat : NetworkBehaviour
{
    public enum CombatState
    {
        Idle,
        Startup,
        Active,
        Recovery,
        Hitstun
    }

    [System.Serializable]
public struct MoveData
{
    public string moveName;
    [Tooltip("Exact state name in Animator window")]
    public string animStateName;
    [Header("Frame Data (60 FPS Basis)")]
    public int startupFrames;
    public int activeFrames;
    public int recoveryFrames;
    public int hitstopFrames;
    [Header("Move Characteristics")]
    public int damage;
    public float knockbackForce;
    public float radius;
    public bool lockMovement;
    public bool canCancelToHeavy;
    [Tooltip("If checked, injects an explicit forward dash impulse at move startup regardless of prior movement.")]
    public bool hasForwardDash; // <--- NEW INSPECTOR TOGGLE

    [Tooltip("Initial forward dash burst speed (e.g. 6 to 14). Higher = farther burst.")]
    public float forwardDashImpulse; // <--- NEW INSPECTOR VALUE
    [Header("Momentum / Slide Settings")]
    [Tooltip("If checked, the player slides forward carrying their current movement momentum. If unchecked, causes an instant dead stop.")]
    public bool carriesMomentum; // <--- THIS CREATES THE CHECKBOX IN INSPECTOR!
    [Tooltip("How fast the slide decelerates (higher = stops faster, lower = longer slide). Recommended: 4 to 8.")]
    public float slideDecayRate;
    [Tooltip("If checked, injects an automatic backward dash impulse upon entering recovery (hit-and-run poke).")]
    public bool hasBackwardDash; // <--- NEW BACKWARD DASH TOGGLE

    [Tooltip("Initial backward dash burst speed during recovery.")]
    public float backwardDashImpulse; // <--- NEW BACKWARD DASH IMPULSE
}

    [Header("Combat References")]
    public Transform attackPoint;
    public Animator animator;

    [Header("Debug")]
    [Tooltip("Prints clear [Combat:ObjectName] messages in the Console. Turn off once everything works.")]
    public bool debugLogs = true;

    [Header("Moveset Matrix (60 FPS Basis)")]
    public MoveData lightNeutral = new MoveData { moveName = "Light Neutral", animStateName = "LightPunch", startupFrames = 2, activeFrames = 2, recoveryFrames = 4, hitstopFrames = 4, damage = 8, knockbackForce = 3f, radius = 1.2f, lockMovement = true, canCancelToHeavy = true };
    public MoveData heavyNeutral = new MoveData { moveName = "Heavy Neutral", animStateName = "HeavyPunch", startupFrames = 10, activeFrames = 5, recoveryFrames = 18, hitstopFrames = 8, damage = 25, knockbackForce = 12f, radius = 1.8f, lockMovement = true, canCancelToHeavy = false };
    [Header("Sò - Gimmick: Father's Resolve State")]
    public GameObject doodleMaskMesh; // Reference to the mask GameObject on Sò's face
    private bool isMaskBroken = false;
    private bool isDiamondStanceActive = false;

    public bool IsMaskBroken => isMaskBroken;

    // Stat Multipliers
    public float DamageMultiplier => isMaskBroken ? 1.15f : 1.0f; // +15% Damage when unmasked
    [Header("Sò - Gimmick: Mask Shatter Physics")]
public Transform shatteredMaskContainer; // Parent empty object containing the 3 pieces
public Rigidbody[] maskPieceRigidbodies;  // The 3 Rigidbody components
public float explosionForce = 300f;
public float explosionRadius = 1.5f;
    [Header("Sò - Neutral Ability: Diamond Stance")]
public MoveData DiamondStanceData = new MoveData
{
    moveName = "Diamond Stance",
    animStateName = "DiamondStance",
    startupFrames = 3,  // Armor starts on frame 3
    activeFrames = 18, // Armor active frames (3 to 20)
    recoveryFrames = 12,
    hitstopFrames = 0,
    damage = 0,
    knockbackForce = 0f,
    radius = 0f,
    lockMovement = true,
    canCancelToHeavy = false
};
[Header("Sò - Directional Abilities")]
public MoveData Ability_Forward = new MoveData
{
    moveName = "Chain-Wrapped Clinch",
    animStateName = "Ability_Forward",
    startupFrames = 10,
    activeFrames = 4,
    recoveryFrames = 18,
    hitstopFrames = 8,
    damage = 22, // Upgrades to 32 + Launch when unmasked
    knockbackForce = 5f,
    radius = 1.3f,
    lockMovement = true,
    canCancelToHeavy = false,
    carriesMomentum = false
};


public MoveData Ability_Back = new MoveData
{
    moveName = "Teep of the Provider",
    animStateName = "Ability_Back",
    startupFrames = 12,
    activeFrames = 4,
    recoveryFrames = 16,
    hitstopFrames = 10,
    damage = 25,
    knockbackForce = 22f, // High pushback / wall splat force
    radius = 1.8f,
    lockMovement = true,
    canCancelToHeavy = false,
    carriesMomentum = false
};

[Header("Sò - Directional Abilities")]
public MoveData Ability_Air = new MoveData
{
    moveName = "Chain-Weighted Drop",
    animStateName = "Ability_Air",
    startupFrames = 8,
    activeFrames = 12,
    recoveryFrames = 14,
    hitstopFrames = 8,
    damage = 20,
    knockbackForce = 12f,
    radius = 1.6f,
    lockMovement = true,
    canCancelToHeavy = false,
    carriesMomentum = true,
    slideDecayRate = 8f
};
    [Header("Sò - Move 1: Neutral LP (Lead Jab)")]
    public MoveData LP_LeadJab = new MoveData
    {
        moveName = "Lead Jab",
        animStateName = "LP_LeadJab",
        startupFrames = 4,
        activeFrames = 2,
        recoveryFrames = 7,
        hitstopFrames = 3,
        damage = 8,
        knockbackForce = 2f,
        radius = 1.2f,
        lockMovement = true,
        canCancelToHeavy = true
    };

    [Header("Sò - Move 2: Neutral HP (Overhead Elbow)")]
    public MoveData HP_OverheadElbow = new MoveData
    {
        moveName = "Overhead Elbow",
        animStateName = "HP_OverheadElbow",
        startupFrames = 10,
        activeFrames = 3,
        recoveryFrames = 15,
        hitstopFrames = 8,
        damage = 24,
        knockbackForce = 10f,
        radius = 1.5f,
        lockMovement = true,
        canCancelToHeavy = false
    };

    [Header("Sò - Move 3: Neutral LK (Lead Low Teep)")]
    public MoveData LK_LowTeep = new MoveData
    {
        moveName = "Lead Low Teep",
        animStateName = "LK_LowTeep",
        startupFrames = 4,
        activeFrames = 3,
        recoveryFrames = 8,
        hitstopFrames = 4,
        damage = 7,
        knockbackForce = 1.5f,
        radius = 1.3f,
        lockMovement = true,
        canCancelToHeavy = true
    };
    [Header("Sò - Move 4: Neutral HK (Switch High Roundhouse)")]
public MoveData HK_SwitchRoundhouse = new MoveData
{
    moveName = "Switch High Roundhouse",
    animStateName = "HK_SwitchRoundhouse",
    startupFrames = 12,
    activeFrames = 4,
    recoveryFrames = 24,
    hitstopFrames = 10,
    damage = 28,
    knockbackForce = 14f,
    radius = 1.8f,
    lockMovement = true,
    canCancelToHeavy = false
};
[Header("Sò - Forward Ground Attacks")]
public MoveData Forward_LP = new MoveData
{
    moveName = "Stepping Jab",
    animStateName = "Forward_LP",
    startupFrames = 4,
    activeFrames = 3,
    recoveryFrames = 9,
    hitstopFrames = 4,
    damage = 10,
    knockbackForce = 3f,
    radius = 1.3f,
    lockMovement = true,       // Locks manual stick movement so the dash takes full control
    canCancelToHeavy = true,
    carriesMomentum = false,
    hasForwardDash = true,     // Enables Inspector forward dash
    forwardDashImpulse = 9.0f,  // Initial burst velocity
    slideDecayRate = 11.0f     // Deceleration rate
};
[Header("Sò - Forward Ground HP")]
public MoveData Forward_HP = new MoveData
{
    moveName = "Driving Chain Cross",
    animStateName = "Forward_HP",
    startupFrames = 12,
    activeFrames = 4,
    recoveryFrames = 18,
    hitstopFrames = 8,
    damage = 28,
    knockbackForce = 15f,     // High upward/forward launch force
    radius = 1.6f,
    lockMovement = true,
    canCancelToHeavy = false,
    carriesMomentum = false,
    hasForwardDash = true,    // Leaping forward dash burst
    forwardDashImpulse = 12.0f, // Heavy leaping impulse speed
    slideDecayRate = 8.0f      // Decelerates across startup/active frames
};
[Header("Sò - Forward Ground LK")]
public MoveData Forward_LK = new MoveData
{
    moveName = "Calf-Slicing Low Kick",
    animStateName = "Forward_LK",
    startupFrames = 5,
    activeFrames = 3,
    recoveryFrames = 14,
    hitstopFrames = 4,
    damage = 11,
    knockbackForce = 2.5f,
    radius = 1.4f,
    lockMovement = true,
    canCancelToHeavy = true,
    carriesMomentum = false,
    hasForwardDash = true,      // Micro forward step kick
    forwardDashImpulse = 7.0f,  // Quick micro-dash impulse
    slideDecayRate = 12.0f      // Sharp deceleration
};
[Header("Sò - Forward Ground HK")]
public MoveData Forward_HK = new MoveData
{
    moveName = "Flying Tiger High Knee",
    animStateName = "Forward_HK",
    startupFrames = 10,
    activeFrames = 4,
    recoveryFrames = 20,
    hitstopFrames = 10,
    damage = 30,
    knockbackForce = 18f,       // High vertical/forward launcher force
    radius = 1.7f,
    lockMovement = true,
    canCancelToHeavy = false,
    carriesMomentum = false,
    hasForwardDash = true,      // Leaping forward impulse
    forwardDashImpulse = 11.0f, // Explosive leaping distance
    slideDecayRate = 9.0f       // Decelerates upon landing touchdown
};
[Header("Sò - Backward Ground LP")]
public MoveData Backward_LP = new MoveData
{
    moveName = "Lean-Back Counter Jab",
    animStateName = "Backward_LP",
    startupFrames = 4,
    activeFrames = 3,
    recoveryFrames = 8,
    hitstopFrames = 4,
    damage = 9,
    knockbackForce = 2.5f,
    radius = 1.2f,
    lockMovement = true,
    canCancelToHeavy = true,
    carriesMomentum = false,
    hasForwardDash = false,
    hasBackwardDash = true,      // Micro backward evasive step during startup
    backwardDashImpulse = 6.0f,  // Quick evasive step back speed
    slideDecayRate = 12.0f       // Fast deceleration
};
[Header("Sò - Backward Ground HP")]
public MoveData Backward_HP = new MoveData
{
    moveName = "Spinning Back-Elbow",
    animStateName = "Backward_HP",
    startupFrames = 11,
    activeFrames = 4,
    recoveryFrames = 20,
    hitstopFrames = 8,
    damage = 26,
    knockbackForce = 14f,        // Heavy horizontal knockback
    radius = 1.5f,
    lockMovement = true,
    canCancelToHeavy = false,
    carriesMomentum = false,
    hasForwardDash = false,
    hasBackwardDash = true,      // Evasive back step during startup spin
    backwardDashImpulse = 7.5f,  // Evasive distance
    slideDecayRate = 10.0f       // Smooth deceleration
};
[Header("Sò - Backward Ground LK")]
public MoveData Backward_LK = new MoveData
{
    moveName = "Hopping Shin Check",
    animStateName = "Backward_LK",
    startupFrames = 5,
    activeFrames = 3,
    recoveryFrames = 12,
    hitstopFrames = 4,
    damage = 8,
    knockbackForce = 2.0f,
    radius = 1.3f,
    lockMovement = true,
    canCancelToHeavy = true,
    carriesMomentum = false,
    hasForwardDash = false,
    hasBackwardDash = true,      // Micro backward hop during startup
    backwardDashImpulse = 6.5f,  // Evasive retreat speed
    slideDecayRate = 12.0f       // Fast deceleration
};
[Header("Sò - Backward Ground HK")]
public MoveData Backward_HK = new MoveData
{
    moveName = "Axe Kick Counter",
    animStateName = "Backward_HK",
    startupFrames = 11,
    activeFrames = 4,
    recoveryFrames = 21,
    hitstopFrames = 8,
    damage = 27,
    knockbackForce = 12f,        // Overhead downward spike/knockdown force
    radius = 1.6f,
    lockMovement = true,
    canCancelToHeavy = false,
    carriesMomentum = false,
    hasForwardDash = false,
    hasBackwardDash = true,      // Evasive step back during startup arc
    backwardDashImpulse = 7.0f,  // Evasive step distance
    slideDecayRate = 10.0f       // Deceleration rate
};
[Header("Sò - Air Attacks")]
public MoveData Air_LP = new MoveData
{
    moveName = "Air Jab",
    animStateName = "Air_LP",
    startupFrames = 3,
    activeFrames = 2,
    recoveryFrames = 7,
    hitstopFrames = 4,
    damage = 8,
    knockbackForce = 2.0f,
    radius = 1.3f,
    lockMovement = false,      // Allows air drift during attack
    canCancelToHeavy = true,
    carriesMomentum = true,    // Retains jump momentum
    slideDecayRate = 0f        // Standard air gravity control
};
[Header("Sò - Air HP")]
public MoveData Air_HP = new MoveData
{
    moveName = "Double-Handed Chain Sledgehammer",
    animStateName = "Air_HP",
    startupFrames = 12,
    activeFrames = 4,
    recoveryFrames = 12,
    hitstopFrames = 8,
    damage = 25,
    knockbackForce = 16f,       // Downward spike/dunk force vector
    radius = 1.6f,
    lockMovement = false,      // Retains mid-air drift control
    canCancelToHeavy = false,
    carriesMomentum = true,    // Retains jump momentum
    slideDecayRate = 0f
};
[Header("Sò - Sprint Attacks")]
public MoveData Sprint_LP = new MoveData
{
    moveName = "Drive-By Chain Slash",
    animStateName = "Sprint_LP",
    startupFrames = 6,
    activeFrames = 3,
    recoveryFrames = 12,
    hitstopFrames = 4,
    damage = 12,
    knockbackForce = 6f,
    radius = 1.5f,
    lockMovement = false, // Allows sliding momentum during recovery
    canCancelToHeavy = true
};

public MoveData Sprint_HP = new MoveData
{
    moveName = "Tiger Charge Clothesline",
    animStateName = "Sprint_HP",
    startupFrames = 14,
    activeFrames = 4,
    recoveryFrames = 22,
    hitstopFrames = 10,
    damage = 30,
    knockbackForce = 18f,
    radius = 2.0f,
    lockMovement = true,
    canCancelToHeavy = false,
    carriesMomentum = true, // <--- CHECKED BY DEFAULT FOR SPRINT HP!
    slideDecayRate = 5f     // Smooth slide across the 40 frames
};

public MoveData Sprint_LK = new MoveData
{
    moveName = "Sliding Shin Trip",
    animStateName = "Sprint_LK",
    startupFrames = 8,
    activeFrames = 5,
    recoveryFrames = 16,
    hitstopFrames = 6,
    damage = 14,
    knockbackForce = 4f,
    radius = 1.4f,
    lockMovement = false,
    canCancelToHeavy = true,
    carriesMomentum = true, // Enables smooth slide momentum
    slideDecayRate = 4f     // Lower decay value allows a longer low slide
};

public MoveData Sprint_HK = new MoveData
{
    moveName = "360 Tornado Kick",
    animStateName = "Sprint_HK",
    startupFrames = 12,
    activeFrames = 6,
    recoveryFrames = 20,
    hitstopFrames = 8,
    damage = 26,
    knockbackForce = 12f,
    radius = 2.2f,
    lockMovement = true,
    canCancelToHeavy = false,
    carriesMomentum = true, // Enables mid-air forward slide momentum
    slideDecayRate = 5f     // Smooth deceleration as he lands
};


// Expose current move for PlayerController
public MoveData CurrentMove => currentMove;

// Momentum state
private Vector3 currentSlideVelocity;
    // ---------------- INTERNAL STATE ----------------
    private CombatState currentState = CombatState.Idle;
    private MoveData currentMove;
    private float stateTimer = 0f;
    private float hitstopTimer = 0f;
    private bool bufferedLightInput = false;
    private bool bufferedHeavyInput = false;
    private PlayerController controller;

    public CombatState CurrentState => currentState;
    public bool CanMove => currentState == CombatState.Idle || (currentState == CombatState.Recovery && !currentMove.lockMovement);

    // True when this object is the AI dummy (it must never react to the human's keys)
    private bool IsAIControlled => TryGetComponent<DummyAI>(out var ai) && ai.enabled;

    // ---------------- SETUP ----------------
    private void Start()
    {
        if (animator == null) animator = GetComponentInChildren<Animator>();
        controller = GetComponent<PlayerController>();

        if (debugLogs) ValidateMoveAnimations();
    }

    // Runs once at startup and tells you in plain words if a move's animation is not set up right
    private void ValidateMoveAnimations()
    {
        if (animator == null)
        {
            Debug.LogError($"[Combat:{name}] NO ANIMATOR FOUND on this object or its children!", this);
            return;
        }
        if (animator.runtimeAnimatorController == null)
        {
            Debug.LogError($"[Combat:{name}] The Animator has NO Animator Controller assigned!", this);
            return;
        }

        CheckMoveAnimation(LP_LeadJab);
        CheckMoveAnimation(HP_OverheadElbow);
        CheckMoveAnimation(LK_LowTeep);
        CheckMoveAnimation(HK_SwitchRoundhouse);
        // Sprint Attacks Validation
        CheckMoveAnimation(Sprint_LP);
        CheckMoveAnimation(Sprint_HP);
        CheckMoveAnimation(Sprint_LK);
        CheckMoveAnimation(Sprint_HK);
    }

    private void CheckMoveAnimation(MoveData move)
    {
        if (string.IsNullOrEmpty(move.animStateName))
        {
            Debug.LogError($"[Combat:{name}] Move '{move.moveName}' has an EMPTY 'Anim State Name' in the Inspector. Type it in on the PlayerCombat component.", this);
            return;
        }

        if (!animator.HasState(0, Animator.StringToHash(move.animStateName)))
        {
            Debug.LogError($"[Combat:{name}] Move '{move.moveName}' wants Animator state '{move.animStateName}' but the Animator Controller has NO state with that exact name (layer 0). Check spelling/capitalisation in the Animator window.", this);
        }
        else
        {
            Log($"OK: '{move.moveName}' -> Animator state '{move.animStateName}' found.");
        }
    }

    private void Log(string message)
    {
        if (debugLogs) Debug.Log($"[Combat:{name}] {message}", this);
    }

    // ---------------- UPDATE LOOP ----------------
// ---------------- UPDATE LOOP ----------------
private void Update()
{
    
    // Hitstop Freeze Engine
    if (hitstopTimer > 0f)
    {
        hitstopTimer -= Time.deltaTime;
        if (animator != null) animator.speed = 0f;
        if (hitstopTimer <= 0f && animator != null)
        {
            animator.speed = 1f;
        }
        return;
    }
    else if (animator != null && animator.speed == 0f)
    {
        animator.speed = 1f;
    }

    // Run Local State Machine for Owner / AI
    bool isAI = IsAIControlled;
    if (IsOwner || (IsServer && isAI))
    {
        if (currentState != CombatState.Idle)
        {
            stateTimer -= Time.deltaTime;
            ProcessCombatStateMachine();
        }
    }
}
   private void ProcessCombatStateMachine()
{
    float frameTime = 1f / 60f;
    switch (currentState)
    {
        case CombatState.Startup:
            if (stateTimer <= 0f)
            {
                currentState = CombatState.Active;
                stateTimer = currentMove.activeFrames * frameTime;
                TriggerHitboxServerRpc();
            }
            break;

        case CombatState.Active:
            if (stateTimer <= 0f)
            {
                // INSTANT GATLING CANCEL: if Heavy Punch was buffered, cancel immediately
                if (currentMove.canCancelToHeavy && bufferedHeavyInput)
                {
                    bufferedHeavyInput = false;
                    ExecuteMove(HP_OverheadElbow);
                    return;
                }

                currentState = CombatState.Recovery;
                stateTimer = currentMove.recoveryFrames * frameTime;

                // --- BACKWARD RECOVERY DASH TRIGGER ---
                if (currentMove.hasBackwardDash)
                {
                    currentSlideVelocity = -transform.forward * currentMove.backwardDashImpulse;
                }
            }
            break;

        case CombatState.Recovery:
    if (stateTimer <= 0f)
    {
        currentState = CombatState.Idle;
        bufferedLightInput = false;
        bufferedHeavyInput = false;

        bool isGrounded = controller != null && controller.IsGrounded;

        // Check aerial state first
        if (!isGrounded)
        {
            // Play your mid-air state name (e.g. "AirFall" or "InAir")
            PlayAnimationLocal("AirFall"); 
        }
        else if (controller != null && controller.IsSprinting)
        {
            PlayAnimationLocal("Sprint");
        }
        else
        {
            PlayAnimationLocal("Locomotion");
        }
    }
    break;

        case CombatState.Hitstun:
            if (stateTimer <= 0f)
            {
                currentState = CombatState.Idle;
                PlayAnimationLocal("Locomotion");
            }
            break;
    }
}

    // ---------------- INPUT ----------------

    // Gatekeeper for every button press coming from the Input System
    private bool CanAcceptPlayerInput(string buttonName)
    {
        if (!IsOwner || !this.enabled)
        {
            Log($"{buttonName} ignored: IsOwner={IsOwner}, enabled={this.enabled}");
            return false;
        }
        if (IsAIControlled)
        {
            Log($"{buttonName} ignored: this object is the AI dummy. Player input should NOT be reaching it.");
            return false;
        }
        return true;
    }

    private Vector2 GetMoveInputSafe()
    {
        return controller != null ? controller.GetMoveInput() : Vector2.zero;
    }

    // --- Light Punch ---
    // ---------------- INPUT CALLBACKS (INPUT SYSTEM EXCLUSIVE) ----------------
// --- Neutral Ability Input (Diamond Stance) ---
// --- Directional & Neutral Ability Input Processing ---
public void OnAbility(InputAction.CallbackContext context)
{
    if (!context.started) return;
    if (!CanAcceptPlayerInput("Ability")) return;
    if (CurrentState != CombatState.Idle) return;

    Vector2 input = GetMoveInputSafe();
    bool isGrounded = controller != null && controller.IsGrounded;

    // 1. Air Ability: Chain-Weighted Drop
    if (!isGrounded)
    {
        Log("Ability Pressed: Aerial (Chain-Weighted Drop)");
        ExecuteMove(Ability_Air);
        return;
    }

    // 2. Grounded Forward Ability: Chain-Wrapped Clinch / Spinning Elbow Launcher
    // Grounded Forward Ability Route
if (input.y > 0.3f)
{
    MoveData forwardAbility = Ability_Forward;
    
    if (isMaskBroken) // Father's Resolve State Active
    {
        forwardAbility.moveName = "Spinning Elbow Launcher";
        forwardAbility.animStateName = "Ability_Forward_Upgraded";
        forwardAbility.startupFrames = 8;
        forwardAbility.activeFrames = 4;
        forwardAbility.recoveryFrames = 16;
        forwardAbility.hitstopFrames = 8;
        forwardAbility.damage = 32;
        forwardAbility.knockbackForce = 16f; // High upward launcher force
    }

    ExecuteMove(forwardAbility);
    return;
}
    // 3. Grounded Back Ability: Teep of the Provider
    if (input.y < -0.3f)
    {
        Log("Ability Pressed: Back (Teep of the Provider)");
        ExecuteMove(Ability_Back);
        return;
    }

    // 4. Grounded Neutral Ability: Diamond Stance
    Log("Ability Pressed: Neutral (Diamond Stance)");
    ExecuteMove(DiamondStanceData);
    isDiamondStanceActive = true;
}

/// <summary>
/// Checks if Sò is currently in armored frames during Diamond Stance.
/// </summary>
public bool CheckIsArmored()
{
    return isDiamondStanceActive && currentState == CombatState.Startup;
}

/// <summary>
/// Triggered when Sò absorbs a hit in Diamond Stance. Shatters mask and applies Father's Resolve.
/// </summary>
// --- MASK SHATTER EXECUTION ---
public void TriggerMaskShatter(ulong attackerId)
{
    isDiamondStanceActive = false;
    isMaskBroken = true;

    Log("MASK SHATTERED! Father's Resolve Activated!");

    // Execute physical shatter locally and across the network
    ExplodeMaskLocally();
    ShatterMaskClientRpc();

    // Reset combat state back to Idle for immediate counter-attack
    currentState = CombatState.Idle;
    PlayAnimationLocal("Locomotion");

    // Apply counter-stun stagger to attacker
    if (IsServer)
    {
        ApplyCounterStunServerRpc(attackerId, 0.35f);
    }
}

[ClientRpc]
private void ShatterMaskClientRpc()
{
    // Do not re-trigger on local owner (already predicted locally)
    if (!IsOwner)
    {
        ExplodeMaskLocally();
    }
}

private void ExplodeMaskLocally()
{
    isMaskBroken = true;

    if (shatteredMaskContainer != null)
    {
        shatteredMaskContainer.SetParent(null);

        Vector3 explosionOrigin = transform.position + transform.forward * 0.5f + Vector3.up * 1.5f;

        foreach (Rigidbody rb in maskPieceRigidbodies)
        {
            if (rb != null)
            {
                // Enable collider right before exploding
                if (rb.TryGetComponent<Collider>(out Collider col))
                {
                    col.enabled = true;
                    col.isTrigger = false;
                }

                rb.isKinematic = false;
                rb.useGravity = true;
                rb.AddExplosionForce(explosionForce, explosionOrigin, explosionRadius, 0.5f, ForceMode.Impulse);
            }
        }

        Destroy(shatteredMaskContainer.gameObject, 5f);
    }
}

[Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
private void ApplyCounterStunServerRpc(ulong attackerId, float duration)
{
    PlayerCombat[] allCombats = GameObject.FindObjectsByType<PlayerCombat>(FindObjectsSortMode.None);
    foreach (var c in allCombats)
    {
        if (c.OwnerClientId == attackerId)
        {
            c.ApplyHitstunClientRpc(duration);
            break;
        }
    }
}
// --- Light Punch ---
public void OnLightPunch(InputAction.CallbackContext context)
{
    if (!context.started) return;
    if (!CanAcceptPlayerInput("Light Punch")) return;
    if (CurrentState != CombatState.Idle) return;

    bool isGrounded = controller != null && controller.IsGrounded;
    Vector2 moveInput = GetMoveInputSafe();

    // Airborne Branch
    if (!isGrounded)
    {
        Log("Air LP (Air Jab) executed.");
        ExecuteMove(Air_LP);
        return;
    }

    // Grounded Branch
    if (controller != null && controller.IsSprinting)
    {
        Log("Sprint LP (Drive-By Chain Slash) executed.");
        ExecuteMove(Sprint_LP);
    }
    else if (moveInput.y > 0.3f)
    {
        Log("Forward LP (Stepping Jab) executed.");
        ExecuteMove(Forward_LP);
    }
    else if (moveInput.y < -0.3f)
    {
        Log("Backward LP (Lean-Back Counter Jab) executed.");
        ExecuteMove(Backward_LP);
    }
    else
    {
        ExecuteMove(LP_LeadJab);
    }
}

// --- Heavy Punch ---
public void OnHeavyPunch(InputAction.CallbackContext context)
{
    if (!context.started) return;
    if (!CanAcceptPlayerInput("Heavy Punch")) return;

    bool isGrounded = controller != null && controller.IsGrounded;
    Vector2 moveInput = GetMoveInputSafe();

    // Airborne Branch
    if (!isGrounded)
    {
        Log("Air HP (Double-Handed Chain Sledgehammer) executed.");
        ExecuteMove(Air_HP);
        return;
    }

    // Grounded Branch
    if (controller != null && controller.IsSprinting && CurrentState == CombatState.Idle)
    {
        Log("Sprint HP (Tiger Charge Clothesline) executed.");
        ExecuteMove(Sprint_HP);
    }
    else if (moveInput.y > 0.3f && CurrentState == CombatState.Idle)
    {
        Log("Forward HP (Driving Chain Cross) executed.");
        ExecuteMove(Forward_HP);
    }
    else if (moveInput.y < -0.3f && CurrentState == CombatState.Idle)
    {
        Log("Backward HP (Spinning Back-Elbow) executed.");
        ExecuteMove(Backward_HP);
    }
    else
    {
        TryHeavyAttack();
    }
}

// --- Light Kick ---
public void OnLightKick(InputAction.CallbackContext context)
{
    if (!context.started) return;
    if (!CanAcceptPlayerInput("Light Kick")) return;
    if (CurrentState != CombatState.Idle) return;

    Vector2 moveInput = GetMoveInputSafe();

    if (controller != null && controller.IsSprinting)
    {
        Log("Sprint LK (Sliding Shin Trip) executed.");
        ExecuteMove(Sprint_LK);
    }
    else if (moveInput.y > 0.3f)
    {
        Log("Forward LK (Calf-Slicing Low Kick) executed.");
        ExecuteMove(Forward_LK);
    }
    else if (moveInput.y < -0.3f)
    {
        Log("Backward LK (Hopping Shin Check) executed.");
        ExecuteMove(Backward_LK);
    }
    else
    {
        ExecuteMove(LK_LowTeep);
    }
}

// --- Heavy Kick ---
public void OnHeavyKick(InputAction.CallbackContext context)
{
    if (!context.started) return;
    if (!CanAcceptPlayerInput("Heavy Kick")) return;
    if (CurrentState != CombatState.Idle) return;

    Vector2 moveInput = GetMoveInputSafe();

    if (controller != null && controller.IsSprinting)
    {
        Log("Sprint HK (360 Tornado Kick) executed.");
        ExecuteMove(Sprint_HK);
    }
    else if (moveInput.y > 0.3f)
    {
        Log("Forward HK (Flying Tiger High Knee) executed.");
        ExecuteMove(Forward_HK);
    }
    else if (moveInput.y < -0.3f)
    {
        Log("Backward HK (Axe Kick Counter) executed.");
        ExecuteMove(Backward_HK);
    }
    else
    {
        ExecuteMove(HK_SwitchRoundhouse);
    }
}
    private void PressLightKick()
    {
        if (!CanAcceptPlayerInput("Light Kick")) return;

        if (CurrentState != CombatState.Idle)
        {
            Log($"Light Kick ignored: combat state is {CurrentState}, not Idle.");
            return;
        }

        Log($"Light Kick pressed. IsOwner={IsOwner} IsServer={IsServer} moveInput={GetMoveInputSafe()}");

        // For now every direction uses the neutral move. Directional / crouch / air variants come later.
        ExecuteMove(LK_LowTeep);
    }

    // --- Used by the mouse buttons and by the AI dummy ---
    public void TryHeavyAttack()
    {
        if (currentState == CombatState.Idle)
        {
            ExecuteMove(HP_OverheadElbow);
        }
        else if (currentMove.canCancelToHeavy)
        {
            // Buffer heavy input even during startup/active frames
            bufferedHeavyInput = true;
            Log("Heavy Punch buffered.");
        }
    }

    public void TryLightAttack()
    {
        if (currentState == CombatState.Idle)
        {
            ExecuteMove(LP_LeadJab);
        }
        else if (currentState == CombatState.Recovery || currentState == CombatState.Startup || currentState == CombatState.Active)
        {
            bufferedLightInput = true;
        }
    }

    // ---------------- MOVE EXECUTION ----------------
private void ExecuteMove(MoveData move)
{
    currentMove = move;
    currentState = CombatState.Startup;
    float frameTime = 1f / 60f;
    stateTimer = move.startupFrames * frameTime;

    // --- DASH & MOMENTUM CAPTURE ---
    if (currentMove.hasForwardDash)
    {
        // Direct forward burst impulse regardless of stationary or moving state
        currentSlideVelocity = transform.forward * currentMove.forwardDashImpulse;
    }
    else if (currentMove.carriesMomentum && TryGetComponent<Rigidbody>(out Rigidbody rb))
    {
        // Capture existing forward momentum
        float currentSpeed = Mathf.Max(rb.linearVelocity.magnitude, controller != null && controller.IsSprinting ? 10f : 5f);
        currentSlideVelocity = transform.forward * currentSpeed;
    }
    else
    {
        currentSlideVelocity = Vector3.zero;
    }

    Log($"Executing '{move.moveName}' (animator state '{move.animStateName}')");
    PlayAnimationLocal(move.animStateName);

    if (IsOwner && !IsServer)
    {
        PlayAttackAnimationServerRpc(move.animStateName);
    }
    else if (IsServer)
    {
        PlayAttackAnimationClientRpc(move.animStateName);
    }
}
public Vector3 GetDecayingSlideVelocity(float deltaTime)
{
    float decay = currentMove.slideDecayRate > 0f ? currentMove.slideDecayRate : 6f;
    currentSlideVelocity = Vector3.Lerp(currentSlideVelocity, Vector3.zero, decay * deltaTime);
    return currentSlideVelocity;
}

    private void PlayAnimationLocal(string animName)
    {
        if (animator == null)
        {
            Debug.LogError($"[Combat:{name}] Cannot play '{animName}': the Animator is NULL.", this);
            return;
        }
        if (string.IsNullOrEmpty(animName))
        {
            Debug.LogError($"[Combat:{name}] Cannot play animation: 'Anim State Name' is EMPTY in the Inspector.", this);
            return;
        }

        if (debugLogs && !animator.HasState(0, Animator.StringToHash(animName)))
        {
            Debug.LogWarning($"[Combat:{name}] Animator has no state called '{animName}' on layer 0 - nothing will visibly happen. Check the spelling in the Animator window.", this);
        }

        animator.Play(animName, 0, 0f);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void PlayAttackAnimationServerRpc(string animStateName)
    {
        // Broadcast to all non-owner clients
        PlayAttackAnimationClientRpc(animStateName);
    }

    [ClientRpc]
    private void PlayAttackAnimationClientRpc(string animStateName)
    {
        // Do not re-trigger animation on the local owner (already predicted)
        if (!IsOwner)
        {
            PlayAnimationLocal(animStateName);
        }
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
private void TriggerHitboxServerRpc()
{
    Vector3 strikePosition = attackPoint != null ? attackPoint.position : transform.position + transform.forward;
    Collider[] hitEnemies = Physics.OverlapSphere(strikePosition, currentMove.radius);
    float hitstopSeconds = currentMove.hitstopFrames / 60f;

    // Apply +15% Father's Resolve damage multiplier if unmasked
    int finalDamage = Mathf.RoundToInt(currentMove.damage * DamageMultiplier);

    foreach (Collider enemy in hitEnemies)
    {
        if (enemy.TryGetComponent<Health>(out Health hp) && hp.NetworkObjectId != NetworkObjectId)
        {
            Vector3 direction = (enemy.transform.position - transform.position).normalized;

            if (isMaskBroken && currentMove.moveName == "Spinning Elbow Launcher")
            {
                // Elevate launch vector for juggle/ground-bounce follow-ups
                direction = (transform.forward * 0.3f + Vector3.up * 1.2f).normalized; 
            }
            else
            {
                direction.y = 0.4f; // Standard light elevation
            }

            ApplyHitstopClientRpc(hitstopSeconds);
            hp.TakeDamage(finalDamage, direction, currentMove.knockbackForce, OwnerClientId, hitstopSeconds);
            break;
        }
    }
}

    [ClientRpc]
    public void ApplyHitstopClientRpc(float durationInSeconds)
    {
        hitstopTimer = durationInSeconds;
    }

    [ClientRpc]
    public void ApplyHitstunClientRpc(float durationInSeconds)
    {
        currentState = CombatState.Hitstun;
        stateTimer = durationInSeconds;
        bufferedLightInput = false;
        bufferedHeavyInput = false;
        PlayAnimationLocal("Locomotion");
    }

    void OnDrawGizmosSelected()
    {
        Vector3 position = attackPoint != null ? attackPoint.position : transform.position + transform.forward;
        Gizmos.color = currentState == CombatState.Active ? Color.red : Color.blue;
        Gizmos.DrawWireSphere(position, currentMove.radius > 0 ? currentMove.radius : 1.5f);
    }
}