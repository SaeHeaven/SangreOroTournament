using Unity.Netcode;
using UnityEngine;

public class Health : NetworkBehaviour
{
    public NetworkVariable<int> currentHealth = new NetworkVariable<int>(100);
    public NetworkVariable<ulong> lastHitterId = new NetworkVariable<ulong>(999);
    public NetworkVariable<bool> isDead = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private float lastHitTime;
    private const float KILL_CREDIT_TIME = 5f;
    private int maxHP = 100;

    public void InitializeHealth(int amount)
    {
        if (!IsServer) return;
        maxHP = amount;
        currentHealth.Value = amount;
        lastHitterId.Value = 999;
        isDead.Value = false;
    }

public void TakeDamage(int amount, Vector3 knockbackDir, float force, ulong attackerId, float hitstopDuration = 0.066f)
{
    if (!IsServer) return;

    // --- DIAMOND STANCE MASK SHATTER CHECK ---
    if (TryGetComponent<PlayerCombat>(out PlayerCombat combat) && combat.CheckIsArmored())
    {
        // Absorb hit with 50% reduced damage and trigger Mask Shatter
        int reducedDamage = Mathf.RoundToInt(amount * 0.5f);
        currentHealth.Value -= reducedDamage;
        lastHitterId.Value = attackerId;
        lastHitTime = Time.time;

        combat.TriggerMaskShatter(attackerId);
        return; // Prevents hitstun so Sò can counter-attack immediately!
    }

    // Standard Damage Application
    lastHitterId.Value = attackerId;
    lastHitTime = Time.time;
    currentHealth.Value -= amount;

    if (TryGetComponent<Rigidbody>(out Rigidbody rb))
    {
        rb.AddForce(knockbackDir * force, ForceMode.Impulse);
    }

    if (combat != null)
    {
        combat.ApplyHitstopClientRpc(hitstopDuration);
        combat.ApplyHitstunClientRpc(0.35f);
    }

    if (currentHealth.Value <= 0)
    {
        Die();
    }
}

    void Update()
    {
        if (IsServer && lastHitterId.Value != 999)
        {
            if (Time.time - lastHitTime > KILL_CREDIT_TIME)
            {
                lastHitterId.Value = 999;
            }
        }
    }

    public void Die()
    {
        if (!IsServer || isDead.Value) return;

        if (lastHitterId.Value != 999 && LobbyDataStore.Instance != null)
        {
            LobbyDataStore.Instance.AddScore(lastHitterId.Value);
            TriggerScoreboardUpdateClientRpc();
        }

        isDead.Value = true;
        SetPlayerVisibleClientRpc(false);

        if (MatchManager.Instance != null)
        {
            MatchManager.Instance.CheckRoundEnd();
        }
    }

    public void ResetForNewRound()
    {
        if (!IsServer) return;

        currentHealth.Value = maxHP;
        lastHitterId.Value = 999;
        isDead.Value = false;

        SetPlayerVisibleClientRpc(true);
    }

    [ClientRpc]
    private void SetPlayerVisibleClientRpc(bool visible)
    {
        // Toggle mesh renderers strictly on child objects (character model), ignoring root object
        foreach (var renderer in GetComponentsInChildren<Renderer>())
        {
            if (renderer.transform != transform)
            {
                renderer.enabled = visible;
            }
        }

        Collider col = GetComponent<Collider>();
        if (col != null)
            col.enabled = visible;

        if (TryGetComponent<Rigidbody>(out Rigidbody rb))
        {
            rb.isKinematic = !visible;
            if (visible)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
        }
    }

    [ClientRpc]
    private void TriggerScoreboardUpdateClientRpc()
    {
        ScoreboardUI[] scoreboards = GameObject.FindObjectsByType<ScoreboardUI>(FindObjectsSortMode.None);
        foreach (var scoreboard in scoreboards)
        {
            scoreboard.ForceUpdateScoreboard();
        }
    }
}