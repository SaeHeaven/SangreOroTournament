using Unity.Netcode;
using UnityEngine;

public class DummyAI : NetworkBehaviour
{
    public enum DummyState
    {
        Stand,      // Standard practice dummy (does not move or attack)
        Aggressive  // Walks toward player and executes combos
    }

    [Header("AI Configuration")]
    public DummyState mode = DummyState.Aggressive;
    public float attackRange = 1.6f;
    public float decisionCooldown = 0.4f;

    private PlayerController controller;
    private PlayerCombat combat;
    private Transform playerTarget;
    private float decisionTimer = 0f;

    private void Start()
    {
        controller = GetComponent<PlayerController>();
        combat = GetComponent<PlayerCombat>();
    }

    private void Update()
    {
        // Only run AI logic on the Host/Server instance owning the dummy
        if (!IsServer) return;

        if (playerTarget == null)
        {
            FindPlayerTarget();
            if (playerTarget == null) return;
        }

        if (mode == DummyState.Stand)
        {
            if (controller != null) controller.SetAIMoveInput(Vector2.zero);
            return;
        }

        // AGGRESSIVE MODE LOGIC
        Vector3 dirToPlayer = playerTarget.position - transform.position;
        dirToPlayer.y = 0f;
        float distance = dirToPlayer.magnitude;

        // Face player target
        if (dirToPlayer.sqrMagnitude > 0.001f)
        {
            Quaternion targetRot = Quaternion.LookRotation(dirToPlayer);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * 10f);
        }

        // Movement & Attack Decisions
        if (distance > attackRange)
        {
            // Move forward toward target
            if (controller != null && combat != null && combat.CanMove)
            {
                controller.SetAIMoveInput(new Vector2(0f, 1f));
            }
        }
        else
        {
            // In range: Stop moving and attack
            if (controller != null) controller.SetAIMoveInput(Vector2.zero);

            decisionTimer -= Time.deltaTime;
            if (decisionTimer <= 0f && combat != null && combat.CurrentState == PlayerCombat.CombatState.Idle)
            {
                decisionTimer = decisionCooldown;
                PerformAIAttackSequence();
            }
        }
    }

    private void PerformAIAttackSequence()
    {
        int roll = Random.Range(0, 100);

        if (roll < 50)
        {
            // Double Jab
            combat.TryLightAttack();
            Invoke(nameof(TriggerSecondJab), 0.12f);
        }
        else if (roll < 80)
        {
            // Jab into Heavy Gatling Combo
            combat.TryLightAttack();
            Invoke(nameof(TriggerGatlingHeavy), 0.1f);
        }
        else
        {
            // Heavy Attack
            combat.TryHeavyAttack();
        }
    }

    private void TriggerSecondJab() => combat?.TryLightAttack();
    private void TriggerGatlingHeavy() => combat?.TryHeavyAttack();

    private void FindPlayerTarget()
    {
        PlayerController[] players = GameObject.FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        foreach (var p in players)
        {
            // Find the human player (Owner of their client)
            if (p.gameObject != gameObject && p.IsOwner)
            {
                playerTarget = p.transform;
                break;
            }
        }
    }
}