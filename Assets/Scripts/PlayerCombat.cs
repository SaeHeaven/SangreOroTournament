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
        public int startupFrames;
        public int activeFrames;
        public int recoveryFrames;
        public int damage;
        public float knockbackForce;
        public float radius;
        public bool canCancelToHeavy;
    }

    [Header("Combat Settings")]
    public Transform attackPoint;

    [Header("Moveset Matrix (60 FPS Basis)")]
    public MoveData lightAttack = new MoveData { moveName = "Light Strike", startupFrames = 4, activeFrames = 3, recoveryFrames = 10, damage = 10, knockbackForce = 4f, radius = 1.2f, canCancelToHeavy = true };
    public MoveData heavyAttack = new MoveData { moveName = "Heavy Slam", startupFrames = 10, activeFrames = 5, recoveryFrames = 22, damage = 25, knockbackForce = 12f, radius = 1.8f, canCancelToHeavy = false };

    private CombatState currentState = CombatState.Idle;
    private MoveData currentMove;
    private float stateTimer = 0f;
    private bool bufferedHeavyInput = false;

    public CombatState CurrentState => currentState;
    public bool CanMove => currentState == CombatState.Idle || currentState == CombatState.Recovery;

    void Update()
    {
        if (!IsOwner) return;

        // Mouse input processing
        if (Mouse.current != null)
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

        // Advance state timing based on 60 FPS frame timing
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
                if (currentMove.canCancelToHeavy && bufferedHeavyInput)
                {
                    bufferedHeavyInput = false;
                    ExecuteMove(heavyAttack);
                    return;
                }

                if (stateTimer <= 0f)
                {
                    currentState = CombatState.Idle;
                    bufferedHeavyInput = false;
                }
                break;

            case CombatState.Hitstun:
                if (stateTimer <= 0f)
                {
                    currentState = CombatState.Idle;
                    Debug.Log("[PlayerCombat] Hitstun ended. Returned to Idle.");
                }
                break;
        }
    }

    public void TryLightAttack()
    {
        if (currentState == CombatState.Idle)
        {
            ExecuteMove(lightAttack);
        }
    }

    public void TryHeavyAttack()
    {
        if (currentState == CombatState.Idle)
        {
            ExecuteMove(heavyAttack);
        }
        else if (currentState == CombatState.Recovery && currentMove.canCancelToHeavy)
        {
            bufferedHeavyInput = true;
        }
    }

    [ClientRpc]
    public void ApplyHitstunClientRpc(float durationInSeconds)
    {
        currentState = CombatState.Hitstun;
        stateTimer = durationInSeconds;
        bufferedHeavyInput = false;

        Debug.Log($"[PlayerCombat] Hitstun applied for {durationInSeconds}s!");

        if (TryGetComponent<Renderer>(out Renderer rend))
        {
            rend.material.color = Color.magenta;
            Invoke(nameof(ResetVisualColor), durationInSeconds);
        }
    }

    private void ExecuteMove(MoveData move)
    {
        currentMove = move;
        currentState = CombatState.Startup;
        float frameTime = 1f / 60f;
        stateTimer = move.startupFrames * frameTime;

        Debug.Log($"[PlayerCombat] Executing move: {move.moveName} (State: Startup)");
        TriggerMoveVisualClientRpc(move.moveName);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void TriggerHitboxServerRpc()
    {
        Vector3 strikePosition = attackPoint != null ? attackPoint.position : transform.position + transform.forward;
        Collider[] hitEnemies = Physics.OverlapSphere(strikePosition, currentMove.radius);

        foreach (Collider enemy in hitEnemies)
        {
            if (enemy.TryGetComponent<Health>(out Health hp) && hp.NetworkObjectId != NetworkObjectId)
            {
                Vector3 direction = (enemy.transform.position - transform.position).normalized;
                direction.y = 0.4f;
                hp.TakeDamage(currentMove.damage, direction, currentMove.knockbackForce, OwnerClientId);
            }
        }
    }

    [ClientRpc]
    private void TriggerMoveVisualClientRpc(string moveName)
    {
        if (currentState == CombatState.Hitstun) return;

        if (TryGetComponent<Renderer>(out Renderer rend))
        {
            rend.material.color = moveName.Contains("Heavy") ? Color.red : Color.yellow;
            Invoke(nameof(ResetVisualColor), 0.15f);
        }
    }

    private void ResetVisualColor()
    {
        if (currentState == CombatState.Hitstun) return;

        if (TryGetComponent<Renderer>(out Renderer rend))
        {
            rend.material.color = Color.white;
        }
    }

    void OnDrawGizmosSelected()
    {
        Vector3 position = attackPoint != null ? attackPoint.position : transform.position + transform.forward;
        Gizmos.color = currentState == CombatState.Active ? Color.red : Color.blue;
        Gizmos.DrawWireSphere(position, currentMove.radius > 0 ? currentMove.radius : 1.5f);
    }
}