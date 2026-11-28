using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// DummyAI v4 — updated for PlayerCombat's Parry/Blocking state machine.
///
/// v4 CHANGES OVER v3
/// ------------------
///  1. BLOCKING IS NO LONGER "just crouch". PlayerCombat.CheckIsBlocking now
///     requires CombatState.Parry or CombatState.Blocking. The AI drives this
///     through PlayerCombat.SetAIBlockHeld(bool) — a new public API that
///     mirrors OnBlock but is allowed when IsAIControlled is true.
///  2. Crouch is still applied during block to guard LOW attacks (leg limbs).
///  3. Two new DEBUG modes:
///        AlwaysBlock — holds block indefinitely; never attacks.
///        AlwaysParry — times parry to land inside the opponent's active
///                      frames; forces a fresh parry window on every swing.
///  4. ApplyMovement() calls SetAIBlockHeld() every frame so the block state
///     is driven from intent — no more "crouch alone blocks" voodoo.
///
/// NOTES
/// -----
///  • Parry timing model: parryWindowFrames = 10 (≈0.167 s). We press at
///    (startupFrames - parryWindowFrames/2) / 60 seconds into the opponent's
///    startup so the 10-frame window straddles their first active frame.
///  • AlwaysParry uses ForceAIParry() with a 2-frame cooldown so repeated
///    updates during a long startup don't shred the parry animation.
///  • All other modes still work — their block intents now produce a genuine
///    Parry→Blocking transition via ApplyMovement.
/// </summary>
public class DummyAI : NetworkBehaviour
{
    // =========================================================================
    // ENUMS
    // =========================================================================

    public enum DummyState
    {
        Stand, Crouch, AttackCycle, Training,
        Defensive, Balanced, Aggressive, Expert,
        AlwaysBlock, AlwaysParry        // debug personalities
    }
    public enum AttackCycleSequence { HK_HP_LK_LP, LP_LK_HP_HK }
    public enum MoveCategory { Neutral, Forward, Backward, Crouch, Air, Sprint, Ability, Stance, Unknown }
    public enum AIIntent { Idle, Approach, Sprint, Retreat, Bait, Block, Attack, Punish, Juggle, DownedPressure, AntiAir, JumpIn }

    // =========================================================================
    // DATA TYPES
    // =========================================================================

    [Serializable]
    public struct AIPersonality
    {
        [Range(0f,1f)] public float aggression;
        [Range(0f,1f)] public float blockChance;
        [Range(0f,1f)] public float comboChance;
        [Range(0f,1f)] public float punishChance;
        [Range(0f,1f)] public float antiAirChance;
        [Range(0f,1f)] public float techRollChance;
        [Range(0f,1f)] public float specialChance;
        [Range(0f,1f)] public float edgeKillChance;
        [Range(0f,1f)] public float jumpInChance;
        public float reactionTime;
        public float decisionInterval;
        public float blockHoldTime;
    }

    public class MoveRecord
    {
        public string fieldName;
        public PlayerCombat.MoveData data;
        public MoveCategory category;
        public float range;
        public int totalFrames;
        public int startupFrames;
        public int recoveryFrames;
        public bool hasDash;
        public bool canCancel;
        public bool requiresAir;
        public bool isLauncher;
        public bool isEdgeKill;
        public bool isFast;
    }

    private class OpponentSnapshot
    {
        public Vector3 position;
        public float distance;
        public bool isGrounded;
        public bool isCrouching;
        public PlayerCombat.CombatState combatState;
        public PlayerCombat.MoveData currentMove;
        public bool isInvulnerable;
        public int accumulatedDamage;
    }

    // =========================================================================
    // INSPECTOR
    // =========================================================================

    [Header("Mode")]
    public DummyState mode = DummyState.Balanced;
    public bool useCustomPersonality = false;

    [Header("Personality (auto-set by mode unless useCustomPersonality)")]
    public AIPersonality personality;

    [Header("Legacy Testing Modes")]
    public AttackCycleSequence cycleOrder = AttackCycleSequence.HK_HP_LK_LP;
    public float attackInterval = 1.2f;
    public float trainingInterval = 1.0f;

    [Header("Debug")]
    public bool debugLogs = false;
    public bool drawDebugGizmos = true;

    // =========================================================================
    // RUNTIME STATE
    // =========================================================================

    private PlayerController controller;
    private PlayerCombat combat;
    private Health selfHealth;
    private Rigidbody selfRb;

    private Transform playerTarget;
    private PlayerController playerController;
    private PlayerCombat playerCombat;
    private Health playerHealth;
    private Rigidbody playerRb;

    private readonly List<MoveRecord> moveDatabase = new();
    private readonly List<string> recentMoves = new();
    private const int RECENT_MEMORY = 3;

    private DummyState lastAppliedMode;

    // Movement intent (applied every frame via ApplyMovement)
    private Vector2 desiredMoveInput;
    private bool desiredSprint;
    private bool desiredCrouch;
    private AIIntent currentIntent = AIIntent.Idle;
    private float movementCommitUntil = 0f;

    // Decision timer
    private float decisionTimer = 0f;
    private int currentCycleIndex = 0;
    private float legacyTimer = 0f;

    // Target find
    private float targetFindTimer = 0f;
    private const float FIND_TARGET_RETRY = 0.5f;

    // Player state tracking
    private PlayerCombat.CombatState lastPlayerState = PlayerCombat.CombatState.Idle;
    private float lastPlayerStateChangeTime = -10f;
    private Vector3 playerLastPosition;
    private Vector3 playerSmoothedVelocity;
    private bool playerWasGrounded = true;

    // Reaction state
    private float currentPlayerStartupEnterTime = -1f;
    private bool willBlockThisStartup;
    private bool willAntiAirNextJump;

    // Combat state tracking
    private PlayerCombat.CombatState lastSelfCombatState = PlayerCombat.CombatState.Idle;
    private int damageAtActiveStart;
    private bool hasConfirmedHit;
    private bool pendingAerial;
    private float postHitCooldown = 0f;

    // Self damage tracking
    private int lastKnownSelfDamage;
    private float lastDamageTakenTime = -10f;

    // Spatial cache
    private bool cachedPlayerNearEdge;
    private float lastEdgeCheckTime = -10f;

    // Ground mask
    private LayerMask groundProbeMask;

    // Debug-parry bookkeeping
    private float lastParryForceTime = -10f;
    private float lastParryTargetStartupTime = -1f;

    // =========================================================================
    // LIFECYCLE
    // =========================================================================

    private void Start()
    {
        controller = GetComponent<PlayerController>();
        combat     = GetComponent<PlayerCombat>();
        selfHealth = GetComponent<Health>();
        selfRb     = GetComponent<Rigidbody>();

        groundProbeMask = Physics.DefaultRaycastLayers & ~(1 << gameObject.layer);

        RescanMoveDatabase();
        ApplyPersonalityPreset(mode);
        lastAppliedMode = mode;
    }

    private void OnValidate()
    {
        if (Application.isPlaying && mode != lastAppliedMode)
        {
            ApplyPersonalityPreset(mode);
            lastAppliedMode = mode;
        }
    }

    [ContextMenu("Rescan Move Database")]
    public void RescanMoveDatabase()
    {
        if (combat == null) combat = GetComponent<PlayerCombat>();
        if (combat == null) return;

        moveDatabase.Clear();

        foreach (var f in typeof(PlayerCombat).GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            if (f.FieldType != typeof(PlayerCombat.MoveData)) continue;
            var d = (PlayerCombat.MoveData)f.GetValue(combat);
            if (string.IsNullOrEmpty(d.animStateName) && string.IsNullOrEmpty(d.moveName)) continue;
            moveDatabase.Add(BuildRecord(f.Name, d));
        }

        if (debugLogs)
            Debug.Log($"[DummyAI] Scanned {moveDatabase.Count} moves.");
    }

    private MoveRecord BuildRecord(string fieldName, PlayerCombat.MoveData data)
    {
        var cat = Categorize(fieldName);
        float range = data.lollipoppingRadius > 0.05f
            ? data.lollipoppingRadius
            : (data.attackTier switch
            {
                AttackTier.Light   => 1.6f,
                AttackTier.Medium  => 2.0f,
                AttackTier.Heavy   => 2.4f,
                AttackTier.Special => 2.6f,
                _                  => 1.8f
            });

        bool isLauncher   = data.knockbackDirection == KnockbackDirectionMode.Up;
        bool isEdgeKill   = (data.hasForwardDash || data.carriesMomentum)
                            && (data.baseKnockbackForce >= 10f || data.damage >= 20);
        bool isFast       = data.startupFrames <= 5;

        return new MoveRecord
        {
            fieldName       = fieldName,
            data            = data,
            category        = cat,
            range           = range,
            totalFrames     = data.startupFrames + data.activeFrames + data.recoveryFrames,
            startupFrames   = data.startupFrames,
            recoveryFrames  = data.recoveryFrames,
            hasDash         = data.hasForwardDash || data.hasBackwardDash,
            canCancel       = data.canCancelToHeavy,
            requiresAir     = cat == MoveCategory.Air,
            isLauncher      = isLauncher,
            isEdgeKill      = isEdgeKill,
            isFast          = isFast,
        };
    }

    private MoveCategory Categorize(string n)
    {
        if (n.StartsWith("Ability_") || n == "DiamondStanceData") return MoveCategory.Ability;
        if (n.StartsWith("Forward_"))  return MoveCategory.Forward;
        if (n.StartsWith("Backward_")) return MoveCategory.Backward;
        if (n.StartsWith("Crouch_"))   return MoveCategory.Crouch;
        if (n.StartsWith("Air_"))      return MoveCategory.Air;
        if (n.StartsWith("Sprint_"))   return MoveCategory.Sprint;
        if (n.Contains("Stance"))      return MoveCategory.Stance;
        if (n.StartsWith("LP_") || n.StartsWith("HP_") ||
            n.StartsWith("LK_") || n.StartsWith("HK_")) return MoveCategory.Neutral;
        return MoveCategory.Unknown;
    }

    // =========================================================================
    // MAIN LOOP
    // =========================================================================

    private void Update()
    {
        if (!IsServer) return;
        if (transform.position.y < -10f)
        {
            Debug.LogWarning($"[DummyAI] FELL OFF STAGE at {transform.position}. This should be impossible.");
        }

        // Re-apply personality when mode changes at runtime
        if (mode != lastAppliedMode)
        {
            ApplyPersonalityPreset(mode);
            lastAppliedMode = mode;
        }

        // ---- Legacy modes ----
        switch (mode)
        {
            case DummyState.Stand:
                ForceInputs(Vector2.zero, false, false);
                ApplyMovement();
                return;
            case DummyState.Crouch:
                ForceInputs(Vector2.zero, false, true);
                ApplyMovement();
                return;
            case DummyState.AttackCycle:
                ProcessAttackCycleLegacy();
                ApplyMovement();
                return;
            case DummyState.Training:
                ProcessTrainingLegacy();
                ApplyMovement();
                return;
        }

        if (combat == null || controller == null) return;
        if (selfHealth != null && selfHealth.isDead.Value) return;

        // ---- Target ----
        if (playerTarget == null || playerHealth == null || playerHealth.isDead.Value)
        {
            targetFindTimer -= Time.deltaTime;
            if (targetFindTimer <= 0f)
            {
                targetFindTimer = FIND_TARGET_RETRY;
                FindPlayerTarget();
            }
            if (playerTarget == null) return;
        }

        // ---- Snapshot ----
        Vector3 dirToPlayer = playerTarget.position - transform.position;
        dirToPlayer.y = 0f;
        var snap = BuildSnapshot(dirToPlayer);
        UpdatePlayerStateTracking(snap);
        UpdateSelfDamageTracking();

        // Face target (disabled during commit / block / attack)
        bool canRotate = combat.CurrentState != PlayerCombat.CombatState.Downed && !isCurrentlyBlocking();
        if (canRotate && dirToPlayer.sqrMagnitude > 0.001f)
        {
            var targetRot = Quaternion.LookRotation(dirToPlayer);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, 1440f * Time.deltaTime);
        }

        // ---- Hard-locked self states ----
        if (combat.IsHitstopped || IsSelfLocked())
        {
            ForceInputs(Vector2.zero, false, false);
            currentIntent = AIIntent.Idle;
            ApplyMovement();
            return;
        }

        // ---- Downed self ----
        if (combat.CurrentState == PlayerCombat.CombatState.Downed)
        {
            HandleSelfDowned();
            ApplyMovement();
            return;
        }

        // ---- Target dead: stop ----
        if (playerHealth.isDead.Value)
        {
            ForceInputs(Vector2.zero, false, false);
            currentIntent = AIIntent.Idle;
            ApplyMovement();
            return;
        }

        // ── DEBUG DEFENSE MODES ─────────────────────────────────────────────
        // Must run BEFORE the "mid-move" gate so the AI can keep driving the
        // block state while it is in Parry/Blocking.
        if (mode == DummyState.AlwaysBlock || mode == DummyState.AlwaysParry)
        {
            HandleDebugDefenseMode(snap);
            ApplyMovement();
            return;
        }

        // ---- Target invulnerable (downed / launched-impact) ----
        if (playerCombat != null && playerCombat.IsInvulnerable &&
            playerCombat.CurrentState != PlayerCombat.CombatState.Idle &&
            playerCombat.CurrentState != PlayerCombat.CombatState.Launched)
        {
            if (personality.aggression > 0.55f && snap.distance > 2.5f)
                SetIntent(AIIntent.Approach, new Vector2(0, 1), false, false, 0.15f);
            else
                ForceInputs(Vector2.zero, false, false);
            ApplyMovement();
            return;
        }

        // ---- Mid-move: handle cancel / aerial commit ----
        if (combat.CurrentState != PlayerCombat.CombatState.Idle)
        {
            HandleMidMove(snap);
            ApplyMovement();
            return;
        }

        // ── REACTIVE LAYER ─────────────────────────────────────────────────

        // 0. Chain hit
        if (snap.combatState == PlayerCombat.CombatState.Hitstun &&
            snap.distance < 2.5f && hasConfirmedHit)
        {
            if (TryCloseRangeAttack(snap, preferLight: true)) { ApplyMovement(); return; }
        }

        // 1. Guard break
        if (snap.combatState == PlayerCombat.CombatState.GuardBroken)
        {
            if (TryCloseRangeAttack(snap, preferHeavy: true)) { ApplyMovement(); return; }
        }

        // 2. Threat block
        if (ShouldReactBlock(snap))
        {
            SetIntent(AIIntent.Block, crouch: true, commitTime: 0.1f);
            ApplyMovement();
            return;
        }

        // 3. Anti-air
        if (!snap.isGrounded && snap.distance < 2.8f &&
            snap.combatState != PlayerCombat.CombatState.Launched &&
            controller.IsGrounded && ShouldAntiAir(snap))
        {
            if (TryAntiAir(snap)) { ApplyMovement(); return; }
        }

        // 4. Whiff punish
        if (snap.combatState == PlayerCombat.CombatState.Recovery && ShouldWhiffPunish(snap))
        {
            if (TryWhiffPunish(snap)) { ApplyMovement(); return; }
        }

        // 5. Edge kill
        if (snap.accumulatedDamage > 70 && IsPlayerNearEdge() &&
            UnityEngine.Random.value < personality.edgeKillChance)
        {
            if (TryEdgeKill(snap)) { ApplyMovement(); return; }
        }

        // 6. Juggle chase
        if (snap.combatState == PlayerCombat.CombatState.Launched && !snap.isGrounded)
        {
            if (HandleJuggleChase(snap)) { ApplyMovement(); return; }
        }

        // ── STRATEGIC LAYER ────────────────────────────────────────────────
        decisionTimer -= Time.deltaTime;
        if (decisionTimer <= 0f)
        {
            decisionTimer = personality.decisionInterval * UnityEngine.Random.Range(0.85f, 1.15f);
            DecideStrategic(snap);
        }

        ApplyMovement();
    }

    // =========================================================================
    // DEBUG DEFENSE MODES
    // =========================================================================

    private void HandleDebugDefenseMode(OpponentSnapshot snap)
    {
        bool targetInvuln = playerCombat != null && playerCombat.IsInvulnerable &&
                            playerCombat.CurrentState != PlayerCombat.CombatState.Idle &&
                            playerCombat.CurrentState != PlayerCombat.CombatState.Launched;

        if (targetInvuln || playerHealth.isDead.Value)
        {
            ForceInputs(Vector2.zero, false, false);
            currentIntent = AIIntent.Idle;
            return;
        }

        if (mode == DummyState.AlwaysBlock) HandleAlwaysBlockMode(snap);
        else                                HandleAlwaysParryMode(snap);
    }

    private void HandleAlwaysBlockMode(OpponentSnapshot snap)
    {
        bool threat = (snap.combatState == PlayerCombat.CombatState.Startup ||
                       snap.combatState == PlayerCombat.CombatState.Active);

        if (threat && snap.distance < 4f)
        {
            bool isLow = IsLowAttackLimb(snap.currentMove.primaryActiveLimb) ||
                         (snap.currentMove.useSecondaryLimb &&
                          IsLowAttackLimb(snap.currentMove.secondaryActiveLimb));

            // Hold block. Crouch for lows; stand-crouch (still crouched) for
            // high/mid works because Parry also blocks everything.
            SetIntent(AIIntent.Block, Vector2.zero, false, isLow, 0.5f);
        }
        else
        {
            ForceInputs(Vector2.zero, false, false);
            currentIntent = AIIntent.Idle;
        }
    }

    private void HandleAlwaysParryMode(OpponentSnapshot snap)
    {
        if (snap.combatState == PlayerCombat.CombatState.Startup &&
            currentPlayerStartupEnterTime > 0f &&
            snap.distance < 4f)
        {
            int startupFrames = Mathf.Max(1, snap.currentMove.startupFrames);
            int parryWin      = combat != null ? combat.ParryWindowFrames : 10;

            // Press so the 10-frame parry window straddles the first active frame.
            //   parry window = [pressT, pressT + parryWin/60]
            //   active begins at startupFrames/60
            //   => pressT = (startupFrames - parryWin/2) / 60
            float pressTime = Mathf.Max(0.01f, (startupFrames - parryWin * 0.5f) / 60f);
            float elapsed   = Time.time - currentPlayerStartupEnterTime;

            // Reset per-startup bookkeeping if a new swing started
            if (lastParryTargetStartupTime != currentPlayerStartupEnterTime)
                lastParryTargetStartupTime = currentPlayerStartupEnterTime;

            if (elapsed >= pressTime && Time.time - lastParryForceTime > 0.033f)
            {
                lastParryForceTime = Time.time;
                if (combat != null) combat.ForceAIParry();

                if (debugLogs)
                    Debug.Log($"[DummyAI] PARRY forced  elapsed={elapsed:F3}s  press={pressTime:F3}s  startup={startupFrames}f");

                // Keep the block intent alive so we don't release it in ApplyMovement
                SetIntent(AIIntent.Block, Vector2.zero, false, false, 0.5f);
                return;
            }

            // Still in pre-parry wait or after successful parry — stand and hold
            SetIntent(AIIntent.Block, Vector2.zero, false, false, 0.5f);
            return;
        }

        // No threat -> idle and release block
        ForceInputs(Vector2.zero, false, false);
        currentIntent = AIIntent.Idle;
        lastParryTargetStartupTime = -1f;

        if (combat != null && combat.IsBlockHeld)
            combat.SetAIBlockHeld(false);
    }

    private bool IsLowAttackLimb(BodyPartType limb)
    {
        return limb == BodyPartType.LeftThigh  || limb == BodyPartType.RightThigh ||
               limb == BodyPartType.LeftShin   || limb == BodyPartType.RightShin  ||
               limb == BodyPartType.LeftFoot   || limb == BodyPartType.RightFoot;
    }

    // =========================================================================
    // REACTIVE CHECKS
    // =========================================================================

    private bool ShouldWhiffPunish(OpponentSnapshot snap)
    {
        if (snap.combatState != PlayerCombat.CombatState.Recovery) return false;

        float recoverySec = snap.currentMove.recoveryFrames / 60f;
        if (recoverySec <= 0f) return false;

        float elapsed   = Time.time - lastPlayerStateChangeTime;
        float remaining = recoverySec - elapsed;

        if (remaining < 0.03f || remaining > 0.9f) return false;

        return UnityEngine.Random.value < personality.punishChance;
    }

    private bool ShouldAntiAir(OpponentSnapshot snap)
    {
        float heightDiff = snap.position.y - transform.position.y;
        if (heightDiff > 2.0f) return false;
        if (heightDiff < -0.5f) return false;
        return willAntiAirNextJump;
    }

    private bool ShouldReactBlock(OpponentSnapshot snap)
    {
        if (snap.combatState != PlayerCombat.CombatState.Startup &&
            snap.combatState != PlayerCombat.CombatState.Active) return false;
        if (snap.currentMove.isUnblockable) return false;

        float blockRange = Mathf.Max(1.8f, snap.currentMove.lollipoppingRadius + 1.2f);
        if (snap.distance > blockRange) return false;

        if (currentPlayerStartupEnterTime < 0f) return false;
        float elapsed = Time.time - currentPlayerStartupEnterTime;
        if (elapsed < personality.reactionTime) return false;

        return willBlockThisStartup;
    }

    // =========================================================================
    // LEGACY
    // =========================================================================

    private void ProcessAttackCycleLegacy()
    {
        if (combat == null || combat.CurrentState != PlayerCombat.CombatState.Idle) return;
        legacyTimer -= Time.deltaTime;
        if (legacyTimer > 0f) return;
        legacyTimer = attackInterval;

        if (cycleOrder == AttackCycleSequence.HK_HP_LK_LP)
        {
            switch (currentCycleIndex)
            {
                case 0: combat.TryExecuteNeutralHK(); break;
                case 1: combat.TryExecuteNeutralHP(); break;
                case 2: combat.TryExecuteNeutralLK(); break;
                case 3: combat.TryExecuteNeutralLP(); break;
            }
        }
        else
        {
            switch (currentCycleIndex)
            {
                case 0: combat.TryExecuteNeutralLP(); break;
                case 1: combat.TryExecuteNeutralLK(); break;
                case 2: combat.TryExecuteNeutralHP(); break;
                case 3: combat.TryExecuteNeutralHK(); break;
            }
        }
        currentCycleIndex = (currentCycleIndex + 1) % 4;
    }

    private void ProcessTrainingLegacy()
    {
        if (combat == null || combat.CurrentState != PlayerCombat.CombatState.Idle) return;
        legacyTimer -= Time.deltaTime;
        if (legacyTimer > 0f) return;
        legacyTimer = trainingInterval;

        var pool = moveDatabase.Where(m => m.category == MoveCategory.Neutral).ToList();
        if (pool.Count > 0)
            combat.ExecuteMove(pool[UnityEngine.Random.Range(0, pool.Count)].data);
    }

    // =========================================================================
    // SNAPSHOT / TRACKING
    // =========================================================================

    private OpponentSnapshot BuildSnapshot(Vector3 dirToPlayer)
    {
        return new OpponentSnapshot
        {
            position          = playerTarget.position,
            distance          = dirToPlayer.magnitude,
            isGrounded        = playerController != null && playerController.IsGrounded,
            isCrouching       = playerController != null && playerController.IsCrouching,
            combatState       = playerCombat != null ? playerCombat.CurrentState : PlayerCombat.CombatState.Idle,
            currentMove       = playerCombat != null ? playerCombat.CurrentMove : default,
            isInvulnerable    = playerCombat != null && playerCombat.IsInvulnerable,
            accumulatedDamage = playerHealth != null ? playerHealth.AccumulatedDamage : 0,
        };
    }

    private void UpdatePlayerStateTracking(OpponentSnapshot snap)
    {
        if (playerRb != null)
            playerSmoothedVelocity = Vector3.Lerp(playerSmoothedVelocity, playerRb.linearVelocity, 0.35f);
        else if (Time.deltaTime > 0f)
            playerSmoothedVelocity = Vector3.Lerp(playerSmoothedVelocity,
                                                  (snap.position - playerLastPosition) / Time.deltaTime, 0.3f);
        playerLastPosition = snap.position;

        if (snap.combatState != lastPlayerState)
        {
            lastPlayerState = snap.combatState;
            lastPlayerStateChangeTime = Time.time;

            if (snap.combatState == PlayerCombat.CombatState.Startup)
            {
                currentPlayerStartupEnterTime = Time.time;
                willBlockThisStartup = UnityEngine.Random.value < personality.blockChance;
            }
        }

        if (playerWasGrounded && !snap.isGrounded)
            willAntiAirNextJump = UnityEngine.Random.value < personality.antiAirChance;
        playerWasGrounded = snap.isGrounded;

        if (combat != null)
        {
            if (combat.CurrentState == PlayerCombat.CombatState.Startup &&
                lastSelfCombatState != PlayerCombat.CombatState.Startup)
            {
                damageAtActiveStart = snap.accumulatedDamage;
                hasConfirmedHit = false;
            }
            if (combat.CurrentState == PlayerCombat.CombatState.Active &&
                snap.accumulatedDamage > damageAtActiveStart)
            {
                hasConfirmedHit = true;
            }
        }
        lastSelfCombatState = combat != null ? combat.CurrentState : PlayerCombat.CombatState.Idle;
    }

    private void UpdateSelfDamageTracking()
    {
        if (selfHealth == null) return;
        int dmg = selfHealth.AccumulatedDamage;
        if (dmg > lastKnownSelfDamage)
        {
            lastDamageTakenTime = Time.time;
            postHitCooldown = 0.35f;
            lastKnownSelfDamage = dmg;
        }
    }

    // =========================================================================
    // DECISION ENGINE
    // =========================================================================

    private void DecideStrategic(OpponentSnapshot snap)
    {
        bool lowHP      = selfHealth != null && selfHealth.AccumulatedDamage > 90;
        bool recentlyHit = Time.time - lastDamageTakenTime < 1.0f;
        if ((lowHP || recentlyHit) && UnityEngine.Random.value < 0.55f)
        {
            SetBait();
            return;
        }

        if (snap.isGrounded && snap.distance > 2.0f && snap.distance < 4.0f &&
            UnityEngine.Random.value < personality.jumpInChance &&
            controller.IsGrounded)
        {
            controller.SetAIJumpInput();
            SetIntent(AIIntent.JumpIn, new Vector2(0, 1), false, false, 0.35f);
            pendingAerial = true;
            return;
        }

        if (IsPlayerNearEdge())
        {
            if (snap.distance > 3.0f)      SetApproachSprint();
            else if (snap.distance > 1.8f) SetApproachWalk();
            else                           TryCloseRangeAttack(snap, preferHeavy: true);
            return;
        }

        if (snap.distance > 3.5f)
        {
            if (UnityEngine.Random.value < personality.aggression + 0.2f) SetApproachSprint();
            else SetApproachWalk();
        }
        else if (snap.distance > 2.5f)
        {
            float r = UnityEngine.Random.value;
            if      (r < 0.50f) SetApproachWalk();
            else if (r < 0.85f) TryMidRangeAttack(snap);
            else                SetBait();
        }
        else if (snap.distance > 1.5f)
        {
            if (UnityEngine.Random.value < 0.75f) TryCloseRangeAttack(snap);
            else SetApproachWalk();
        }
        else
        {
            if (UnityEngine.Random.value < 0.7f) TryCloseRangeAttack(snap);
            else SetRetreat();
        }
    }

    private MoveRecord PickWeighted(List<MoveRecord> pool)
    {
        if (pool == null || pool.Count == 0) return null;
        var filtered = pool.Where(m => !recentMoves.Contains(m.fieldName)).ToList();
        if (filtered.Count == 0) filtered = pool;
        return filtered[UnityEngine.Random.Range(0, filtered.Count)];
    }

    private void RecordMoveUsed(MoveRecord r)
    {
        if (r == null) return;
        recentMoves.Add(r.fieldName);
        while (recentMoves.Count > RECENT_MEMORY) recentMoves.RemoveAt(0);
    }

    private bool TryCloseRangeAttack(OpponentSnapshot snap, bool preferLight = false, bool preferHeavy = false)
    {
        var pool = moveDatabase
            .Where(m => (m.category == MoveCategory.Neutral || m.category == MoveCategory.Crouch)
                        && !m.requiresAir)
            .ToList();
        if (pool.Count == 0) return false;

        if (preferLight) pool = pool.OrderBy(m => m.startupFrames).ToList();
        if (preferHeavy) pool = pool.OrderByDescending(m => m.data.damage).ToList();

        var safePool = pool.Where(m => IsSafeToAttack(m)).ToList();
        if (safePool.Count == 0)
            safePool = pool.Where(m => !m.data.hasForwardDash && !m.data.carriesMomentum).ToList();
        if (safePool.Count == 0) return false;

        var pick = PickWeighted(safePool);
        if (pick == null) return false;

        if (debugLogs) Debug.Log($"[DummyAI] Close attack → {pick.fieldName}");
        combat.ExecuteMove(pick.data);
        RecordMoveUsed(pick);
        currentIntent = AIIntent.Attack;
        return true;
    }

    private bool TryMidRangeAttack(OpponentSnapshot snap)
    {
        var pool = moveDatabase
            .Where(m => (m.category == MoveCategory.Forward || m.category == MoveCategory.Sprint)
                        && m.range + 0.7f >= snap.distance
                        && !m.requiresAir)
            .ToList();
        if (pool.Count == 0) return TryCloseRangeAttack(snap);

        var safePool = pool.Where(m => IsSafeToAttack(m)).ToList();
        if (safePool.Count == 0)
            safePool = pool.Where(m => !m.data.hasForwardDash && !m.data.carriesMomentum).ToList();
        if (safePool.Count == 0) return false;

        var pick = PickWeighted(safePool);
        if (pick == null) return false;

        if (debugLogs) Debug.Log($"[DummyAI] Mid attack → {pick.fieldName}");
        combat.ExecuteMove(pick.data);
        RecordMoveUsed(pick);
        currentIntent = AIIntent.Attack;
        return true;
    }

    private bool TryWhiffPunish(OpponentSnapshot snap)
    {
        if (snap.distance > 3.5f)
        {
            SetApproachSprint();
            return true;
        }

        var candidates = moveDatabase
            .Where(m => !m.requiresAir)
            .Where(m => m.range + 0.8f >= snap.distance)
            .OrderBy(m => m.startupFrames)
            .ToList();
        if (candidates.Count == 0) return false;

        var pick = PickWeighted(candidates.Take(3).ToList());
        if (pick == null) return false;

        if (debugLogs) Debug.Log($"[DummyAI] WHIFF PUNISH → {pick.fieldName}");
        combat.ExecuteMove(pick.data);
        RecordMoveUsed(pick);
        currentIntent = AIIntent.Punish;
        return true;
    }

    private bool TryAntiAir(OpponentSnapshot snap)
    {
        var candidate = moveDatabase
            .Where(m => !m.requiresAir && m.isLauncher)
            .Where(m => m.range + 0.8f >= snap.distance)
            .OrderBy(m => m.startupFrames)
            .FirstOrDefault();
        if (candidate == null) return false;

        if (debugLogs) Debug.Log($"[DummyAI] Anti-air → {candidate.fieldName}");
        combat.ExecuteMove(candidate.data);
        RecordMoveUsed(candidate);
        currentIntent = AIIntent.AntiAir;
        return true;
    }

    private bool TryEdgeKill(OpponentSnapshot snap)
    {
        var pool = moveDatabase
            .Where(m => !m.requiresAir && m.isEdgeKill)
            .Where(m => m.range + 0.8f >= snap.distance)
            .ToList();
        if (pool.Count == 0) return false;

        var safePool = pool.Where(m => IsSafeToAttack(m)).ToList();
        if (safePool.Count == 0)
            safePool = pool.Where(m => !m.data.hasForwardDash && !m.data.carriesMomentum).ToList();
        if (safePool.Count == 0) return false;

        var pick = PickWeighted(safePool);
        if (pick == null) return false;

        if (debugLogs) Debug.Log($"[DummyAI] EDGE KILL → {pick.fieldName}");
        combat.ExecuteMove(pick.data);
        RecordMoveUsed(pick);
        currentIntent = AIIntent.Attack;
        return true;
    }

    // =========================================================================
    // JUGGLE
    // =========================================================================

    private bool HandleJuggleChase(OpponentSnapshot snap)
    {
        Vector3 landing = PredictTargetLanding();
        Vector3 toLanding = landing - transform.position;
        toLanding.y = 0f;
        float distToLanding = toLanding.magnitude;

        if (distToLanding > 1.5f)
        {
            SetIntent(AIIntent.Juggle, new Vector2(0, 1), true, false, 0.2f);
            return true;
        }

        if (controller.IsGrounded)
        {
            controller.SetAIJumpInput();
            pendingAerial = true;
            SetIntent(AIIntent.Juggle, new Vector2(0, 1), false, false, 0.3f);
            return true;
        }

        if (pendingAerial && snap.distance < 2.8f)
        {
            var airMove = PickWeighted(moveDatabase.Where(m => m.requiresAir).ToList());
            if (airMove != null)
            {
                if (debugLogs) Debug.Log($"[DummyAI] Juggle air → {airMove.fieldName}");
                combat.ExecuteMove(airMove.data);
                RecordMoveUsed(airMove);
                pendingAerial = false;
                currentIntent = AIIntent.Juggle;
                return true;
            }
        }

        SetIntent(AIIntent.Juggle, new Vector2(0, 1), false, false, 0.15f);
        return true;
    }

    private Vector3 PredictTargetLanding()
    {
        if (playerTarget == null || playerRb == null)
            return playerTarget != null ? playerTarget.position : transform.position;
        float vts = playerController != null ? playerController.VerticalTimeScale : 1f;
        float gravity = Mathf.Abs(Physics.gravity.y * vts * vts);
        if (gravity < 0.01f) return playerTarget.position;

        Vector3 pos = playerTarget.position;
        Vector3 vel = playerSmoothedVelocity;

        float t;
        if (vel.y > 0.1f)
        {
            float peakT = vel.y / gravity;
            float peakY = pos.y + vel.y * peakT - 0.5f * gravity * peakT * peakT;
            float fallT = Mathf.Sqrt(2f * Mathf.Max(0.01f, peakY - pos.y) / gravity);
            t = peakT + fallT;
        }
        else t = 0.6f;

        return pos + new Vector3(vel.x * t, 0f, vel.z * t);
    }

    // =========================================================================
    // MID-MOVE
    // =========================================================================

    private void HandleMidMove(OpponentSnapshot snap)
    {
        if (hasConfirmedHit &&
            combat.CurrentMove.canCancelToHeavy &&
            UnityEngine.Random.value < personality.comboChance)
        {
            combat.TryHeavyAttack();
            hasConfirmedHit = false;
            if (debugLogs) Debug.Log("[DummyAI] Combo cancel → Heavy");
        }

        if (pendingAerial && !controller.IsGrounded &&
            combat.CurrentState == PlayerCombat.CombatState.Idle)
        {
            if (snap.distance < 2.8f)
            {
                var air = PickWeighted(moveDatabase.Where(m => m.requiresAir).ToList());
                if (air != null)
                {
                    combat.ExecuteMove(air.data);
                    RecordMoveUsed(air);
                    if (debugLogs) Debug.Log($"[DummyAI] Jump-in air → {air.fieldName}");
                }
            }
            pendingAerial = false;
        }

        if (controller.IsGrounded) pendingAerial = false;
    }

    // =========================================================================
    // BLOCKING
    // =========================================================================

    private bool isCurrentlyBlocking()
    {
        return currentIntent == AIIntent.Block && Time.time < movementCommitUntil;
    }

    // =========================================================================
    // SELF DOWNED
    // =========================================================================

    private void HandleSelfDowned()
    {
        bool wantRoll = UnityEngine.Random.value < personality.techRollChance;
        if (wantRoll)
        {
            int dir = UnityEngine.Random.Range(0, 3);
            desiredMoveInput = dir switch
            {
                0 => new Vector2(-1f, 0f),
                1 => new Vector2( 1f, 0f),
                _ => new Vector2( 0f, -1f),
            };
        }
        else desiredMoveInput = new Vector2(0f, 0.5f);
        desiredSprint = false;
        desiredCrouch = false;
        currentIntent = AIIntent.Idle;
    }

    // =========================================================================
    // MOVEMENT HELPERS
    // =========================================================================

    private void SetApproachSprint()
    {
        if (playerTarget == null) { SetApproachWalk(); return; }

        float dist = (playerTarget.position - transform.position).magnitude;
        if (dist < 4.0f) { SetApproachWalk(); return; }
        if (!PlayerIsRunningAway()) { SetApproachWalk(); return; }

        Vector3 toPlayer = playerTarget.position - transform.position;
        toPlayer.y = 0f;
        if (toPlayer.sqrMagnitude < 0.01f) { SetApproachWalk(); return; }
        toPlayer.Normalize();

        if (Vector3.Dot(transform.forward, toPlayer) < 0.85f) { SetApproachWalk(); return; }
        if (!IsStraightPathSafe(toPlayer, Mathf.Min(dist, 8f))) { SetApproachWalk(); return; }

        SetIntent(AIIntent.Sprint, new Vector2(0, 1), true, false, 0.3f);
    }

    private bool PlayerIsRunningAway()
    {
        if (playerRb == null || playerTarget == null) return false;
        Vector3 vel = playerRb.linearVelocity;
        vel.y = 0f;
        if (vel.sqrMagnitude < 1f) return false;

        Vector3 toPlayer = playerTarget.position - transform.position;
        toPlayer.y = 0f;
        if (toPlayer.sqrMagnitude < 0.01f) return false;
        toPlayer.Normalize();

        return Vector3.Dot(vel.normalized, toPlayer) > 0.6f;
    }

    private bool IsStraightPathSafe(Vector3 dir, float distance)
    {
        if (dir.sqrMagnitude < 0.001f) return true;
        Vector3 dirN = dir.normalized;
        for (float d = 0.5f; d <= distance + 0.01f; d += 0.8f)
            if (!HasGroundAt(transform.position + dirN * d)) return false;
        return true;
    }

    private void SetApproachWalk() => SetIntent(AIIntent.Approach, new Vector2(0, 1), false, false, 0.3f);

    private void SetRetreat()
    {
        if (playerTarget != null)
        {
            Vector3 away = transform.position - playerTarget.position;
            away.y = 0f;
            if (away.sqrMagnitude > 0.001f)
            {
                Vector3 local = transform.InverseTransformDirection(away.normalized);
                float z = Mathf.Max(0.1f, local.z);
                SetIntent(AIIntent.Retreat, new Vector2(local.x, z).normalized, false, false, 0.25f);
                return;
            }
        }
        SetIntent(AIIntent.Retreat, new Vector2(0, -1), false, false, 0.25f);
    }

    private void SetBait() => SetIntent(AIIntent.Bait, Vector2.zero, false, false, 0.4f);

    private void SetIntent(AIIntent intent, bool sprint = false, bool crouch = false, float commitTime = 0f)
        => SetIntent(intent, Vector2.zero, sprint, crouch, commitTime);

    private void SetIntent(AIIntent intent, Vector2 move, bool sprint, bool crouch, float commitTime)
    {
        currentIntent = intent;
        desiredMoveInput = move;
        desiredSprint = sprint;
        desiredCrouch = crouch;
        movementCommitUntil = Time.time + commitTime;
    }

    private void ForceInputs(Vector2 move, bool sprint, bool crouch)
    {
        desiredMoveInput = move;
        desiredSprint = sprint;
        desiredCrouch = crouch;
    }

    private void ApplyMovement()
    {
        if (controller == null) return;

        Vector3 worldDir = GetWorldMoveDirection();

        if (worldDir.sqrMagnitude > 0.001f)
        {
            float lookahead = currentIntent == AIIntent.Sprint ? 4f : 2f;
            worldDir = GetSafeMovementDirection(worldDir, lookahead);
        }

        Vector2 localMove = Vector2.zero;
        if (worldDir.sqrMagnitude > 0.001f)
        {
            Vector3 local = transform.InverseTransformDirection(worldDir);
            float mag = new Vector2(local.x, local.z).magnitude;
            if (mag > 0.01f) localMove = new Vector2(local.x, local.z) / mag;
        }

        bool wantSprint = currentIntent == AIIntent.Sprint && localMove.sqrMagnitude > 0.01f;
        if (wantSprint && playerTarget != null)
        {
            Vector3 toP = playerTarget.position - transform.position;
            toP.y = 0f;
            if (toP.sqrMagnitude > 0.01f)
            {
                toP.Normalize();
                if (Vector3.Dot(transform.forward, toP) < 0.85f) wantSprint = false;
            }
            if (!IsStraightPathSafe(transform.forward, 5f)) wantSprint = false;
        }

        controller.SetAIMoveInput(localMove);
        controller.SetAISprintInput(wantSprint);
        controller.SetAICrouchInput(desiredCrouch);

        // ── NEW: DRIVE THE BLOCK/PARRY STATE MACHINE ─────────────────
        // currentIntent == Block maps to PlayerCombat's SetAIBlockHeld(true).
        // Skip while hitstopped so we don't cancel an in-progress block reaction.
        if (combat != null && !combat.IsHitstopped)
        {
            combat.SetAIBlockHeld(currentIntent == AIIntent.Block);
        }
    }

    private Vector3 GetWorldMoveDirection()
    {
        if (playerTarget == null) return Vector3.zero;

        Vector3 toPlayer = playerTarget.position - transform.position;
        toPlayer.y = 0f;
        if (toPlayer.sqrMagnitude < 0.01f) return Vector3.zero;
        toPlayer.Normalize();

        switch (currentIntent)
        {
            case AIIntent.Approach:
            case AIIntent.Sprint:
            case AIIntent.Juggle:
            case AIIntent.Punish:
                return toPlayer;
            case AIIntent.Retreat:
                return -toPlayer;
            default:
                return Vector3.zero;
        }
    }

    private bool IsSafeToAttack(MoveRecord move)
    {
        bool hasDash = move.data.hasForwardDash || move.data.carriesMomentum;
        if (!hasDash) return true;

        float dashDist = 1.5f;
        if (move.data.hasForwardDash && move.data.forwardDashImpulse > 0f)
            dashDist = Mathf.Min(4f, move.data.forwardDashImpulse * 0.25f);
        else if (move.data.carriesMomentum)
            dashDist = 2.5f;

        return IsGroundInDirection(transform.forward, dashDist + 1.5f);
    }

    private Vector3 GetSafeMovementDirection(Vector3 desiredWorldDir, float lookahead)
    {
        if (IsGroundInDirection(desiredWorldDir, lookahead)) return desiredWorldDir;

        float[] offsets = { 15f, -15f, 30f, -30f };
        foreach (float angle in offsets)
        {
            Vector3 test = Quaternion.Euler(0f, angle, 0f) * desiredWorldDir;
            if (IsGroundInDirection(test, lookahead)) return test;
        }
        return Vector3.zero;
    }

    private bool IsGroundInDirection(Vector3 worldDir, float lookahead)
    {
        if (worldDir.sqrMagnitude < 0.001f) return true;
        Vector3 dirN = worldDir.normalized;
        for (float d = 0.5f; d <= lookahead + 0.01f; d += 0.5f)
            if (!HasGroundAt(transform.position + dirN * d)) return false;
        return true;
    }

    private readonly RaycastHit[] _rayBuffer = new RaycastHit[16];

    private bool HasGroundAt(Vector3 pos)
    {
        Vector3 origin = pos + Vector3.up * 2f;
        int n = Physics.RaycastNonAlloc(origin, Vector3.down, _rayBuffer, 6f,
                                        ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var h = _rayBuffer[i];
            if (h.transform.root == transform.root) continue;
            if (playerTarget != null && h.transform.root == playerTarget.root) continue;
            if (h.collider.attachedRigidbody != null &&
                h.collider.attachedRigidbody.TryGetComponent<PlayerController>(out _))
                continue;
            return true;
        }
        return false;
    }

    // =========================================================================
    // SPATIAL AWARENESS
    // =========================================================================

    private bool IsPlayerNearEdge()
    {
        if (Time.time - lastEdgeCheckTime > 0.1f)
        {
            lastEdgeCheckTime = Time.time;
            cachedPlayerNearEdge = CheckPlayerNearEdge();
        }
        return cachedPlayerNearEdge;
    }

    private bool CheckPlayerNearEdge()
    {
        if (playerTarget == null) return false;

        Vector3 p = playerTarget.position;
        int noFloor = 0;
        Vector3[] dirs = { Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
        foreach (var d in dirs)
        {
            Vector3 origin = p + d * 2f + Vector3.up * 2f;
            if (!Physics.Raycast(origin, Vector3.down, out _, 6f, groundProbeMask, QueryTriggerInteraction.Ignore))
                noFloor++;
        }
        if (noFloor >= 2) return true;

        var hits = Physics.OverlapSphere(p, 4f, ~0, QueryTriggerInteraction.Collide);
        foreach (var h in hits)
        {
            if (h.GetComponent<KillZone>() != null || h.CompareTag("Respawn")) return true;
        }
        return false;
    }

    // =========================================================================
    // TARGETING
    // =========================================================================

    private void FindPlayerTarget()
    {
        var players = GameObject.FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        foreach (var p in players)
        {
            if (p.gameObject == gameObject) continue;
            if (p.TryGetComponent<DummyAI>(out var other) && other.enabled) continue;
            if (p.TryGetComponent<Health>(out var hp) && hp.isDead.Value) continue;

            playerTarget     = p.transform;
            playerController = p;
            playerCombat     = p.GetComponent<PlayerCombat>();
            playerHealth     = hp;
            playerRb         = p.GetComponent<Rigidbody>();
            playerLastPosition = p.transform.position;
            playerSmoothedVelocity = Vector3.zero;

            if (playerController != null && playerController.groundLayer.value != 0)
                groundProbeMask = playerController.groundLayer;
            else
                groundProbeMask = Physics.DefaultRaycastLayers
                                & ~(1 << gameObject.layer)
                                & ~(1 << p.gameObject.layer);
            return;
        }
    }

    // =========================================================================
    // SELF-LOCKED STATE CHECK
    // =========================================================================

    private bool IsSelfLocked()
    {
        if (combat == null) return false;
        switch (combat.CurrentState)
        {
            case PlayerCombat.CombatState.Launched:
            case PlayerCombat.CombatState.Hitstun:
            case PlayerCombat.CombatState.Grabbed:
            case PlayerCombat.CombatState.GuardBroken:
                return true;
            default: return false;
        }
    }

    // =========================================================================
    // PERSONALITY PRESETS
    // =========================================================================

    private void ApplyPersonalityPreset(DummyState state)
    {
        if (useCustomPersonality) return;

        personality = state switch
        {
            DummyState.Training => new AIPersonality
            {
                aggression = 0.3f,  blockChance = 0f,    comboChance = 0.2f,
                punishChance = 0f,  antiAirChance = 0f,  techRollChance = 0f,
                specialChance = 0f, edgeKillChance = 0f, jumpInChance = 0f,
                reactionTime = 0.5f, decisionInterval = 1.0f, blockHoldTime = 0.3f
            },

            DummyState.Defensive => new AIPersonality
            {
                aggression = 0.25f, blockChance = 0.9f,  comboChance = 0.45f,
                punishChance = 0.85f, antiAirChance = 0.7f, techRollChance = 0.85f,
                specialChance = 0.2f, edgeKillChance = 0.5f, jumpInChance = 0.05f,
                reactionTime = 0.13f, decisionInterval = 0.22f, blockHoldTime = 0.55f
            },

            DummyState.Aggressive => new AIPersonality
            {
                aggression = 0.9f,  blockChance = 0.3f,  comboChance = 0.75f,
                punishChance = 0.6f, antiAirChance = 0.4f, techRollChance = 0.4f,
                specialChance = 0.4f, edgeKillChance = 0.85f, jumpInChance = 0.2f,
                reactionTime = 0.2f, decisionInterval = 0.15f, blockHoldTime = 0.25f
            },

            DummyState.Expert => new AIPersonality
            {
                aggression = 0.8f,
                blockChance = 1.0f,
                comboChance = 1.0f,
                punishChance = 1.0f,
                antiAirChance = 1.0f,
                techRollChance = 1.0f,
                specialChance = 0.5f,
                edgeKillChance = 1.0f,
                jumpInChance = 0.15f,
                reactionTime = 0.05f,
                decisionInterval = 0.06f,
                blockHoldTime = 0.1f,
            },

            // ── DEBUG: AlwaysBlock ──────────────────────────────────────
            // Holds block indefinitely. Never attacks. Drives the real
            // Parry → Blocking transition via SetAIBlockHeld(true).
            DummyState.AlwaysBlock => new AIPersonality
            {
                aggression = 0f,   blockChance = 1.0f, comboChance = 0f,
                punishChance = 0f, antiAirChance = 0f, techRollChance = 0f,
                specialChance = 0f, edgeKillChance = 0f, jumpInChance = 0f,
                reactionTime = 0.02f, decisionInterval = 0.1f, blockHoldTime = 0.6f
            },

            // ── DEBUG: AlwaysParry ──────────────────────────────────────
            // Forces a fresh parry window aligned with each incoming swing.
            // Successful parry dizzies the attacker for 120 frames.
            DummyState.AlwaysParry => new AIPersonality
            {
                aggression = 0f,   blockChance = 1.0f, comboChance = 0f,
                punishChance = 0f, antiAirChance = 0f, techRollChance = 0f,
                specialChance = 0f, edgeKillChance = 0f, jumpInChance = 0f,
                reactionTime = 0.02f, decisionInterval = 0.05f, blockHoldTime = 0.2f
            },

            _ => new AIPersonality // Balanced (default)
            {
                aggression = 0.6f, blockChance = 0.62f, comboChance = 0.6f,
                punishChance = 0.65f, antiAirChance = 0.6f, techRollChance = 0.6f,
                specialChance = 0.3f, edgeKillChance = 0.7f, jumpInChance = 0.12f,
                reactionTime = 0.16f, decisionInterval = 0.22f, blockHoldTime = 0.4f
            }
        };
    }

    // =========================================================================
    // DEBUG GIZMOS
    // =========================================================================

    private void OnDrawGizmosSelected()
    {
        if (!drawDebugGizmos || !Application.isPlaying) return;

        Gizmos.color = new Color(1f, 0.3f, 0.3f, 0.45f);
        Gizmos.DrawWireSphere(transform.position, 1.5f);
        Gizmos.color = new Color(1f, 0.9f, 0.3f, 0.35f);
        Gizmos.DrawWireSphere(transform.position, 2.5f);
        Gizmos.color = new Color(0.3f, 1f, 0.3f, 0.25f);
        Gizmos.DrawWireSphere(transform.position, 3.5f);

        Color intentColor = currentIntent switch
        {
            AIIntent.Sprint         => new Color(0f, 1f, 1f),
            AIIntent.Approach       => new Color(0.3f, 0.6f, 1f),
            AIIntent.Retreat        => new Color(1f, 0.6f, 0.3f),
            AIIntent.Bait           => new Color(1f, 1f, 0f),
            AIIntent.Block          => new Color(0f, 1f, 0f),
            AIIntent.Attack         => new Color(1f, 0f, 0f),
            AIIntent.Punish         => new Color(1f, 0.3f, 1f),
            AIIntent.Juggle         => new Color(1f, 0.5f, 0f),
            AIIntent.AntiAir        => new Color(0.8f, 0.4f, 1f),
            AIIntent.DownedPressure => new Color(0.5f, 0.5f, 0.5f),
            AIIntent.JumpIn         => new Color(0f, 1f, 0.5f),
            _                       => Color.white
        };
        Gizmos.color = intentColor;
        Gizmos.DrawWireCube(transform.position + Vector3.up * 2.2f, Vector3.one * 0.3f);

        if (combat != null)
        {
            Gizmos.color = combat.CurrentState switch
            {
                PlayerCombat.CombatState.Startup  => Color.cyan,
                PlayerCombat.CombatState.Active   => Color.green,
                PlayerCombat.CombatState.Recovery => Color.yellow,
                PlayerCombat.CombatState.Hitstun  => Color.magenta,
                PlayerCombat.CombatState.Launched => Color.red,
                PlayerCombat.CombatState.Parry    => new Color(0.3f, 1f, 0.8f),
                PlayerCombat.CombatState.Blocking => new Color(0.1f, 0.5f, 0.2f),
                _                                 => Color.white
            };
            Gizmos.DrawWireCube(transform.position + Vector3.up * 1.8f, Vector3.one * 0.2f);
        }

        if (playerTarget != null)
        {
            Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.7f);
            Gizmos.DrawLine(transform.position + Vector3.up * 1.5f,
                            playerTarget.position + Vector3.up * 1.5f);
        }

        if (playerTarget != null && cachedPlayerNearEdge)
        {
            Gizmos.color = new Color(1f, 0f, 0f, 0.35f);
            Gizmos.DrawWireSphere(playerTarget.position, 2.5f);
        }
    }
}