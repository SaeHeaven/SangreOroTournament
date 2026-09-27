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
    }

    [Header("Combat References")]
    public Transform attackPoint;
    public Animator animator;

    [Header("Moveset Matrix (60 FPS Basis)")]
    // 8-Frame Total Jab (2 Startup, 2 Active, 4 Recovery, 4 Hitstop)
    public MoveData lightNeutral = new MoveData { moveName = "Light Neutral", animStateName = "LightPunch", startupFrames = 2, activeFrames = 2, recoveryFrames = 4, hitstopFrames = 4, damage = 8, knockbackForce = 3f, radius = 1.2f, lockMovement = true, canCancelToHeavy = true };
    public MoveData heavyNeutral = new MoveData { moveName = "Heavy Neutral", animStateName = "HeavyPunch", startupFrames = 10, activeFrames = 5, recoveryFrames = 18, hitstopFrames = 8, damage = 25, knockbackForce = 12f, radius = 1.8f, lockMovement = true, canCancelToHeavy = false };

    private CombatState currentState = CombatState.Idle;
    private MoveData currentMove;
    private float stateTimer = 0f;
    private float hitstopTimer = 0f;

    private bool bufferedLightInput = false;
    private bool bufferedHeavyInput = false;

    public CombatState CurrentState => currentState;
    public bool CanMove => currentState == CombatState.Idle || (currentState == CombatState.Recovery && !currentMove.lockMovement);

    private void Start()
    {
        if (animator == null) animator = GetComponentInChildren<Animator>();
    }

 void Update()
    {
        if (!IsOwner) return;

        // Hitstop Freeze Engine
        if (hitstopTimer > 0f)
        {
            hitstopTimer -= Time.deltaTime;
            if (animator != null) animator.speed = 0f;

            if (hitstopTimer <= 0f)
            {
                if (animator != null) animator.speed = 1f;
            }
            return;
        }
        else
        {
            if (animator != null && animator.speed == 0f)
            {
                animator.speed = 1f;
            }
        }

        // ONLY poll mouse input if this object is NOT an AI dummy
        bool isAI = TryGetComponent<DummyAI>(out var ai) && ai.enabled;
        if (!isAI && Mouse.current != null)
        {
            if (Mouse.current.leftButton.wasPressedThisFrame)
            {
                TryLightAttack();
            }
            if (Mouse.current.rightButton.wasPressedThisFrame)
            {
                TryHeavyAttack();
            }
        }

        if (currentState != CombatState.Idle)
        {
            stateTimer -= Time.deltaTime;
            ProcessCombatStateMachine();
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
                    currentState = CombatState.Recovery;
                    stateTimer = currentMove.recoveryFrames * frameTime;
                }
                break;

            case CombatState.Recovery:
                if (bufferedLightInput)
                {
                    bufferedLightInput = false;
                    ExecuteMove(lightNeutral);
                    return;
                }

                if (currentMove.canCancelToHeavy && bufferedHeavyInput)
                {
                    bufferedHeavyInput = false;
                    ExecuteMove(heavyNeutral);
                    return;
                }

                if (stateTimer <= 0f)
                {
                    currentState = CombatState.Idle;
                    bufferedLightInput = false;
                    bufferedHeavyInput = false;
                    ResetToLocomotionClientRpc();
                }
                break;

            case CombatState.Hitstun:
                if (stateTimer <= 0f)
                {
                    currentState = CombatState.Idle;
                    ResetToLocomotionClientRpc();
                }
                break;
        }
    }

    public void TryLightAttack()
    {
        if (currentState == CombatState.Idle)
        {
            ExecuteMove(lightNeutral);
        }
        else if (currentState == CombatState.Recovery || currentState == CombatState.Startup || currentState == CombatState.Active)
        {
            bufferedLightInput = true;
        }
    }

    public void TryHeavyAttack()
    {
        if (currentState == CombatState.Idle)
        {
            ExecuteMove(heavyNeutral);
        }
        else if (currentState == CombatState.Recovery && currentMove.canCancelToHeavy)
        {
            bufferedHeavyInput = true;
        }
    }

    private void ExecuteMove(MoveData move)
    {
        currentMove = move;
        currentState = CombatState.Startup;

        float frameTime = 1f / 60f;
        stateTimer = move.startupFrames * frameTime;

        PlayAnimationInstantClientRpc(move.animStateName);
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
        if (animator != null) animator.Play("Locomotion", 0, 0f);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void TriggerHitboxServerRpc()
    {
        Vector3 strikePosition = attackPoint != null ? attackPoint.position : transform.position + transform.forward;
        Collider[] hitEnemies = Physics.OverlapSphere(strikePosition, currentMove.radius);

        float hitstopSeconds = currentMove.hitstopFrames / 60f;

        foreach (Collider enemy in hitEnemies)
        {
            if (enemy.TryGetComponent<Health>(out Health hp) && hp.NetworkObjectId != NetworkObjectId)
            {
                Vector3 direction = (enemy.transform.position - transform.position).normalized;
                direction.y = 0.4f;

                ApplyHitstopClientRpc(hitstopSeconds);
                hp.TakeDamage(currentMove.damage, direction, currentMove.knockbackForce, OwnerClientId, hitstopSeconds);
                break;
            }
        }
    }

    [ClientRpc]
    private void PlayAnimationInstantClientRpc(string animStateName)
    {
        if (animator != null && !string.IsNullOrEmpty(animStateName))
        {
            animator.Play(animStateName, 0, 0f);
        }
    }

    [ClientRpc]
    private void ResetToLocomotionClientRpc()
    {
        if (animator != null && currentState == CombatState.Idle)
        {
            animator.Play("Locomotion", 0, 0f);
        }
    }

    void OnDrawGizmosSelected()
    {
        Vector3 position = attackPoint != null ? attackPoint.position : transform.position + transform.forward;
        Gizmos.color = currentState == CombatState.Active ? Color.red : Color.blue;
        Gizmos.DrawWireSphere(position, currentMove.radius > 0 ? currentMove.radius : 1.5f);
    }
}