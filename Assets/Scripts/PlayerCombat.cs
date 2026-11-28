using System.Collections.Generic;
using System.Collections;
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
        Hitstun,
          Launched,
        Downed,
        Grabbed,
        GuardBroken,// Shield shattered, completely vulnerable
        Parry,    // Perfect parry startup window
        Blocking  // Sustained block loop
    }

    public enum DownedPhase
    {
        None,
        Entry,
        Loop,
        GetUp
    }
    [Header("Cinematic Grab References")]
public UnityEngine.Playables.PlayableDirector grabTimelineDirector;
public Transform grabCameraSocket; // Drag your GrabCameraSocket here in Inspector
[Header("Tech Roll Tuning")]
public string animTechRollLeft = "Downed_TechRoll_Left";
public string animTechRollRight = "Downed_TechRoll_Right";
public string animTechRollBack = "Downed_TechRoll_Back";
public int techRollTotalFrames = 30;
public int techRollActiveMoveFrames = 15; // Movement & invincibility active for frames 1-15
public float techRollSpeed = 8.0f;        // Roll travel velocity

private bool isTechRolling = false;
private Vector3 currentTechRollVelocity;
[Header("Dedicated Block & Parry System")]
public string animParryStartup = "Block_Parry";
public string animBlockLoop = "Block_Loop";
[Tooltip("Active parry window in frames (10 frames = ~0.16s at 60 FPS).")]
public int parryWindowFrames = 10;
[Tooltip("Counter-stun frames applied to attacker on a successful parry.")]
public int parryCounterStunFrames = 30;

private bool isBlockHeld = false;
    public enum LaunchedPhase
{
    None,
    Start,      // LaunchedStart animation
    Airborne,   // Blend tree (LoopUp / LoopDown)
    Impact      // LaunchedDowned → Downed
}
[Header("Guard Meter & Shield Shatter Tuning")]
public float maxGuardHealth = 100f;
public float currentGuardHealth = 100f;
public float guardRegenRate = 12f;      // Guard points recovered per second
public float guardRegenDelay = 2.5f;    // Seconds of non-blocking before regen kicks in
public string animGuardBreak = "GuardBreak_Dizzy";
public int guardBreakStunFrames = 90;    // 1.5s (90 frames) dizzy duration

private float guardRegenTimer = 0f;

public float CurrentGuardHealth => currentGuardHealth;
[Header("Exponential Vertical Launch Tuning")]
[Tooltip("Accumulated damage percent where vertical knockback shifts from Juggle Clamp to Exponential Kill Launch.")]
public float verticalLaunchThreshold = 75f;
[Tooltip("Maximum upward force cap while below the vertical launch threshold (keeps target in juggle zone).")]
public float maxJuggleUpwardForce = 7.5f;
[Tooltip("Exponent applied to upward knockback past the threshold.")]
public float verticalExponentialPower = 1.85f;
[Header("Attack Sound Effects")]
public AudioSource combatAudioSource;
public AudioClip heavyWooshSFX; // Sound 1: Played on heavy attack swing/whiff
public AudioClip heavyImpactSFX; // Sound 2: Played on heavy attack hit
[Header("Parry & Guard Sound Effects")]
    public AudioClip parrySuccessSFX;


    [System.Serializable]
public struct MoveData
{
    public string moveName;
    public string animStateName;

    [Header("Attack Classification")]
    public AttackTier attackTier;

    [Header("Frame Data (Strict 60 FPS Basis)")]
    public int startupFrames;
    public int activeFrames;
    public int recoveryFrames;
    public int hitstopFrames;

    [Header("Modular Limb Hitboxes")]
    public BodyPartType primaryActiveLimb;
    public bool useSecondaryLimb;
    public BodyPartType secondaryActiveLimb;
    public float hitboxThicknessMultiplier;

    [Header("Lollipopping & Auto-Tracking")]
    public bool enableLollipopping;
    public float lollipoppingRadius;
    public bool enableLollipoppingDash;
    public float lollipoppingDashDistance;
    public float lollipoppingMaxAngle;
    public bool enableVerticalLollipopping;
    public float lollipoppingVerticalRange;
    public float lollipoppingVerticalSnap;

    [Header("Damage & Base Knockback (Set > 0 for Custom Override)")]
    public int damage;
    public float baseKnockbackForce;
    public float knockbackScaling;
    [Header("Unblockable & Grab Properties")]
    [Tooltip("If true, ignores enemy block checks entirely (ideal for grabs/clinches).")]
    public bool isUnblockable;
    public bool isGrab;
    public string victimGrabAnimName;   // e.g. "Victim_Grabbed"
    public string attackerGrabAnimName;
    public int grabDamageFrame;         // Frame 30
    public int grabReleaseFrame;        // Frame 48
    public int grabTotalFrames;         // Total clip length (e.g. 55-60 frames)

    [Header("Directional & Scaled Knockback System")]
    public KnockbackDirectionMode knockbackDirection;
    public bool fixedKnockback;

    [Header("Move Flags & Movement")]
    public bool lockMovement;
    public bool canCancelToHeavy;
    public bool carriesMomentum;
    public float slideDecayRate;
    public bool hasForwardDash;
    public float forwardDashImpulse;
    public bool hasBackwardDash;
    public float backwardDashImpulse;
}
    [System.Serializable]
    public struct BodyPartHitMapping
    {
        public BodyPartType bodyPart;
        public string animStateName;
    }

    [Header("Combat References")]
    public Transform attackPoint;
    public Animator animator;

    [Header("Blocking System Tuning")]
    public float blockDamageMultiplier = 0.5f;
    public float blockHitstunMultiplier = 0.5f;
    public float blockKnockbackMultiplier = 0.333f;

    [Header("Downed State System Tuning")]
    public string animDownedFromCrouch = "Downed_FromCrouch";
    public int downedEntryFrames = 18;

    public string animDownedLoop = "Downed_Loop";
    public float maxDownedDuration = 3.0f;

    public string animDownedGetUp = "Downed_GetUp";
    public int downedGetUpFrames = 24;
    [Header("Launched State System Tuning")]
public string animLaunchedStart = "LaunchedStart";
public int launchedStartFrames = 24;

public string animLaunchedLoop = "LaunchedLoop";   // name of the Blend Tree state in your Animator
public string animLaunchedDowned = "LaunchedDowned";
public int launchedDownedFrames = 18;

public string animatorLaunchVelocityParam = "LaunchVelocityY";  // float param driving the blend tree

[Tooltip("Vertical velocity (m/s) that maps to the 'fully up' blend tree extreme")]
public float launchBlendMaxUpVelocity = 20f;

[Tooltip("Vertical velocity (m/s) that maps to the 'fully down' blend tree extreme")]
public float launchBlendMaxDownVelocity = -30f;
[Header("Bounce System")]
public bool enableBounce = true;

[Tooltip("Bounce after being spiked downward by a Down-direction hit.")]
public bool bounceOnDownSpikes = true;

[Tooltip("Bounce when a normal up-launcher falls back down. Off by default.")]
public bool bounceOnUpLaunchers = false;

[Tooltip("Minimum impact velocity, expressed as the equivalent fall height (world units). Set to roughly your jump height.")]
public float bounceMinHeight = 3f;

[Tooltip("1.0 = elastic (bounce returns to the impact height). >1 = amplified bounce.")]
public float bounceAmplification = 1.0f;

[Tooltip("How many bounces one hit can cause before the victim lands normally.")]
public int maxBouncesPerHit = 1;

[Tooltip("Small upward teleport on bounce so the physics solver doesn't eat the velocity.")]
public float bounceLiftHeight = 0.15f;
[Header("Grounded Down-Hit → Downed System")]
[Tooltip("Minimum downward force magnitude (raw force, pre-vertical-scale) required " +
         "for a down-direction hit on a GROUNDED target to trigger Downed state.")]
public float groundedDownHitDownedThreshold = 8f;

[Tooltip("Minimum downward force magnitude required for a GROUNDED target to bounce " +
         "off the ground instead of going straight to Downed.")]
public float groundedDownHitBounceThreshold = 15f;

[Tooltip("Base bounce height for strong grounded down-hits (world units).")]
public float groundedDownHitBounceHeight = 2f;

[Tooltip("Extra bounce height per force unit above the bounce threshold. 0 = fixed height.")]
public float groundedDownHitBounceExcessScaling = 0.08f;

[Tooltip("Animation played when entering Downed from a grounded down-hit.")]
public string animDownedFromGroundedHit = "Downed_FromCrouch";
    [Header("Modular Hit Reaction Mappings")]
    [Header("Juice - Damage Scaled Hitstop Tuning")]
[Tooltip("Enables dynamic hitstop expansion based on victim damage % and knockback force.")]
public bool enableScaledHitstop = true;

[Tooltip("Extra hitstop frames added per unit of knockback force.")]
public float hitstopForceScaling = 0.40f;

[Tooltip("Extra hitstop frames added per 10% accumulated damage on the victim.")]
public float hitstopDamageScaling = 0.03f;

[Tooltip("Maximum total hitstop frame ceiling (60 FPS basis). Prevents games from feeling frozen too long.")]
public int maxTotalHitstopFrames = 18;
[Header("Juice - Hitstop Gate & Weight Tuning")]
[Tooltip("Base hitstop threshold at or below which a move is considered a Light Attack (jabs, quick kicks).")]
public int lightMoveHitstopThreshold = 4;

[Tooltip("Maximum extra bonus frames a Light Attack can ever gain, regardless of victim damage.")]
public int maxLightMoveBonusFrames = 1;

[Tooltip("Base damage value representing a 100% heavy move weight (e.g. Heavy Overhead = ~25 damage).")]
public float referenceHeavyDamage = 25.0f;

[Header("Juice - Hitstop Freeze Micro-Vibration")]
[Tooltip("Enables subtle character model vibration during high-impact hitstop frames.")]
public bool enableHitstopVibration = true;

[Tooltip("Visual Transform/Mesh container to vibrate during hitstop. Assign character graphics container.")]
public Transform visualModelTransform;

[Tooltip("Vibration intensity magnitude in world units.")]
public float vibrationMagnitude = 0.04f;

// Hitstop Vibration Runtime State
private Vector3 originalVisualPos;
private bool isVibrating = false;
[Header("Juice - Trajectory Lethality Prediction")]
[Tooltip("Extra depth buffer (in world units) required past the KillZone boundary to guarantee a 100% kill.")]
public float killZoneFallbackBuffer = 2.5f;

[Tooltip("Radius of the sphere cast matching character pushbox thickness.")]
public float predictionSphereRadius = 0.45f;
[Tooltip("Maximum time in seconds to project the launch arc into the future.")]
public float maxPredictionTimeSeconds = 2.5f;

[Tooltip("Number of trajectory arc segments evaluated during prediction.")]
public int trajectoryPredictionSteps = 12;
[Header("Ghost Trail Tuning")]
[Tooltip("Minimum knockback force magnitude required to trigger the ghost trail.")]
public float bigKnockbackThreshold = 10.0f;
[Tooltip("Color tint for the ghost trail mesh snapshots.")]
// RGBA: The '0.6f' at the end sets the initial opacity to 60%
public Color ghostTrailColor = new Color(0f, 0.8f, 1f, 0.6f); 

public float ghostTrailDuration = 0.5f;
[SerializeField]
private List<BodyPartHitMapping> hitAnimationMappings = new()
{
    new BodyPartHitMapping { bodyPart = BodyPartType.Head,           animStateName = "Hit_Head" },
    new BodyPartHitMapping { bodyPart = BodyPartType.Torso,          animStateName = "Hit_Torso" },

    new BodyPartHitMapping { bodyPart = BodyPartType.LeftShoulder,   animStateName = "Hit_LeftArm" },
    new BodyPartHitMapping { bodyPart = BodyPartType.LeftArm,        animStateName = "Hit_LeftArm" },
    new BodyPartHitMapping { bodyPart = BodyPartType.LeftForearm,    animStateName = "Hit_LeftArm" },
    new BodyPartHitMapping { bodyPart = BodyPartType.LeftHand,       animStateName = "Hit_LeftArm" },  // ← NEW

    new BodyPartHitMapping { bodyPart = BodyPartType.RightShoulder,  animStateName = "Hit_RightArm" },
    new BodyPartHitMapping { bodyPart = BodyPartType.RightArm,       animStateName = "Hit_RightArm" },
    new BodyPartHitMapping { bodyPart = BodyPartType.RightForearm,   animStateName = "Hit_RightArm" },
    new BodyPartHitMapping { bodyPart = BodyPartType.RightHand,      animStateName = "Hit_RightArm" }, // ← NEW

    new BodyPartHitMapping { bodyPart = BodyPartType.LeftThigh,      animStateName = "Hit_LeftLeg" },
    new BodyPartHitMapping { bodyPart = BodyPartType.LeftShin,       animStateName = "Hit_LeftLeg" },
    new BodyPartHitMapping { bodyPart = BodyPartType.LeftFoot,       animStateName = "Hit_LeftLeg" },
    new BodyPartHitMapping { bodyPart = BodyPartType.RightThigh,     animStateName = "Hit_RightLeg" },
    new BodyPartHitMapping { bodyPart = BodyPartType.RightShin,      animStateName = "Hit_RightLeg" },
    new BodyPartHitMapping { bodyPart = BodyPartType.RightFoot,      animStateName = "Hit_RightLeg" }
};

    [Header("Debug")]
    public bool debugLogs = true;

    [Header("Sò - Gimmick: Father's Resolve State")]
    public GameObject doodleMaskMesh;
    public Transform shatteredMaskContainer;
    public Rigidbody[] maskPieceRigidbodies;
    public float explosionForce = 300f;
    public float explosionRadius = 1.5f;

    [Header("Sò - Special Abilities")]
    public MoveData DiamondStanceData = new MoveData { moveName = "Diamond Stance", animStateName = "DiamondStance", startupFrames = 3, activeFrames = 18, recoveryFrames = 12, hitstopFrames = 0, damage = 0, baseKnockbackForce = 0f, lockMovement = true };
    public MoveData Ability_Forward = new MoveData { moveName = "Chain-Wrapped Clinch", animStateName = "Ability_Forward", startupFrames = 10, activeFrames = 4, recoveryFrames = 18, hitstopFrames = 8, damage = 22, baseKnockbackForce = 5f, primaryActiveLimb = BodyPartType.RightForearm, lockMovement = true, enableLollipopping = true, lollipoppingRadius = 2.5f, enableLollipoppingDash = true, lollipoppingDashDistance = 0.8f };
    public MoveData Ability_Back = new MoveData { moveName = "Teep of the Provider", animStateName = "Ability_Back", startupFrames = 12, activeFrames = 4, recoveryFrames = 16, hitstopFrames = 10, damage = 25, baseKnockbackForce = 22f, primaryActiveLimb = BodyPartType.RightFoot, lockMovement = true };
    public MoveData Ability_Air = new MoveData { moveName = "Chain-Weighted Drop", animStateName = "Ability_Air", startupFrames = 8, activeFrames = 12, recoveryFrames = 14, hitstopFrames = 8, damage = 20, baseKnockbackForce = 12f, primaryActiveLimb = BodyPartType.RightForearm, lockMovement = true, carriesMomentum = true, slideDecayRate = 8f };

    [Header("Sò - Neutral Attacks")]
    public MoveData LP_LeadJab = new MoveData { moveName = "Lead Jab", animStateName = "LP_LeadJab", startupFrames = 4, activeFrames = 2, recoveryFrames = 7, hitstopFrames = 3, damage = 8, baseKnockbackForce = 2f, primaryActiveLimb = BodyPartType.LeftHand, lockMovement = true, canCancelToHeavy = true, enableLollipopping = true, lollipoppingRadius = 2.0f };
    public MoveData HP_OverheadElbow = new MoveData { moveName = "Overhead Elbow", animStateName = "HP_OverheadElbow", startupFrames = 10, activeFrames = 3, recoveryFrames = 15, hitstopFrames = 8, damage = 24, baseKnockbackForce = 10f, primaryActiveLimb = BodyPartType.RightForearm, lockMovement = true, enableLollipopping = true, lollipoppingRadius = 2.2f };
    public MoveData LK_LowTeep = new MoveData { moveName = "Lead Low Teep", animStateName = "LK_LowTeep", startupFrames = 4, activeFrames = 3, recoveryFrames = 8, hitstopFrames = 4, damage = 7, baseKnockbackForce = 1.5f, primaryActiveLimb = BodyPartType.LeftFoot, lockMovement = true, canCancelToHeavy = true };
    public MoveData HK_SwitchRoundhouse = new MoveData { moveName = "Switch High Roundhouse", animStateName = "HK_SwitchRoundhouse", startupFrames = 12, activeFrames = 4, recoveryFrames = 24, hitstopFrames = 10, damage = 28, baseKnockbackForce = 14f, primaryActiveLimb = BodyPartType.RightShin, lockMovement = true };

    [Header("Sò - Forward Attacks")]
    public MoveData Forward_LP = new MoveData { moveName = "Stepping Jab", animStateName = "Forward_LP", startupFrames = 4, activeFrames = 3, recoveryFrames = 9, hitstopFrames = 4, damage = 10, baseKnockbackForce = 3f, primaryActiveLimb = BodyPartType.LeftHand, lockMovement = true, canCancelToHeavy = true, hasForwardDash = true, forwardDashImpulse = 9f, slideDecayRate = 11f, enableLollipopping = true, lollipoppingRadius = 2.5f };
    public MoveData Forward_HP = new MoveData { moveName = "Driving Chain Cross", animStateName = "Forward_HP", startupFrames = 12, activeFrames = 4, recoveryFrames = 18, hitstopFrames = 8, damage = 28, baseKnockbackForce = 15f, primaryActiveLimb = BodyPartType.RightHand, lockMovement = true, hasForwardDash = true, forwardDashImpulse = 12f, slideDecayRate = 8f, enableLollipopping = true, lollipoppingRadius = 3.0f, enableLollipoppingDash = true, lollipoppingDashDistance = 1.0f };
    public MoveData Forward_LK = new MoveData { moveName = "Calf-Slicing Low Kick", animStateName = "Forward_LK", startupFrames = 5, activeFrames = 3, recoveryFrames = 14, hitstopFrames = 4, damage = 11, baseKnockbackForce = 2.5f, primaryActiveLimb = BodyPartType.RightShin, lockMovement = true, canCancelToHeavy = true, hasForwardDash = true, forwardDashImpulse = 7f, slideDecayRate = 12f };
    public MoveData Forward_HK = new MoveData { moveName = "Flying Tiger High Knee", animStateName = "Forward_HK", startupFrames = 10, activeFrames = 4, recoveryFrames = 20, hitstopFrames = 10, damage = 30, baseKnockbackForce = 18f, primaryActiveLimb = BodyPartType.RightShin, useSecondaryLimb = true, secondaryActiveLimb = BodyPartType.RightThigh, lockMovement = true, hasForwardDash = true, forwardDashImpulse = 11f, slideDecayRate = 9f, enableLollipopping = true, lollipoppingRadius = 3.2f, enableLollipoppingDash = true, lollipoppingDashDistance = 1.2f };

    [Header("Sò - Backward Attacks")]
    public MoveData Backward_LP = new MoveData { moveName = "Lean-Back Counter Jab", animStateName = "Backward_LP", startupFrames = 4, activeFrames = 3, recoveryFrames = 8, hitstopFrames = 4, damage = 9, baseKnockbackForce = 2.5f, primaryActiveLimb = BodyPartType.LeftHand, lockMovement = true, canCancelToHeavy = true, hasBackwardDash = true, backwardDashImpulse = 6f, slideDecayRate = 12f };
    public MoveData Backward_HP = new MoveData { moveName = "Spinning Back-Elbow", animStateName = "Backward_HP", startupFrames = 11, activeFrames = 4, recoveryFrames = 20, hitstopFrames = 8, damage = 26, baseKnockbackForce = 14f, primaryActiveLimb = BodyPartType.RightForearm, lockMovement = true, hasBackwardDash = true, backwardDashImpulse = 7.5f, slideDecayRate = 10f };
    public MoveData Backward_LK = new MoveData { moveName = "Hopping Shin Check", animStateName = "Backward_LK", startupFrames = 5, activeFrames = 3, recoveryFrames = 12, hitstopFrames = 4, damage = 8, baseKnockbackForce = 2f, primaryActiveLimb = BodyPartType.LeftShin, lockMovement = true, canCancelToHeavy = true, hasBackwardDash = true, backwardDashImpulse = 6.5f, slideDecayRate = 12f };
    public MoveData Backward_HK = new MoveData { moveName = "Axe Kick Counter", animStateName = "Backward_HK", startupFrames = 11, activeFrames = 4, recoveryFrames = 21, hitstopFrames = 8, damage = 27, baseKnockbackForce = 12f, primaryActiveLimb = BodyPartType.RightFoot, lockMovement = true, hasBackwardDash = true, backwardDashImpulse = 7f, slideDecayRate = 10f };

    [Header("Sò - Air Attacks")]
    public MoveData Air_LP = new MoveData { moveName = "Air Jab", animStateName = "Air_LP", startupFrames = 3, activeFrames = 2, recoveryFrames = 7, hitstopFrames = 4, damage = 8, baseKnockbackForce = 2f, primaryActiveLimb = BodyPartType.LeftHand, canCancelToHeavy = true, carriesMomentum = true };
    public MoveData Air_HP = new MoveData { moveName = "Double-Handed Chain Sledgehammer", animStateName = "Air_HP", startupFrames = 12, activeFrames = 4, recoveryFrames = 12, hitstopFrames = 8, damage = 25, baseKnockbackForce = 16f, primaryActiveLimb = BodyPartType.RightHand, useSecondaryLimb = true, secondaryActiveLimb = BodyPartType.LeftHand, carriesMomentum = true };
    public MoveData Air_LK = new MoveData { moveName = "Flying Front Kick", animStateName = "Air_LK", startupFrames = 4, activeFrames = 3, recoveryFrames = 8, hitstopFrames = 4, damage = 8, baseKnockbackForce = 3f, primaryActiveLimb = BodyPartType.RightFoot, canCancelToHeavy = true, carriesMomentum = true };
    public MoveData Air_HK = new MoveData { moveName = "360 Aerial Knee Press & Roundhouse", animStateName = "Air_HK", startupFrames = 10, activeFrames = 5, recoveryFrames = 18, hitstopFrames = 8, damage = 26, baseKnockbackForce = 14f, primaryActiveLimb = BodyPartType.RightShin, useSecondaryLimb = true, secondaryActiveLimb = BodyPartType.LeftShin, carriesMomentum = true };

    [Header("Sò - Crouch Attacks")]
    public MoveData Crouch_LP = new MoveData { moveName = "Crouched Body Punch", animStateName = "Crouch_LP", startupFrames = 3, activeFrames = 2, recoveryFrames = 6, hitstopFrames = 3, damage = 7, baseKnockbackForce = 1.5f, primaryActiveLimb = BodyPartType.LeftHand, lockMovement = true, canCancelToHeavy = true };
    public MoveData Crouch_HP = new MoveData { moveName = "Rising Thai Uppercut", animStateName = "Crouch_HP", startupFrames = 7, activeFrames = 4, recoveryFrames = 18, hitstopFrames = 8, damage = 22, baseKnockbackForce = 16f, primaryActiveLimb = BodyPartType.RightHand, lockMovement = true, knockbackDirection = KnockbackDirectionMode.Up };
    public MoveData Crouch_LK = new MoveData { moveName = "Shin Sweeper", animStateName = "Crouch_LK", startupFrames = 4, activeFrames = 3, recoveryFrames = 8, hitstopFrames = 4, damage = 8, baseKnockbackForce = 2f, primaryActiveLimb = BodyPartType.RightFoot, lockMovement = true, canCancelToHeavy = true };
    public MoveData Crouch_HK = new MoveData { moveName = "Sweeping Low Leg Kick", animStateName = "Crouch_HK", startupFrames = 8, activeFrames = 4, recoveryFrames = 20, hitstopFrames = 8, damage = 24, baseKnockbackForce = 12f, primaryActiveLimb = BodyPartType.RightShin, lockMovement = true };

    [Header("Sò - Sprint Attacks")]
    public MoveData Sprint_LP = new MoveData { moveName = "Drive-By Chain Slash", animStateName = "Sprint_LP", startupFrames = 6, activeFrames = 3, recoveryFrames = 12, hitstopFrames = 4, damage = 12, baseKnockbackForce = 6f, primaryActiveLimb = BodyPartType.RightForearm, canCancelToHeavy = true, carriesMomentum = true, slideDecayRate = 6f };
    public MoveData Sprint_HP = new MoveData { moveName = "Tiger Charge Clothesline", animStateName = "Sprint_HP", startupFrames = 14, activeFrames = 4, recoveryFrames = 22, hitstopFrames = 10, damage = 30, baseKnockbackForce = 18f, primaryActiveLimb = BodyPartType.RightArm, lockMovement = true, carriesMomentum = true, slideDecayRate = 5f, enableLollipopping = true, lollipoppingRadius = 3.5f, enableLollipoppingDash = true, lollipoppingDashDistance = 1.5f };
    public MoveData Sprint_LK = new MoveData { moveName = "Sliding Shin Trip", animStateName = "Sprint_LK", startupFrames = 8, activeFrames = 5, recoveryFrames = 16, hitstopFrames = 6, damage = 14, baseKnockbackForce = 4f, primaryActiveLimb = BodyPartType.RightShin, canCancelToHeavy = true, carriesMomentum = true, slideDecayRate = 4f };
    public MoveData Sprint_HK = new MoveData { moveName = "360 Tornado Kick", animStateName = "Sprint_HK", startupFrames = 12, activeFrames = 6, recoveryFrames = 20, hitstopFrames = 8, damage = 26, baseKnockbackForce = 12f, primaryActiveLimb = BodyPartType.RightShin, useSecondaryLimb = true, secondaryActiveLimb = BodyPartType.LeftShin, lockMovement = true, carriesMomentum = true, slideDecayRate = 5f };

    // --- Internal State ---
    private CombatState currentState = CombatState.Idle;
    private DownedPhase downedPhase = DownedPhase.None;
    private MoveData currentMove;
    private int bouncesThisHit = 0;
    private bool pendingIsBlocked;
private bool lastHitWasSpike = false;
private int lastBounceFrame = -100;
    private int remainingFrames = 0;
    private int hitstopFramesRemaining = 0;
    private float downedLoopTimer = 0f;
    private LaunchedPhase launchedPhase = LaunchedPhase.None;
private bool pendingIsLaunched = false;
private bool pendingIsGroundedDownHit;
private bool pendingGroundedDownHitBounce;
    private bool isInvulnerable = false;

    // --- Deferred Knockback State ---
    private Vector3 pendingKnockbackImpulse;
    private int pendingHitstunFrames;
    private int pendingStruckBodyPartInt;
    private bool pendingIsDowned;

    private bool bufferedLightInput = false;
    private bool bufferedHeavyInput = false;
    private bool hasPendingReaction = false;

    // --- Gimmick Flags ---
    private bool isMaskBroken = false;
    private bool isDiamondStanceActive = false;

    // --- Lookup Maps & Helpers ---
    private readonly Dictionary<BodyPartType, string> hitAnimMap = new();
    private readonly Dictionary<BodyPartType, HitboxLimb> limbHitboxMap = new();
    private PlayerController controller;
    private float frameAccumulator = 0f;
    private const float TARGET_FRAME_TIME = 1f / 60f;

    public CombatState CurrentState => currentState;
    public DownedPhase CurrentDownedPhase => downedPhase;
    public MoveData CurrentMove => currentMove;
    public bool IsMaskBroken => isMaskBroken;
    public float DamageMultiplier => isMaskBroken ? 1.15f : 1.0f;
    public bool IsHitstopped => hitstopFramesRemaining > 0;
    public bool IsInvulnerable => isInvulnerable;
    public bool CanMove => currentState == CombatState.Idle || (currentState == CombatState.Recovery && !currentMove.lockMovement);
    private bool IsAIControlled => TryGetComponent<DummyAI>(out var ai) && ai.enabled;

    private Vector3 currentSlideVelocity;

    private void Awake()
    {
        HitboxLimb[] foundHitboxes = GetComponentsInChildren<HitboxLimb>(true);
        foreach (HitboxLimb hitbox in foundHitboxes)
        {
            limbHitboxMap[hitbox.bodyPart] = hitbox;
        }

        // Lift Unity default 50m/s Rigidbody velocity cap to allow high-damage launches
        if (TryGetComponent<Rigidbody>(out Rigidbody rb))
        {
            rb.maxLinearVelocity = 250f;
        }
    }
    // Cache reference in Start()
private PlayerAudio playerAudio;

    private void Start()
    {
        if (animator == null) animator = GetComponentInChildren<Animator>();
        controller = GetComponent<PlayerController>();

        foreach (var mapping in hitAnimationMappings)
        {
            hitAnimMap[mapping.bodyPart] = mapping.animStateName;
        }
        playerAudio = GetComponent<PlayerAudio>();

    }
    

    private void Update()
    {
        if (hitstopFramesRemaining > 0)
        {
            frameAccumulator += Time.deltaTime;
            while (frameAccumulator >= TARGET_FRAME_TIME)
            {
                frameAccumulator -= TARGET_FRAME_TIME;
                hitstopFramesRemaining--;
            }

            if (animator != null) animator.speed = 0f;

            // --- Manga Hitstop Vibration Jitter ---
            if (isVibrating && visualModelTransform != null)
            {
                Vector3 jitterOffset = Random.insideUnitSphere * vibrationMagnitude;
                jitterOffset.z = 0; // Keep vibration aligned to camera plane
                visualModelTransform.localPosition = originalVisualPos + jitterOffset;
            }

            if (hitstopFramesRemaining <= 0)
            {
                if (animator != null) animator.speed = 1f;

                // Reset Vibration
                if (isVibrating && visualModelTransform != null)
                {
                    visualModelTransform.localPosition = originalVisualPos;
                    isVibrating = false;
                }

                if (hasPendingReaction)
                {
                    hasPendingReaction = false;
                    ExecuteDeferredKnockbackAndReaction();
                }
            }
            return;
        }

        if (IsOwner && currentState == CombatState.Downed && downedPhase == DownedPhase.Loop)
        {
            downedLoopTimer -= Time.deltaTime;
            if (downedLoopTimer <= 0f || CheckAnyGetUpInputPressed())
            {
                TriggerGetUp();
            }
        }
        if (currentState == CombatState.Launched && launchedPhase == LaunchedPhase.Airborne)
        {
            UpdateLaunchedBlendTree();

            if (CheckLaunchedGroundImpact())
            {
                TriggerLaunchedImpact();
            }
        }
        // Guard Regeneration Pipeline
        if (currentGuardHealth < maxGuardHealth && currentState != CombatState.GuardBroken)
        {
            if (guardRegenTimer > 0f)
            {
                guardRegenTimer -= Time.deltaTime;
            }
            else
            {
                currentGuardHealth = Mathf.Min(maxGuardHealth, currentGuardHealth + (guardRegenRate * Time.deltaTime));
            }
        }

        bool isAI = IsAIControlled;
       // ✅ NEW — server also drives state machine for remote players so invuln timing works
        if (IsOwner || IsServer)
        {
            if (currentState != CombatState.Idle)
            {
                frameAccumulator += Time.deltaTime;
                while (frameAccumulator >= TARGET_FRAME_TIME)
                {
                    frameAccumulator -= TARGET_FRAME_TIME;
                    TickCombatFrames();
                }
            }
            else
            {
                frameAccumulator = 0f;
            }
        }
    }

    private void TickCombatFrames()
    {
        if (remainingFrames > 0)
        {
            remainingFrames--;
        }

        switch (currentState)
        {
            case CombatState.Startup:
            if (remainingFrames <= 0)
            {
                currentState = CombatState.Active;
                remainingFrames = currentMove.activeFrames;
                TryExecuteLollipopping(currentMove);
                EnableActiveLimbHitboxes(currentMove);

                if (playerAudio != null)
                {
                    if (currentMove.isGrab) playerAudio.PlayGrabWhiff();
                    else                    playerAudio.PlayWhiff(currentMove.attackTier);
                }
            }
            break;

            case CombatState.Active:
                if (remainingFrames <= 0)
                {
                    DisableAllLimbHitboxes();

                    if (currentMove.canCancelToHeavy && bufferedHeavyInput)
                    {
                        bufferedHeavyInput = false;
                        ExecuteMove(HP_OverheadElbow);
                        return;
                    }

                    currentState = CombatState.Recovery;
                    remainingFrames = currentMove.recoveryFrames;

                    if (currentMove.hasBackwardDash)
                    {
                        currentSlideVelocity = -transform.forward * currentMove.backwardDashImpulse;
                    }
                }
                break;

            case CombatState.Recovery:
            case CombatState.Hitstun:
                if (remainingFrames <= 0)
                {
                    currentState = CombatState.Idle;
                    bufferedLightInput = false;
                    bufferedHeavyInput = false;
                    ResetToLocomotion();
                }
                break;
            case CombatState.Launched:
            if (remainingFrames <= 0)
            {
                if (launchedPhase == LaunchedPhase.Start)
                {
                    EnterLaunchedAirborne();
                }
                else if (launchedPhase == LaunchedPhase.Impact)
                {
                    EnterDownedLoopAfterImpact();
                }
            }
            break;
            case CombatState.Downed:
    // Frame 15 Gate: Cut off invincibility & movement at the halfway mark
    if (downedPhase == DownedPhase.GetUp && isTechRolling)
    {
        int framesPassed = techRollTotalFrames - remainingFrames;
        if (framesPassed >= techRollActiveMoveFrames)
        {
            isInvulnerable = false;
            currentTechRollVelocity = Vector3.zero;
        }
        
    }

    if (remainingFrames <= 0)
    {
        if (downedPhase == DownedPhase.Entry)
        {
            downedPhase = DownedPhase.Loop;
            downedLoopTimer = maxDownedDuration;
            PlayAnimationLocal(animDownedLoop);
        }
        else if (downedPhase == DownedPhase.GetUp)
        {
            isInvulnerable = false;
            isTechRolling = false;
            currentTechRollVelocity = Vector3.zero;
            currentState = CombatState.Idle;
            downedPhase = DownedPhase.None;
            ResetToLocomotion();
        }
    }
    break;
    case CombatState.Grabbed:
    // Holds both attacker and victim in the grabbed state until total frames count down to 0
    if (remainingFrames <= 0)
    {
        isInvulnerable = false;
        currentState = CombatState.Idle;
        ResetToLocomotion();
    }
    break;
    case CombatState.GuardBroken:
    if (remainingFrames <= 0)
    {
        currentState = CombatState.Idle;
        ResetToLocomotion();
    }
    break;
    case CombatState.Parry:
    if (remainingFrames <= 0)
    {
        if (isBlockHeld)
        {
            TransitionToBlockLoop();
        }
        else
        {
            EndBlock();
        }
    }
    break;

case CombatState.Blocking:
    if (!isBlockHeld)
    {
        EndBlock();
    }
    break;
        }
    }
    private void FixedUpdate()
{
    if (IsOwner && currentState == CombatState.Downed && downedPhase == DownedPhase.GetUp && isTechRolling)
    {
        if (TryGetComponent<Rigidbody>(out Rigidbody rb))
        {
            int framesPassed = techRollTotalFrames - remainingFrames;
            if (framesPassed < techRollActiveMoveFrames)
            {
                rb.linearVelocity = new Vector3(currentTechRollVelocity.x, rb.linearVelocity.y, currentTechRollVelocity.z);
            }
            else
            {
                rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
            }
        }
    }
}
public bool ReduceGuardHealth(float amount)
{
    guardRegenTimer = guardRegenDelay; // Reset regen timer on hit
    currentGuardHealth -= amount;

    if (currentGuardHealth <= 0f)
    {
        currentGuardHealth = 0f;
        return true; // Guard is broken!
    }
    return false;
}

    private void ResetToLocomotion()
    {
        bool isGrounded = controller != null && controller.IsGrounded;
        bool isCrouching = controller != null && controller.IsCrouching;

        if (!isGrounded) PlayAnimationLocal("InAir");
        else if (isCrouching) PlayAnimationLocal("Crouch_Idle");
        else if (controller != null && controller.IsSprinting) PlayAnimationLocal("Sprint");
        else PlayAnimationLocal("Locomotion");
    }

/// <summary>
/// Evaluates whether an incoming attack is successfully blocked or parried.
/// Strictly invalidates blocking if airborne, dizzy, downed, launched, hitstunned, or grabbed.
/// </summary>
public bool CheckIsBlocking(BodyPartType attackingLimb, Vector3 attackerPosition, out bool isParry)
{
    isParry = false;

    // 1. STRICT GROUND & STATE GATES
    bool isGrounded = controller != null && controller.IsGrounded;
    if (!isGrounded) return false; // Cannot block in the air

    // Invalid states for blocking
    if (currentState == CombatState.GuardBroken || 
        currentState == CombatState.Downed || 
        currentState == CombatState.Launched || 
        currentState == CombatState.Hitstun || 
        currentState == CombatState.Grabbed)
    {
        return false;
    }

    // Must be actively in Parry or Blocking state
    if (currentState != CombatState.Parry && currentState != CombatState.Blocking) 
        return false;

    // 2. FACING ANGLE CHECK (Attacker must be in front of defender)
    Vector3 dirToAttacker = (attackerPosition - transform.position);
    dirToAttacker.y = 0f;
    if (dirToAttacker.sqrMagnitude > 0.001f)
    {
        dirToAttacker.Normalize();
        if (Vector3.Dot(transform.forward, dirToAttacker) < -0.1f)
        {
            return false; // Attacker is strictly behind defender -> Block fails
        }
    }

    // 3. PERFECT PARRY
    if (currentState == CombatState.Parry)
    {
        isParry = true;
        return true;
    }

    // 4. HIGH / LOW GUARD MATCH
    bool isLowAttack = IsLegLimb(attackingLimb);
    bool isCrouching = controller != null && controller.IsCrouching;

    if (isLowAttack)
    {
        return isCrouching; // Low attacks require crouching block
    }

    return true;
}

/// <summary>
/// Overload fallback for simple 1-parameter block checks.
/// </summary>
public bool CheckIsBlocking(out bool isParry)
{
    return CheckIsBlocking(BodyPartType.Torso, transform.position - transform.forward, out isParry);
}


[ClientRpc]
public void TriggerGuardBreakClientRpc(int stunFrames = 90)
{
    isBlockHeld = false; // <--- FORCE CLEAR BLOCK INPUT
    currentState = CombatState.GuardBroken;
    remainingFrames = stunFrames;
    isInvulnerable = false;
    currentGuardHealth = maxGuardHealth;
    DisableAllLimbHitboxes();

    if (TryGetComponent<Rigidbody>(out Rigidbody rb))
    {
        rb.linearVelocity = Vector3.zero;
    }

    PlayAnimationLocal(animGuardBreak);
    if (playerAudio != null) playerAudio.PlayGuardBreak();  // ✅ ADD
}
[ClientRpc]
public void TriggerParrySuccessClientRpc()
{
    // 1. Freeze Defender (Local Player)
    TriggerLocalHitstop(14);

    // 2. Play Parry SFX
    if (combatAudioSource != null && parrySuccessSFX != null)
    {
        combatAudioSource.PlayOneShot(parrySuccessSFX);
    }

    // 3. Camera Pulse Zoom & Heavy Shake
    if (TargetingCamera.Instance != null && IsOwner)
    {
        TargetingCamera.Instance.TriggerParryZoom(zoomAmountDegrees: 15f, shakeIntensity: 14f);
    }

    // 4. JJBA Color Inversion & Palette Shift
    if (ImpactPostProcessingManager.Instance != null)
    {
        ImpactPostProcessingManager.Instance.TriggerParryPaletteFlip();
    }
}
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void ApplyParryHitstopToAttackerServerRpc(ulong attackerId, int freezeFrames)
    {
        PlayerCombat[] allCombats = GameObject.FindObjectsByType<PlayerCombat>(FindObjectsSortMode.None);
        foreach (var c in allCombats)
        {
            if (c.OwnerClientId == attackerId)
            {
                c.TriggerLocalHitstopClientRpc(freezeFrames);
                break;
            }
        }
    }

    [ClientRpc]
    public void TriggerLocalHitstopClientRpc(int frames)
    {
        TriggerLocalHitstop(frames);
    }

[Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
private void ApplyParryDizzyToAttackerServerRpc(ulong attackerId)
{
    PlayerCombat[] allCombats = GameObject.FindObjectsByType<PlayerCombat>(FindObjectsSortMode.None);
    foreach (var c in allCombats)
    {
        if (c.OwnerClientId == attackerId)
        {
            // Forces attacker into GuardBreak_Dizzy for 120 frames (2 full loops)
            c.TriggerGuardBreakClientRpc(120);
            break;
        }
    }
}
    private bool IsLegLimb(BodyPartType limb)
    {
        return limb == BodyPartType.LeftThigh || limb == BodyPartType.RightThigh ||
               limb == BodyPartType.LeftShin || limb == BodyPartType.RightShin ||
               limb == BodyPartType.LeftFoot || limb == BodyPartType.RightFoot;
    }

public void TriggerLocalHitstop(int frames)
{
    if (frames <= 0) return;

    hitstopFramesRemaining = frames;
    hasPendingReaction = false; // Attacker side hitstop

    DisableAllLimbHitboxes();

    // Start Model Vibration on heavy hitstops
    if (enableHitstopVibration && visualModelTransform != null && frames >= 6)
    {
        if (!isVibrating) originalVisualPos = visualModelTransform.localPosition;
        isVibrating = true;
    }
}

private void ExecuteDeferredKnockbackAndReaction()
{
    // 1. Fetch Rigidbody once at top of scope
    bool hasRb = TryGetComponent<Rigidbody>(out Rigidbody rb);

    if (hasRb && pendingKnockbackImpulse.sqrMagnitude > 0.01f)
    {
        rb.WakeUp();
    }

    // 2. BLOCKED HIT PATH: PURE HORIZONTAL PUSHBACK
    if (pendingIsBlocked)
    {
        if (hasRb && pendingKnockbackImpulse.sqrMagnitude > 0.01f)
        {
            Vector3 v = rb.linearVelocity;
            v.x = pendingKnockbackImpulse.x;
            v.z = pendingKnockbackImpulse.z;
            rb.linearVelocity = v;
        }

        if (currentState == CombatState.Blocking || currentState == CombatState.Parry)
        {
            currentState = CombatState.Blocking;
            PlayAnimationLocal(animBlockLoop);
        }
        return;
    }

    if (!pendingIsBlocked)
    {
        isBlockHeld = false; // Force clear block input on unblocked hit
    }

    // 3. UNBLOCKED HIT REACTIONS
    if (hasRb && pendingKnockbackImpulse.sqrMagnitude > 0.01f)
    {
        rb.position += Vector3.up * 0.15f;
        Physics.SyncTransforms();

        Vector3 v = pendingKnockbackImpulse;

        if (controller != null && Mathf.Abs(v.y) > 0.1f)
        {
            v.y *= controller.VerticalTimeScale;
        }

        rb.linearVelocity = v; // Full 3D launch velocity
    }

    if (pendingIsLaunched)
    {
        currentState = CombatState.Launched;
        bufferedLightInput = false;
        bufferedHeavyInput = false;

        if (hasRb)
        {
            rb.position += Vector3.up * 0.25f;
            Physics.SyncTransforms();
        }

        if (lastHitWasSpike)
        {
            if (launchedPhase != LaunchedPhase.Airborne)
            {
                launchedPhase = LaunchedPhase.Airborne;
                remainingFrames = 0;
                UpdateLaunchedBlendTree();
                PlayAnimationLocal(animLaunchedLoop);
            }
        }
        else
        {
            launchedPhase = LaunchedPhase.Start;
            remainingFrames = launchedStartFrames;
            PlayAnimationLocal(animLaunchedStart);

            bool usesFrameTick = IsOwner || (IsServer && IsAIControlled);
            if (!usesFrameTick)
            {
                CancelInvoke(nameof(EnterLaunchedAirborne));
                Invoke(nameof(EnterLaunchedAirborne), launchedStartFrames / 60f);
            }
        }
    }
    else if (pendingIsGroundedDownHit)
    {
        if (pendingGroundedDownHitBounce)
            EnterLaunchedFromGroundedBounce(pendingKnockbackImpulse); // <--- PASSED IMPULSE HERE
        else
            EnterDownedFromGroundedHit();
    }
    else
    {
        currentState = CombatState.Hitstun;
        remainingFrames = Mathf.Max(1, pendingHitstunFrames);
        BodyPartType struckPart = (BodyPartType)pendingStruckBodyPartInt;
        if (hitAnimMap.TryGetValue(struckPart, out string hitAnim) && !string.IsNullOrEmpty(hitAnim))
            PlayAnimationLocal(hitAnim);
    }
}


private void TriggerGetUp()
{
    downedPhase = DownedPhase.GetUp;
    Vector2 input = GetMoveInputSafe();
    string selectedAnim = animDownedGetUp;
    isTechRolling = false;
    currentTechRollVelocity = Vector3.zero;

    // 1. Check Directional Roll Triggers (Left, Right, Back)
    if (input.x < -0.3f)
    {
        selectedAnim = animTechRollLeft;
        currentTechRollVelocity = -transform.right * techRollSpeed;
        isTechRolling = true;
    }
    else if (input.x > 0.3f)
    {
        selectedAnim = animTechRollRight;
        currentTechRollVelocity = transform.right * techRollSpeed;
        isTechRolling = true;
    }
    else if (input.y < -0.3f)
    {
        selectedAnim = animTechRollBack;
        currentTechRollVelocity = -transform.forward * techRollSpeed;
        isTechRolling = true;
    }

    // 2. Setup Frames & Invincibility
    if (isTechRolling)
    {
        
        remainingFrames = techRollTotalFrames;
        isInvulnerable = true;
        if (playerAudio != null) playerAudio.PlayTechRoll();            // ✅ ADD
    }
    else
    {
        // Forward (input.y > 0.3f), Jump, or Neutral stick -> Standard Get-Up
        remainingFrames = downedGetUpFrames;
        isInvulnerable = true;
    }

    // 3. Play & Sync Animation across Network
    PlayAnimationLocal(selectedAnim);
    if (IsServer)
        PlayAttackAnimationClientRpc(selectedAnim);
    else if (IsOwner)
        PlayAttackAnimationServerRpc(selectedAnim);
}

    private bool CheckAnyGetUpInputPressed()
    {
        if (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame) return true;
        if (Gamepad.current != null && Gamepad.current.wasUpdatedThisFrame) return true;

        Vector2 input = GetMoveInputSafe();
        if (input.sqrMagnitude > 0.1f) return true;

        return false;
    }
    private void EnterLaunchedAirborne()
{
    if (currentState != CombatState.Launched || launchedPhase != LaunchedPhase.Start) return;
    launchedPhase = LaunchedPhase.Airborne;
    UpdateLaunchedBlendTree();             // set the param before playing so the first frame is correct
    PlayAnimationLocal(animLaunchedLoop);
}

private void UpdateLaunchedBlendTree()
{
    if (animator == null) return;
    if (!TryGetComponent<Rigidbody>(out Rigidbody rb)) return;

    // Normalized: 0 = fully downward pose, 1 = fully upward pose
    float normalized = Mathf.InverseLerp(
        launchBlendMaxDownVelocity,
        launchBlendMaxUpVelocity,
        rb.linearVelocity.y);

    animator.SetFloat(animatorLaunchVelocityParam, normalized);
}

private bool CheckLaunchedGroundImpact()
{
    if (!TryGetComponent<Rigidbody>(out Rigidbody rb)) return false;

    // Not yet falling — still climbing
    if (rb.linearVelocity.y > 0.5f) return false;

    // Owner path: controller already tracks ground state
    if (IsOwner && controller != null && controller.IsGrounded) return true;

    // Fallback for non-owners (and safety on owner during fast falls)
    return Physics.Raycast(
        transform.position,
        Vector3.down,
        1.3f,
        ~(1 << gameObject.layer),
        QueryTriggerInteraction.Ignore);
}

private void TriggerLaunchedImpact()
{
    if (currentState != CombatState.Launched || launchedPhase != LaunchedPhase.Airborne) return;
    if (Time.frameCount == lastBounceFrame) return;   // prevent double-fire from Update + OnCollisionEnter

    TryGetComponent<Rigidbody>(out Rigidbody rb);

    bool bounceAllowed = enableBounce
        && bouncesThisHit < maxBouncesPerHit
        && (lastHitWasSpike ? bounceOnDownSpikes : bounceOnUpLaunchers);

    if (bounceAllowed && rb != null)
    {
        float impactSpeed = Mathf.Abs(rb.linearVelocity.y);
        float timeScale = controller != null ? controller.VerticalTimeScale : 1f;
        float effectiveGravity = Mathf.Abs(Physics.gravity.y) * (timeScale * timeScale);

        if (effectiveGravity > 0.01f)
        {
            float impactHeightEquiv = (impactSpeed * impactSpeed) / (2f * effectiveGravity);

            if (impactHeightEquiv >= bounceMinHeight)
            {
                float bounceHeight = Mathf.Max(bounceMinHeight, impactHeightEquiv * bounceAmplification);
                float bounceVel = Mathf.Sqrt(2f * effectiveGravity * bounceHeight);

                // Lift out of ground before applying velocity (same pattern as the launch fix)
                rb.position += Vector3.up * bounceLiftHeight;
                if (playerAudio != null) playerAudio.PlayGroundBounce();  

                Vector3 v = rb.linearVelocity;
                v.y = bounceVel;          // horizontal preserved
                rb.linearVelocity = v;

                Physics.SyncTransforms();

                bouncesThisHit++;
                lastBounceFrame = Time.frameCount;
                UpdateLaunchedBlendTree();

                Debug.Log($"[BOUNCE] impactV={impactSpeed:F1} heightEq={impactHeightEquiv:F2} " +
                          $"bounceHeight={bounceHeight:F2} bounceVel={bounceVel:F1} " +
                          $"count={bouncesThisHit}/{maxBouncesPerHit}");
                return;
            }
        }
    }
    if (playerAudio != null)
    {
        if (lastHitWasSpike) playerAudio.PlayGroundSpike();             // ✅ ADD
        else                 playerAudio.PlayGroundSpike();             // reuse for generic slam (or split if you have a separate "slam" clip)
    }

    // Normal impact — no bounce
    launchedPhase = LaunchedPhase.Impact;
    remainingFrames = launchedDownedFrames;
    isInvulnerable = true;
    PlayAnimationLocal(animLaunchedDowned);

    if (rb != null) rb.linearVelocity = Vector3.zero;

    bool usesFrameTick = IsOwner || (IsServer && IsAIControlled);
    if (!usesFrameTick)
    {
        CancelInvoke(nameof(EnterDownedLoopAfterImpact));
        Invoke(nameof(EnterDownedLoopAfterImpact), launchedDownedFrames / 60f);
    }
}

private void EnterDownedLoopAfterImpact()
{
    if (currentState != CombatState.Launched || launchedPhase != LaunchedPhase.Impact) return;

    isInvulnerable = true;
    currentState = CombatState.Downed;
    downedPhase = DownedPhase.Loop;
    downedLoopTimer = maxDownedDuration;
    remainingFrames = 0;
    PlayAnimationLocal(animDownedLoop);
}
private void EnterLaunchedFromGroundedBounce(Vector3 incomingKnockback)
{
    currentState = CombatState.Launched;
    launchedPhase = LaunchedPhase.Airborne; // Transition directly to Airborne so bounce height resolves naturally
    remainingFrames = 0;
    bouncesThisHit = maxBouncesPerHit;
    lastHitWasSpike = true;
    bufferedLightInput = false;
    bufferedHeavyInput = false;
    hasPendingReaction = false;

    if (TryGetComponent<Rigidbody>(out Rigidbody rb))
    {
        rb.WakeUp();
        // Lift off ground surface so ground detection triggers cleanly on descent
        rb.position += Vector3.up * 0.35f;

        float downwardForce = Mathf.Abs(incomingKnockback.y);
        float excess = Mathf.Max(0f, downwardForce - groundedDownHitBounceThreshold);
        float bounceHeight = groundedDownHitBounceHeight + (excess * groundedDownHitBounceExcessScaling);
        float timeScale = controller != null ? controller.VerticalTimeScale : 2.0f;
        float effectiveGravity = Mathf.Abs(Physics.gravity.y) * (timeScale * timeScale);
        float bounceVelY = Mathf.Sqrt(2f * effectiveGravity * bounceHeight);

        Vector3 bounceVelocity = new Vector3(incomingKnockback.x * 0.75f, bounceVelY, incomingKnockback.z * 0.75f);
        rb.linearVelocity = bounceVelocity;
        Physics.SyncTransforms();
    }

    UpdateLaunchedBlendTree();
    PlayAnimationLocal(animLaunchedLoop);
}
private void EnterDownedFromGroundedHit()
{
    if (playerAudio != null) playerAudio.PlayGroundSpike();         // ✅ ADD
    currentState = CombatState.Downed;
    downedPhase = DownedPhase.Entry;
    remainingFrames = downedEntryFrames;
    isInvulnerable = true;              // safe during the fall-to-ground phase

    bufferedLightInput = false;
    bufferedHeavyInput = false;
    hasPendingReaction = false;

    PlayAnimationLocal(animDownedFromGroundedHit);

    bool usesFrameTick = IsOwner || (IsServer && IsAIControlled);
    if (!usesFrameTick)
    {
        CancelInvoke(nameof(EnterDownedLoopFromEntry));
        Invoke(nameof(EnterDownedLoopFromEntry), downedEntryFrames / 60f);
    }
}

private void EnterDownedLoopFromEntry()
{
    if (currentState != CombatState.Downed || downedPhase != DownedPhase.Entry) return;
    downedPhase = DownedPhase.Loop;
    downedLoopTimer = maxDownedDuration;
    PlayAnimationLocal(animDownedLoop);
}

private void OnCollisionEnter(Collision collision)
{
    // Backup for fast-fall where the raycast might skip a frame
    if (currentState != CombatState.Launched || launchedPhase != LaunchedPhase.Airborne) return;

    for (int i = 0; i < collision.contactCount; i++)
    {
        if (collision.GetContact(i).normal.y > 0.5f)
        {
            TriggerLaunchedImpact();
            return;
        }
    }
}

private bool ShouldUseVerticalLollipop(MoveData move)
{
    // Auto-enable for any airborne attack — covers every aerial move with zero config
    if (controller != null && !controller.IsGrounded) return true;
    // Explicit override for grounded moves that want vertical reach
    return move.enableVerticalLollipopping;
}

private void TryExecuteLollipopping(MoveData move)
{
    if (!move.enableLollipopping) return;

    bool useVertical = ShouldUseVerticalLollipop(move);
    float searchRadius = move.lollipoppingRadius > 0.1f ? move.lollipoppingRadius : 2.5f;
    float verticalRange = useVertical
        ? (move.lollipoppingVerticalRange > 0.01f ? move.lollipoppingVerticalRange : searchRadius)
        : 0f;
    float maxAngle = move.lollipoppingMaxAngle > 0f ? move.lollipoppingMaxAngle : 45f;

    Transform target = FindLollipoppingTarget(searchRadius, verticalRange, maxAngle,
                                              out Vector3 dirToTarget3D);

    if (target == null) return;

    // 1. Horizontal rotation always
    Vector3 dirFlat = new Vector3(dirToTarget3D.x, 0f, dirToTarget3D.z);
    if (dirFlat.sqrMagnitude > 0.001f)
        transform.rotation = Quaternion.LookRotation(dirFlat.normalized);

    // 2. Vertical snap (aerial only)
    Vector3 snapOffset = Vector3.zero;
    if (useVertical)
    {
        float snapCap = move.lollipoppingVerticalSnap > 0f ? move.lollipoppingVerticalSnap : 0.4f;
        snapOffset.y = Mathf.Clamp(dirToTarget3D.y, -snapCap, snapCap);
    }

    // 3. Dash toward the target
    if (move.enableLollipoppingDash && move.lollipoppingDashDistance > 0f)
    {
        Vector3 dashDir = useVertical ? dirToTarget3D : dirFlat;
        dashDir.Normalize();

        float distanceToTarget = dirToTarget3D.magnitude;
        float maxPermittedStep = Mathf.Max(0f, distanceToTarget - 0.8f);
        float actualDashDistance = Mathf.Min(move.lollipoppingDashDistance, maxPermittedStep);

        if (actualDashDistance > 0.01f)
            snapOffset += dashDir * actualDashDistance;
    }

    if (snapOffset.sqrMagnitude > 0.0001f)
    {
        Vector3 targetPosition = transform.position + snapOffset;
        if (TryGetComponent<Rigidbody>(out Rigidbody rb)) rb.MovePosition(targetPosition);
        else transform.position = targetPosition;
    }
}

private Transform FindLollipoppingTarget(float radius, float verticalRange, float maxHalfAngleDegrees,
                                          out Vector3 dirToTarget3D)
{
    dirToTarget3D = Vector3.zero;

    Vector3 forwardFlat = transform.forward;
    forwardFlat.y = 0f;
    if (forwardFlat.sqrMagnitude < 0.0001f) forwardFlat = Vector3.forward;
    forwardFlat.Normalize();

    float cosThreshold = Mathf.Cos(maxHalfAngleDegrees * Mathf.Deg2Rad);
    Vector3 searchCenter = transform.position + transform.forward * 0.5f;

    // Capsule search: cylinder of height 2*verticalRange, radius = horizontal radius.
    // When verticalRange = 0 this degenerates to a sphere, matching the old behavior.
    Collider[] hits = Physics.OverlapCapsule(
        searchCenter - Vector3.up * verticalRange,
        searchCenter + Vector3.up * verticalRange,
        radius,
        ~0,
        QueryTriggerInteraction.Collide);

    Transform bestTarget = null;
    float minScore = float.MaxValue;

    foreach (var hit in hits)
    {
        if (hit.transform.root == transform.root) continue;
        if (!hit.TryGetComponent<Health>(out var hp) || hp.isDead.Value) continue;

        Vector3 toTarget = hp.transform.position - transform.position;
        Vector3 toFlat = new Vector3(toTarget.x, 0f, toTarget.z);
        float horizontalDist = toFlat.magnitude;
        float verticalDist = Mathf.Abs(toTarget.y);

        // Horizontal cone check
        if (horizontalDist > 0.001f)
        {
            Vector3 dirFlat = toFlat / horizontalDist;
            if (Vector3.Dot(forwardFlat, dirFlat) < cosThreshold) continue;
        }
        else if (verticalRange <= 0.01f)
        {
            // Directly above/below, and no vertical lollipop available — skip
            continue;
        }

        // Vertical range gate
        if (verticalRange > 0.01f && verticalDist > verticalRange) continue;

        // Score: horizontal dominates, vertical is weighted lower so a
        // target 0.5m below + 1.5m forward beats one 2m below + 0.2m forward
        float score = verticalRange > 0.01f
            ? Mathf.Sqrt(horizontalDist * horizontalDist + verticalDist * verticalDist * 0.4f)
            : horizontalDist;

        if (score < minScore)
        {
            minScore = score;
            bestTarget = hp.transform;
            dirToTarget3D = toTarget;
        }
    }

    return bestTarget;
}
   private void EnableActiveLimbHitboxes(MoveData move)
    {
        float thickness = move.hitboxThicknessMultiplier > 0.1f ? move.hitboxThicknessMultiplier : 1.2f;
        if (limbHitboxMap.TryGetValue(move.primaryActiveLimb, out var primaryHitbox))
        {
            primaryHitbox.ActivateHitbox(thickness);
        }
        if (move.useSecondaryLimb && limbHitboxMap.TryGetValue(move.secondaryActiveLimb, out var secondaryHitbox))
        {
            secondaryHitbox.ActivateHitbox(thickness);
        }
    }
    private void DisableAllLimbHitboxes()
    {
        foreach (var hitbox in limbHitboxMap.Values)
        {
            hitbox.DeactivateHitbox();
        }
    }
/// <summary>
/// Inside RegisterLimbHit when a heavy attack connects with an opponent:
/// </summary>
public void OnHeavyAttackHitConnect(Vector3 impactPoint)
{
    // Plays Sound 2 (Heavy Hit) IN ADDITION to Sound 1 (Woosh already playing from swing)
    if (combatAudioSource != null && heavyImpactSFX != null)
    {
        combatAudioSource.PlayOneShot(heavyImpactSFX);
    }
}
[Header("Tier Configuration Reference")]
[Tooltip("Global tier data asset for resolving damage and knockback stats.")]
public MoveTierConfig moveTierConfig;

public int GetMoveDamage(MoveData move)
{
    if (move.damage > 0)
        return move.damage;

    if (moveTierConfig != null)
        return moveTierConfig.GetStats(move.attackTier).baseDamage;

    return move.attackTier switch
    {
        AttackTier.Light   => 8,
        AttackTier.Medium  => 16,
        AttackTier.Heavy   => 26,
        AttackTier.Special => 32,
        _ => 10
    };
}

public float GetMoveBaseKnockback(MoveData move)
{
    if (move.baseKnockbackForce > 0f)
        return move.baseKnockbackForce;

    if (moveTierConfig != null)
        return moveTierConfig.GetStats(move.attackTier).baseKnockbackForce;

    return move.attackTier switch
    {
        AttackTier.Light   => 2.5f,
        AttackTier.Medium  => 6.0f,
        AttackTier.Heavy   => 12.0f,
        AttackTier.Special => 16.0f,
        _ => 5.0f
    };
}

public float GetMoveKnockbackScaling(MoveData move)
{
    if (move.knockbackScaling > 0f)
        return move.knockbackScaling;

    if (moveTierConfig != null)
        return moveTierConfig.GetStats(move.attackTier).knockbackScaling;

    return move.attackTier switch
    {
        AttackTier.Light   => 0.05f,
        AttackTier.Medium  => 0.12f,
        AttackTier.Heavy   => 0.22f,
        AttackTier.Special => 0.28f,
        _ => 0.1f
    };
}
[Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
private void TriggerGrabServerRpc(
    ulong victimNetworkObjectId,
    string attackerAnim,
    string victimAnim,
    Vector3 knockbackDir,
    float force,
    int damage)
{
    if (NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(victimNetworkObjectId, out var netObj))
    {
        if (netObj.TryGetComponent<Health>(out var victimHealth))
        {
            ExecuteGrabSequenceClientRpc(victimNetworkObjectId, attackerAnim, victimAnim);
            StartCoroutine(ProcessGrabSequenceCoroutine(victimHealth, currentMove, knockbackDir, force, damage));
        }
    }
}
private System.Collections.IEnumerator ProcessGrabSequenceCoroutine(Health victimHealth, MoveData move, Vector3 knockbackDir, float force, int damage)
{
    const float SECONDS_PER_FRAME = 1f / 60f;

    float timeToDamage = move.grabDamageFrame * SECONDS_PER_FRAME;                           // Frame 30 (~0.50s)
    float timeToRelease = (move.grabReleaseFrame - move.grabDamageFrame) * SECONDS_PER_FRAME; // Frame 48 (~0.30s later)

    // 1. Wait until Frame 30 -> Apply Damage Percent
    yield return new WaitForSeconds(timeToDamage);

    if (victimHealth != null && !victimHealth.isDead.Value)
    {
        victimHealth.TakeDamage(
            damage,
            Vector3.zero,
            0f,
            OwnerClientId,
            hitstopFrames: 0,
            hitstunFrames: 0,
            struckBodyPart: BodyPartType.Torso,
            attackingLimb: move.primaryActiveLimb,
            attackerPosition: transform.position,
            isUnblockable: true
        );
    }

    // 2. Wait until Frame 48 -> Force Victim directly into Downed State with Knockback
    yield return new WaitForSeconds(timeToRelease);

    if (victimHealth != null && !victimHealth.isDead.Value)
    {
        if (victimHealth.TryGetComponent<PlayerCombat>(out var victimCombat))
        {
            Vector3 finalKnockback = knockbackDir * force;
            victimCombat.ForceDownedFromGrabClientRpc(finalKnockback, hitstop: 4);
        }
    }
}
[ClientRpc]
public void ForceDownedFromGrabClientRpc(Vector3 knockbackImpulse, int hitstop)
{
    // 1. Set hitstop freeze & clear grabbed state
    hitstopFramesRemaining = hitstop;
    isInvulnerable = true; // Invulnerable during fall/entry phase
    currentState = CombatState.Downed;
    downedPhase = DownedPhase.Entry;
    remainingFrames = downedEntryFrames; // 18 frames entry phase

    // 2. Apply pushback impulse so victim slides back onto the ground
    if (TryGetComponent<Rigidbody>(out Rigidbody rb))
    {
        rb.WakeUp();
        rb.position += Vector3.up * 0.1f;
        Physics.SyncTransforms();
        rb.linearVelocity = knockbackImpulse;
    }

    // 3. Play entry ground collapse animation
    PlayAnimationLocal(animDownedFromGroundedHit);
}// Inside PlayerCombat.cs -> RegisterLimbHit(...)
public void RegisterLimbHit(HurtboxLimb struckHurtbox, BodyPartType attackingLimb, Vector3 impactPoint)
{
    if (!IsOwner) return;

    currentSlideVelocity = Vector3.zero;
    Health victimHealth = struckHurtbox.OwnerHealth;

    // Resolve base damage through attack tier system
    int rawDamage = GetMoveDamage(currentMove);
    int baseDamage = Mathf.RoundToInt(rawDamage * DamageMultiplier);
    int finalDamage = Mathf.RoundToInt(baseDamage * struckHurtbox.damageMultiplier);
    int victimAccumulatedDamage = victimHealth.AccumulatedDamage + finalDamage;

    Vector3 knockbackDir = CalculateKnockbackDirection(currentMove.knockbackDirection, impactPoint, victimHealth.transform);
    float finalForce = CalculateScaledKnockbackForce(currentMove, victimAccumulatedDamage);
    int scaledHitstop = CalculateScaledHitstop(currentMove, finalForce, victimAccumulatedDamage);
    int scaledHitstun = Mathf.Clamp(Mathf.RoundToInt(21 + finalForce * 0.6f), 21, 90);

    Vector3 predictedKillPoint;
    bool isLethalHit = PredictIsLethalKnockback(victimHealth, knockbackDir, finalForce, scaledHitstun, out predictedKillPoint);

    if (isLethalHit && FatalBlowManager.Instance != null)
    {
        if (playerAudio != null)
         playerAudio.PlayImpact(currentMove.attackTier);

        FatalBlowManager.Instance.TriggerFatalBlowSequence(
            this.gameObject,
            victimHealth.gameObject,
            impactPoint,
            predictedKillPoint,
            heavyImpactSFX,
            onFreezeComplete: () =>
            {
                ExecuteLimbHitResolution(victimHealth, struckHurtbox, attackingLimb,
                                         knockbackDir, finalForce, finalDamage,
                                         scaledHitstop, scaledHitstun);
            }
        );
        return;
    }
   // Inside PlayerCombat.cs -> RegisterLimbHit(...)
if (currentMove.isGrab)
{
    string attackerAnim = !string.IsNullOrEmpty(currentMove.attackerGrabAnimName) 
        ? currentMove.attackerGrabAnimName 
        : "Ability_Forward_Success";

    if (IsServer)
    {
        ExecuteGrabSequenceClientRpc(
            victimHealth.NetworkObjectId,
            attackerAnim,
            currentMove.victimGrabAnimName
        );

        StartCoroutine(ProcessGrabSequenceCoroutine(victimHealth, currentMove, knockbackDir, finalForce, finalDamage));
    }
    else
    {
        TriggerGrabServerRpc(
            victimHealth.NetworkObjectId,
            attackerAnim,
            currentMove.victimGrabAnimName,
            knockbackDir,
            finalForce,
            finalDamage
        );
    }
    return;
}

    if (playerAudio != null)
     playerAudio.PlayImpact(currentMove.attackTier);

    ExecuteLimbHitResolution(victimHealth, struckHurtbox, attackingLimb,
                             knockbackDir, finalForce, finalDamage,
                             scaledHitstop, scaledHitstun);
}

private void ExecuteLimbHitResolution(
    Health victimHealth, 
    HurtboxLimb struckHurtbox, 
    BodyPartType attackingLimb, 
    Vector3 knockbackDir, 
    float finalForce, 
    int finalDamage, 
    int scaledHitstop, 
    int scaledHitstun)
{
    TriggerLocalHitstop(scaledHitstop);
    if (TargetingCamera.Instance != null)
        TargetingCamera.Instance.TriggerHitShake(knockbackDir * finalForce, finalForce);
    if (ImpactPostProcessingManager.Instance != null)
        ImpactPostProcessingManager.Instance.TriggerImpactShock(finalForce);

    if (IsServer)
    {
        victimHealth.TakeDamage(
            finalDamage,
            knockbackDir,
            finalForce,
            NetworkObjectId, // Pass attacker's unique NetworkObjectId
            scaledHitstop,
            scaledHitstun,
            struckHurtbox.bodyPart,
            attackingLimb,
            transform.position,
            currentMove.isUnblockable
        );
    }
    else
    {
        ProcessLimbHitServerRpc(
            victimHealth.NetworkObjectId,
            finalDamage,
            knockbackDir,
            finalForce,
            scaledHitstop,
            (int)struckHurtbox.bodyPart,
            (int)attackingLimb,
            scaledHitstun,
            currentMove.isUnblockable
        );
    }
}
[Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
private void ProcessLimbHitServerRpc(
    ulong victimNetworkObjectId,
    int damage,
    Vector3 knockbackDir,
    float force,
    int hitstopFrames,
    int struckBodyPartInt,
    int attackingLimbInt,
    int hitstunFrames,
    bool isUnblockable)
{
    if (NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(victimNetworkObjectId, out var netObj))
    {
        if (netObj.TryGetComponent<Health>(out var victimHealth))
        {
            BodyPartType struckBodyPart = (BodyPartType)struckBodyPartInt;
            BodyPartType attackingLimb = (BodyPartType)attackingLimbInt;
            victimHealth.TakeDamage(damage, knockbackDir, force, NetworkObjectId, hitstopFrames, hitstunFrames, struckBodyPart, attackingLimb, transform.position, isUnblockable);
        }
    }
}



[ClientRpc]

public void ApplyHitstopAndKnockbackClientRpc(
    int hitstopFrames,
    Vector3 knockbackImpulse,
    int hitstunFrames,
    int struckBodyPartInt,
    bool isDowned,
    bool isBlocked = false)
{
    hitstopFramesRemaining = hitstopFrames;
    pendingKnockbackImpulse = knockbackImpulse;
    pendingHitstunFrames = hitstunFrames;
    pendingStruckBodyPartInt = struckBodyPartInt;
    pendingIsDowned = isDowned;
    pendingIsBlocked = isBlocked;
    bouncesThisHit = 0;
    lastHitWasSpike = knockbackImpulse.y < -0.1f;
    float forceMagnitude = knockbackImpulse.magnitude;

    if (TargetingCamera.Instance != null && !IsOwner)
    {
        TargetingCamera.Instance.TriggerHitShake(knockbackImpulse, forceMagnitude);
    }
    if (ImpactPostProcessingManager.Instance != null && !IsOwner)
    {
        ImpactPostProcessingManager.Instance.TriggerImpactShock(forceMagnitude);
    }

    bool isAirborne = IsCurrentlyAirborne();
    float impulseMag = pendingKnockbackImpulse.magnitude;
    bool isUpHit = pendingKnockbackImpulse.y > 0.1f;
    bool isDownwardDominant = impulseMag > 0.5f && (pendingKnockbackImpulse.y / impulseMag) < -0.35f;
    float downwardMag = Mathf.Max(0f, -pendingKnockbackImpulse.y);
    bool isDownHitWhileAirborne = isDownwardDominant && isAirborne;
    bool isDownHitWhileGrounded = isDownwardDominant && !isAirborne && !pendingIsDowned
                                && downwardMag >= groundedDownHitDownedThreshold;

    if (isBlocked)
    {
        pendingIsLaunched = false;
        pendingIsGroundedDownHit = false;
        pendingGroundedDownHitBounce = false;
    }
    else
    {
        pendingIsLaunched = (isUpHit || isDownHitWhileAirborne) && !pendingIsDowned;
        pendingIsGroundedDownHit = isDownHitWhileGrounded;
        pendingGroundedDownHitBounce = isDownHitWhileGrounded && downwardMag >= groundedDownHitBounceThreshold;
    }

    hasPendingReaction = true;
    DisableAllLimbHitboxes();

    if (hitstopFrames <= 0)
    {
        hasPendingReaction = false;
        ExecuteDeferredKnockbackAndReaction();
    }
}
private bool IsCurrentlyAirborne()
{
    // Airborne if there's no ground directly below.
    // Uses position (synced across clients) instead of controller.IsGrounded
    // (which is stuck false on the server for remote players).
    Vector3 checkOrigin = transform.position + Vector3.up * 0.1f;
    float checkDist = 1.4f;
    LayerMask effectiveLayer = ~(1 << gameObject.layer);
    return !Physics.Raycast(checkOrigin, Vector3.down, checkDist, effectiveLayer, QueryTriggerInteraction.Ignore);
}
/// <summary>
/// Resolves 3D Hybrid Knockback Vectors based on Move Direction.
/// </summary>
public Vector3 CalculateKnockbackDirection(KnockbackDirectionMode mode, Vector3 impactPoint, Transform victimTransform)
{
    switch (mode)
    {
        case KnockbackDirectionMode.Front: return transform.forward;
        case KnockbackDirectionMode.Right: return transform.right;
        case KnockbackDirectionMode.Left:  return -transform.right;
        case KnockbackDirectionMode.Up:    return Vector3.up;
        case KnockbackDirectionMode.Down:  return Vector3.down;
        
        // Hybrid Vectors
        case KnockbackDirectionMode.UpForward:
            return (transform.forward + Vector3.up).normalized;
            
        case KnockbackDirectionMode.UpBackward:
            return (-transform.forward + Vector3.up).normalized;
            
        case KnockbackDirectionMode.DownForward:
            return (transform.forward + Vector3.down * 0.7f).normalized;
            
        case KnockbackDirectionMode.DownBackward:
            return (-transform.forward + Vector3.down * 0.7f).normalized;

        case KnockbackDirectionMode.OutwardFromHitPoint:
            Vector3 radialDir = (victimTransform.position - impactPoint).normalized;
            return radialDir != Vector3.zero ? radialDir : transform.forward;

        default: 
            return transform.forward;
    }
}
/// <summary>
/// Computes force with exponential scaling for vertical components while preserving horizontal scaling.
/// </summary>
public float CalculateScaledKnockbackForce(MoveData move, int victimAccumulatedDamage)
{
    float baseForce = GetMoveBaseKnockback(move);
    if (move.fixedKnockback) return baseForce;

    float scaling = GetMoveKnockbackScaling(move);
    float rawScaledForce = baseForce + (victimAccumulatedDamage * scaling);

    // If the attack launches vertically or diagonally upward
    bool containsUpwardVector = move.knockbackDirection == KnockbackDirectionMode.Up ||
                                move.knockbackDirection == KnockbackDirectionMode.UpForward ||
                                move.knockbackDirection == KnockbackDirectionMode.UpBackward;

    if (containsUpwardVector)
    {
        if (victimAccumulatedDamage < verticalLaunchThreshold)
        {
            // PHASE 1: Low-to-Mid Damage -> Clamp force so the enemy stays in easy juggle height
            return Mathf.Min(rawScaledForce, maxJuggleUpwardForce);
        }
        else
        {
            // PHASE 2: High Damage -> Exponential curve launches target high into the blast zone
            float overThresholdRatio = victimAccumulatedDamage / verticalLaunchThreshold;
            float exponentialMultiplier = Mathf.Pow(overThresholdRatio, verticalExponentialPower);
            return rawScaledForce * exponentialMultiplier;
        }
    }

    return rawScaledForce;
}
    
    
    public void ExecuteMove(MoveData move)
    {
        currentMove = move;
        currentState = CombatState.Startup;
        remainingFrames = move.startupFrames;

        if (currentMove.hasForwardDash)
        {
            currentSlideVelocity = transform.forward * currentMove.forwardDashImpulse;
        }
        else if (currentMove.carriesMomentum && TryGetComponent<Rigidbody>(out Rigidbody rb))
        {
            float currentSpeed = Mathf.Max(rb.linearVelocity.magnitude, controller != null && controller.IsSprinting ? 10f : 5f);
            currentSlideVelocity = transform.forward * currentSpeed;
        }
        else
        {
            currentSlideVelocity = Vector3.zero;
        }
        if (playerAudio != null && (move.hasForwardDash || move.hasBackwardDash))
        playerAudio.PlayDash();

        PlayAnimationLocal(move.animStateName);
        // Fire woosh for heavy moves (uses hitstop as a proxy for "heavy")
        if (move.hitstopFrames >= 6 && heavyWooshSFX != null && combatAudioSource != null)
        {
            combatAudioSource.PlayOneShot(heavyWooshSFX);

            // Optional: also broadcast so remote players hear it
            if (IsOwner && !IsServer)
                PlayHeavySfxClientRpc(0);            // 0 = woosh
            else if (IsServer)
                PlayHeavySfxClientRpc(0);
        }

        if (IsOwner && !IsServer)
        {
            PlayAttackAnimationServerRpc(move.animStateName);
        }
        else if (IsServer)
        {
            PlayAttackAnimationClientRpc(move.animStateName);
        }
    }
    [ClientRpc]
private void PlayHeavySfxClientRpc(byte kind)
{
    if (IsOwner) return; // attacker already played it locally
    if (combatAudioSource == null) return;

    AudioClip clip = kind == 0 ? heavyWooshSFX : heavyImpactSFX;
    if (clip != null) combatAudioSource.PlayOneShot(clip);
}

    public Vector3 GetDecayingSlideVelocity(float deltaTime)
    {
        float decay = currentMove.slideDecayRate > 0f ? currentMove.slideDecayRate : 6f;
        currentSlideVelocity = Vector3.Lerp(currentSlideVelocity, Vector3.zero, decay * deltaTime);
        return currentSlideVelocity;
    }

    private bool CanAcceptPlayerInput(string buttonName)
    {
        if (!IsOwner || !this.enabled || IsAIControlled || currentState == CombatState.Downed) return false;
        return true;
    }

    private Vector2 GetMoveInputSafe() => controller != null ? controller.GetMoveInput() : Vector2.zero;

    // --- Direct Public Invocations for AI & Scripted Moves ---
    public void TryExecuteNeutralLP() { if (currentState == CombatState.Idle) ExecuteMove(LP_LeadJab); }
    public void TryExecuteNeutralHP() { if (currentState == CombatState.Idle) ExecuteMove(HP_OverheadElbow); }
    public void TryExecuteNeutralLK() { if (currentState == CombatState.Idle) ExecuteMove(LK_LowTeep); }
    public void TryExecuteNeutralHK() { if (currentState == CombatState.Idle) ExecuteMove(HK_SwitchRoundhouse); }

    public void OnAbility(InputAction.CallbackContext context)
    {
        if (!context.started || !CanAcceptPlayerInput("Ability") || CurrentState != CombatState.Idle) return;

        Vector2 input = GetMoveInputSafe();
        bool isGrounded = controller != null && controller.IsGrounded;

        if (!isGrounded)
        {
            ExecuteMove(Ability_Air);
            return;
        }

        if (input.y > 0.3f)
        {
            MoveData forwardAbility = Ability_Forward;
            if (isMaskBroken)
            {
                forwardAbility.moveName = "Spinning Elbow Launcher";
                forwardAbility.animStateName = "Ability_Forward_Upgraded";
                forwardAbility.startupFrames = 8;
                forwardAbility.activeFrames = 4;
                forwardAbility.recoveryFrames = 16;
                forwardAbility.hitstopFrames = 8;
                forwardAbility.damage = 32;
                forwardAbility.baseKnockbackForce = 16f;
            }
            ExecuteMove(forwardAbility);
            return;
        }

        if (input.y < -0.3f)
        {
            ExecuteMove(Ability_Back);
            return;
        }

        ExecuteMove(DiamondStanceData);
        isDiamondStanceActive = true;
        if (playerAudio != null) playerAudio.PlayDiamondStanceActivate();   // ✅ ADD
    }

    public void OnLightPunch(InputAction.CallbackContext context)
    {
        if (!context.started || !CanAcceptPlayerInput("Light Punch") || CurrentState != CombatState.Idle) return;

        bool isGrounded = controller != null && controller.IsGrounded;
        bool isCrouching = controller != null && controller.IsCrouching;
        Vector2 input = GetMoveInputSafe();

        if (!isGrounded) { ExecuteMove(Air_LP); return; }
        if (isCrouching) { ExecuteMove(Crouch_LP); return; }

        if (controller != null && controller.IsSprinting) ExecuteMove(Sprint_LP);
        else if (input.y > 0.3f) ExecuteMove(Forward_LP);
        else if (input.y < -0.3f) ExecuteMove(Backward_LP);
        else ExecuteMove(LP_LeadJab);
    }
/// <summary>
/// Call this at the start of a Heavy Attack animation frame.
/// </summary>
public void OnExecuteHeavyAttackSwing()
{
    // Always plays the Woosh sound when swinging a heavy attack
    if (combatAudioSource != null && heavyWooshSFX != null)
    {
        combatAudioSource.PlayOneShot(heavyWooshSFX);
    }
}
public void OnHeavyPunch(InputAction.CallbackContext context)
{
    if (!context.started || !CanAcceptPlayerInput("Heavy Punch")) return;

    // Gate: Must be Idle OR mid-active frames on a move that permits canceling to heavy (e.g. Air_LP -> Air_HP)
    bool canExecuteHeavy = currentState == CombatState.Idle || 
                          (currentState == CombatState.Active && currentMove.canCancelToHeavy);
    if (!canExecuteHeavy) return;

    bool isGrounded = controller != null && controller.IsGrounded;
    bool isCrouching = controller != null && controller.IsCrouching;
    Vector2 input = GetMoveInputSafe();

    if (!isGrounded) { ExecuteMove(Air_HP); return; }
    if (isCrouching) { ExecuteMove(Crouch_HP); return; }
    if (controller != null && controller.IsSprinting) ExecuteMove(Sprint_HP);
    else if (input.y > 0.3f) ExecuteMove(Forward_HP);
    else if (input.y < -0.3f) ExecuteMove(Backward_HP);
    else TryHeavyAttack();
}



    public void OnLightKick(InputAction.CallbackContext context)
    {
        if (!context.started || !CanAcceptPlayerInput("Light Kick") || CurrentState != CombatState.Idle) return;

        bool isGrounded = controller != null && controller.IsGrounded;
        bool isCrouching = controller != null && controller.IsCrouching;
        Vector2 input = GetMoveInputSafe();

        if (!isGrounded) { ExecuteMove(Air_LK); return; }
        if (isCrouching) { ExecuteMove(Crouch_LK); return; }

        if (controller != null && controller.IsSprinting) ExecuteMove(Sprint_LK);
        else if (input.y > 0.3f) ExecuteMove(Forward_LK);
        else if (input.y < -0.3f) ExecuteMove(Backward_LK);
        else ExecuteMove(LK_LowTeep);
    }

public void OnHeavyKick(InputAction.CallbackContext context)
{
    if (!context.started || !CanAcceptPlayerInput("Heavy Kick")) return;

    // Gate: Must be Idle OR mid-active frames on a move that permits canceling to heavy (e.g. Air_LK -> Air_HK)
    bool canExecuteHeavy = currentState == CombatState.Idle || 
                          (currentState == CombatState.Active && currentMove.canCancelToHeavy);
    if (!canExecuteHeavy) return;

    bool isGrounded = controller != null && controller.IsGrounded;
    bool isCrouching = controller != null && controller.IsCrouching;
    Vector2 input = GetMoveInputSafe();

    if (!isGrounded) { ExecuteMove(Air_HK); return; }
    if (isCrouching) { ExecuteMove(Crouch_HK); return; }
    if (controller != null && controller.IsSprinting) ExecuteMove(Sprint_HK);
    else if (input.y > 0.3f) ExecuteMove(Forward_HK);
    else if (input.y < -0.3f) ExecuteMove(Backward_HK);
    else ExecuteMove(HK_SwitchRoundhouse);
}
public void OnBlock(InputAction.CallbackContext context)
{
    if (!IsOwner || !this.enabled || IsAIControlled || currentState == CombatState.Downed || currentState == CombatState.Grabbed || currentState == CombatState.GuardBroken) return;

    if (context.started || context.performed)
    {
        isBlockHeld = true;
        if (currentState == CombatState.Idle)
        {
            StartParry();
        }
    }
    else if (context.canceled)
    {
        isBlockHeld = false;
        if (currentState == CombatState.Parry || currentState == CombatState.Blocking)
        {
            EndBlock();
        }
    }
}
// ─────────────────────────────────────────────────────────────────────────
// AI BLOCK / PARRY API
// DummyAI uses these because OnBlock() is gated to !IsAIControlled.
// ─────────────────────────────────────────────────────────────────────────

public bool IsBlockHeld => isBlockHeld;
public int ParryWindowFrames => parryWindowFrames;

/// <summary>
/// AI-controlled equivalent of OnBlock. Pressing from Idle starts a Parry;
/// holding through the window transitions to the Blocking loop.
/// </summary>
public void SetAIBlockHeld(bool held)
{
    if (!IsAIControlled) return;
    if (currentState == CombatState.Downed ||
        currentState == CombatState.Grabbed ||
        currentState == CombatState.GuardBroken) return;
    if (IsHitstopped) return;

    if (held && !isBlockHeld)
    {
        isBlockHeld = true;
        if (currentState == CombatState.Idle)
            StartParry();
    }
    else if (!held && isBlockHeld)
    {
        isBlockHeld = false;
        if (currentState == CombatState.Parry || currentState == CombatState.Blocking)
            EndBlock();
    }
}

/// <summary>
/// Forces a fresh parry attempt, restarting the parry window.
/// Used by DummyAI's "AlwaysParry" debug personality.
/// </summary>
public void ForceAIParry()
{
    if (!IsAIControlled) return;
    if (currentState == CombatState.Downed ||
        currentState == CombatState.Grabbed ||
        currentState == CombatState.GuardBroken) return;
    if (IsHitstopped) return;

    isBlockHeld = true;
    StartParry();
}

private void StartParry()
{
    currentState = CombatState.Parry;
    remainingFrames = parryWindowFrames;
    PlayAnimationLocal(animParryStartup);

    if (IsServer) PlayAttackAnimationClientRpc(animParryStartup);
    else if (IsOwner) PlayAttackAnimationServerRpc(animParryStartup);
}

private void TransitionToBlockLoop()
{
    currentState = CombatState.Blocking;
    PlayAnimationLocal(animBlockLoop);

    if (IsServer) PlayAttackAnimationClientRpc(animBlockLoop);
    else if (IsOwner) PlayAttackAnimationServerRpc(animBlockLoop);
}

private void EndBlock()
{
    currentState = CombatState.Idle;
    remainingFrames = 0;
    ResetToLocomotion();
}
[ClientRpc]
public void ExecuteGrabSequenceClientRpc(ulong victimNetworkObjectId, string attackerAnim, string victimAnim)
{
    // 1. Lock Attacker State & Duration
    currentState = CombatState.Grabbed;
    remainingFrames = currentMove.grabTotalFrames; // Locks attacker for full 55 frames
    DisableAllLimbHitboxes();                      // Prevent extra hit triggers
    currentSlideVelocity = Vector3.zero;

    if (TryGetComponent<Rigidbody>(out Rigidbody rb))
    {
        rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
    }

    PlayAnimationLocal(attackerAnim);
    if (playerAudio != null) playerAudio.PlayGrabConnect();             // ✅ ADD
    // 2. Play the Cinematic Grab Timeline Track
    if (grabTimelineDirector != null)
    {
        grabTimelineDirector.Stop();
        grabTimelineDirector.time = 0;
        grabTimelineDirector.Play();
    }
    // 3. Tell Main Camera to follow the animated socket for the grab duration!
    if (TargetingCamera.Instance != null && grabCameraSocket != null)
    {
        float totalDuration = currentMove.grabTotalFrames / 60f;
        TargetingCamera.Instance.FollowGrabSocket(grabCameraSocket, totalDuration);
    }

    // 4. Lock Victim State & Reaction
    if (NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(victimNetworkObjectId, out var victimNetObj))
    {
        if (victimNetObj.TryGetComponent<PlayerCombat>(out var victimCombat))
        {
            victimCombat.EnterGrabbedState(transform, victimAnim, currentMove.grabTotalFrames);
        }
    }
}
private void CleanupGrabState()
{
    isInvulnerable = false;
    currentState = CombatState.Idle;

    // 1. Reset visual model local offsets relative to Rigidbody root
    if (visualModelTransform != null)
    {
        visualModelTransform.localPosition = Vector3.zero;
        visualModelTransform.localRotation = Quaternion.identity;
    }

    // 2. Snap physical Rigidbody back down to floor surface
    if (TryGetComponent<Rigidbody>(out Rigidbody rb))
    {
        rb.isKinematic = false;
        if (Physics.Raycast(transform.position + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 5f, ~(1 << gameObject.layer)))
        {
            rb.position = hit.point;
            transform.position = hit.point;
        }
    }

    // 3. Force Physics & Network Sync
    Physics.SyncTransforms();
    ResetToLocomotion();
}
// Called from animation event on the grab clip at frame grabDamageFrame
public void OnGrabDamageFrame()
{
    if (playerAudio != null) playerAudio.PlayGrabConnect(); // reuse as "grab hit" cue
    // If you have a distinct "grab damage" SFX, add a new enum entry and clip.
}

public void EnterGrabbedState(Transform attackerTransform, string victimAnimName, int totalFrames)
{
    isBlockHeld = false; // Force clear block input when grabbed
    currentState = CombatState.Grabbed;
    remainingFrames = totalFrames;
    isInvulnerable = true;
    bufferedLightInput = false;
    bufferedHeavyInput = false;

    if (TryGetComponent<Rigidbody>(out Rigidbody rb))
    {
        rb.linearVelocity = Vector3.zero;
    }

    // 1. Face the attacker strictly on the Y-axis
    Vector3 dirToAttacker = (attackerTransform.position - transform.position);
    dirToAttacker.y = 0f;
    if (dirToAttacker.sqrMagnitude > 0.001f)
    {
        transform.rotation = Quaternion.LookRotation(dirToAttacker);
    }

    // --- POLISH: Snap Victim to Attacker's Contact Distance ---
    // Adjust 0.85f to match the exact shoulder reach of your mesh/rig
    float contactDistance = 0.1f; 
    Vector3 idealVictimPos = attackerTransform.position + (attackerTransform.forward * contactDistance);
    
    // Preserve Y position so neither player clips through floor geometry
    idealVictimPos.y = transform.position.y; 

    if (rb != null)
    {
        rb.position = idealVictimPos;
    }
    else
    {
        transform.position = idealVictimPos;
    }

    Physics.SyncTransforms(); // Force instant physics engine alignment

    PlayAnimationLocal(victimAnimName);
}
    public void TryHeavyAttack()
    {
        if (currentState == CombatState.Idle) ExecuteMove(HP_OverheadElbow);
        else if (currentMove.canCancelToHeavy) bufferedHeavyInput = true;
    }

    public void TryLightAttack()
    {
        if (currentState == CombatState.Idle) ExecuteMove(LP_LeadJab);
        else bufferedLightInput = true;
    }

    public bool CheckIsArmored() => isDiamondStanceActive && currentState == CombatState.Startup;
public int CalculateScaledHitstop(MoveData move, float finalForce, int victimAccumulatedDamage)
{
    int baseHitstop = move.hitstopFrames;
    if (!enableScaledHitstop || baseHitstop <= 0) return baseHitstop;

    if (baseHitstop <= lightMoveHitstopThreshold)
    {
        float microBonus = (finalForce * 0.05f) + (victimAccumulatedDamage * 0.005f);
        int lightBonusFrames = Mathf.Min(Mathf.FloorToInt(microBonus), maxLightMoveBonusFrames);
        return baseHitstop + lightBonusFrames;
    }

    // Resolved via GetMoveDamage(move)
    float moveWeight = Mathf.Clamp01((float)GetMoveDamage(move) / referenceHeavyDamage);

    float forceBonus = finalForce * hitstopForceScaling;
    float damageBonus = victimAccumulatedDamage * hitstopDamageScaling;

    float totalScaledBonus = (forceBonus + damageBonus) * moveWeight;
    int finalFrames = Mathf.RoundToInt(baseHitstop + totalScaledBonus);
    return Mathf.Clamp(finalFrames, baseHitstop, maxTotalHitstopFrames);
}
/// <summary>
/// Predicts whether a knockback impulse will launch the victim into a KillZone.
/// Uses adaptive sub-stepping to guarantee 100% collision detection even at extreme forces.
/// </summary>
public bool PredictIsLethalKnockback(Health victimHealth, Vector3 knockbackDir, float finalForce, int hitstunFrames, out Vector3 predictedKillPoint)
{
    predictedKillPoint = Vector3.zero;
    if (victimHealth == null || finalForce <= 0.1f) return false;

    PlayerController victimController = victimHealth.GetComponent<PlayerController>();
    PlayerCombat victimCombat = victimHealth.GetComponent<PlayerCombat>();

    // 1. Read Physics Modifiers
    float verticalScale = victimController != null ? victimController.VerticalTimeScale : 2.0f;
    float baseGravityY = Physics.gravity.y * (verticalScale * verticalScale);

    // 2. Initial Velocity Scaling
    Vector3 currentPos = victimHealth.transform.position + Vector3.up * 0.2f;
    Vector3 currentVel = knockbackDir * finalForce;
    currentVel.y *= verticalScale; // Matches ExecuteDeferredKnockbackAndReaction

    int bouncesRemaining = (victimCombat != null && victimCombat.enableBounce) ? victimCombat.maxBouncesPerHit : 1;

    LayerMask victimLayer = victimHealth.gameObject.layer;
    LayerMask searchMask = ~(1 << victimLayer);

    float remainingTime = maxPredictionTimeSeconds;
    // Safe distance cap per sub-step prevents high-velocity tunneling through thin triggers
    float maxSubStepDist = predictionSphereRadius * 0.75f;

    while (remainingTime > 0f)
    {
        // --- STEP A: OVERLAP CHECK AT CURRENT SUB-STEP POSITION ---
        Collider[] currentOverlaps = Physics.OverlapSphere(currentPos, predictionSphereRadius, searchMask, QueryTriggerInteraction.Collide);
        foreach (var col in currentOverlaps)
        {
            if (col.transform.root == victimHealth.transform.root) continue;
            if (col.GetComponent<KillZone>() != null || col.CompareTag("Respawn"))
            {
                predictedKillPoint = currentPos;
                return true;
            }
        }

        // --- STEP B: ADAPTIVE SUB-STEPPING CALCULATION ---
        float currentSpeed = currentVel.magnitude;
        float subStepDt = currentSpeed > 0.01f ? Mathf.Min(0.033f, maxSubStepDist / currentSpeed) : 0.033f;
        subStepDt = Mathf.Min(subStepDt, remainingTime);
        remainingTime -= subStepDt;

        // --- STEP C: GRAVITY & POSITION STEP ---
        float currentGravityY = baseGravityY;
        if (victimController != null && victimController.enableApexHang && Mathf.Abs(currentVel.y) < victimController.apexVelocityThreshold)
        {
            float t = Mathf.Clamp01(Mathf.Abs(currentVel.y) / victimController.apexVelocityThreshold);
            float apexScale = Mathf.Lerp(victimController.apexMinGravityScale, 1f, t);
            currentGravityY = baseGravityY * apexScale;
        }

        Vector3 stepGravity = new Vector3(0f, currentGravityY, 0f);
        Vector3 nextPos = currentPos + (currentVel * subStepDt) + (0.5f * stepGravity * subStepDt * subStepDt);
        Vector3 stepVec = nextPos - currentPos;
        float stepDist = stepVec.magnitude;

        if (stepDist > 0.001f)
        {
            Vector3 stepDir = stepVec / stepDist;

            // Continuous sweep check for the sub-step
            RaycastHit[] hits = Physics.SphereCastAll(
                currentPos,
                predictionSphereRadius,
                stepDir,
                stepDist + 0.02f,
                searchMask,
                QueryTriggerInteraction.Collide
            );

            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            bool obstacleHitThisStep = false;

            foreach (RaycastHit hit in hits)
            {
                if (hit.transform.root == victimHealth.transform.root) continue;

                // 1. KILLZONE INTERSECTION
                bool isKillZone = hit.collider.GetComponent<KillZone>() != null || hit.collider.CompareTag("Respawn");
                if (isKillZone)
                {
                    predictedKillPoint = hit.point != Vector3.zero ? hit.point : nextPos;
                    return true;
                }

                // 2. SOLID OBSTACLE INTERCEPTION
                if (!hit.collider.isTrigger)
                {
                    obstacleHitThisStep = true;

                    if (hit.normal.y > 0.5f) // Floor
                    {
                        if (currentVel.y < -0.5f && bouncesRemaining > 0)
                        {
                            float impactSpeed = Mathf.Abs(currentVel.y);
                            float bounceHeight = 2.0f;
                            if (victimCombat != null)
                            {
                                float threshold = victimCombat.groundedDownHitBounceThreshold;
                                if (impactSpeed >= threshold)
                                {
                                    float excess = impactSpeed - threshold;
                                    bounceHeight = victimCombat.groundedDownHitBounceHeight + excess * victimCombat.groundedDownHitBounceExcessScaling;
                                }
                            }

                            float bounceVelY = Mathf.Sqrt(2f * Mathf.Abs(baseGravityY) * bounceHeight);
                            currentPos = hit.point + Vector3.up * 0.25f;
                            currentVel.y = bounceVelY;
                            bouncesRemaining--;
                            break;
                        }
                        else return false; // Landed without bounce
                    }
                    else return false; // Wall / Ceiling
                }
            }

            if (obstacleHitThisStep) continue;
        }

        currentVel += stepGravity * subStepDt;
        currentPos = nextPos;

        if (currentVel.sqrMagnitude < 0.1f && currentPos.y <= -15f) break;
    }

    return false;
}
public void TriggerMaskShatter(ulong attackerId)
    {
        isDiamondStanceActive = false;
        isMaskBroken = true;
        if (playerAudio != null) playerAudio.PlayDiamondStanceHit();    // ✅ ADD

        ExplodeMaskLocally();
        ShatterMaskClientRpc();

        currentState = CombatState.Idle;
        PlayAnimationLocal("Locomotion");

        if (IsServer) ApplyCounterStunServerRpc(attackerId, 21);
    }

    private void ExplodeMaskLocally()
    {
        isMaskBroken = true;
        if (doodleMaskMesh != null) doodleMaskMesh.SetActive(false);

        if (shatteredMaskContainer != null)
        {
            shatteredMaskContainer.SetParent(null);
            Vector3 explosionOrigin = transform.position + transform.forward * 0.5f + Vector3.up * 1.5f;

            foreach (Rigidbody rb in maskPieceRigidbodies)
            {
                if (rb != null)
                {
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

    [ClientRpc]
    private void ShatterMaskClientRpc()
    {
        if (!IsOwner) ExplodeMaskLocally();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void ApplyCounterStunServerRpc(ulong attackerId, int stunFrames)
    {
        PlayerCombat[] allCombats = GameObject.FindObjectsByType<PlayerCombat>(FindObjectsSortMode.None);
        foreach (var c in allCombats)
        {
            if (c.OwnerClientId == attackerId)
            {
                c.ApplyHitstopAndKnockbackClientRpc(0, Vector3.zero, stunFrames, (int)BodyPartType.Torso, isDowned: false);
                break;
            }
        }
    }

    private void PlayAnimationLocal(string animName)
    {
        if (animator != null && !string.IsNullOrEmpty(animName))
        {
            animator.Play(animName, 0, 0f);
        }
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void PlayAttackAnimationServerRpc(string animStateName) => PlayAttackAnimationClientRpc(animStateName);

    [ClientRpc]
    private void PlayAttackAnimationClientRpc(string animStateName)
    {
        if (!IsOwner) PlayAnimationLocal(animStateName);
    }
    /// <summary>
    /// Plays visual recoil and particle/audio cues when successfully blocking an attack.
    /// </summary>
public void PlayBlockImpactVisuals(bool isCrouchBlock, AttackTier attackerTier)
{
    string blockAnim = isCrouchBlock ? "Crouch_Idle" : "Locomotion";
    PlayAnimationLocal(blockAnim);
    TriggerLocalHitstop(2);

    if (playerAudio != null)
        playerAudio.PlayBlockImpact(attackerTier, isCrouchBlock);
}
    
    
}