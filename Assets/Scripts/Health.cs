using Unity.Netcode;
using UnityEngine;

public class Health : NetworkBehaviour
{
    public NetworkVariable<int> currentHealth = new NetworkVariable<int>(100);
    public NetworkVariable<ulong> lastHitterId = new NetworkVariable<ulong>(999);
    public NetworkVariable<bool> isDead = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private float lastHitTime;
    private const float KILL_CREDIT_TIME = 5f;
    private int maxHP;

    public void InitializeHealth(int amount)
    {
        if (!IsServer) return;
        maxHP = amount;
        currentHealth.Value = amount;
        lastHitterId.Value = 999;
        isDead.Value = false;
    }

    public void TakeDamage(int amount, Vector3 knockbackDir, float force, ulong attackerId)
    {
        if (!IsServer) return;

        lastHitterId.Value = attackerId;
        lastHitTime = Time.time;
        currentHealth.Value -= amount;

        if (TryGetComponent<Rigidbody>(out Rigidbody rb))
        {
            rb.AddForce(knockbackDir * force, ForceMode.Impulse);
        }

        // Apply 0.35 seconds of hitstun to target
        if (TryGetComponent<PlayerCombat>(out PlayerCombat combat))
        {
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
        if (!IsServer) return;

        if (lastHitterId.Value != 999 && LobbyDataStore.Instance != null)
        {
            LobbyDataStore.Instance.AddScore(lastHitterId.Value);
            TriggerScoreboardUpdateClientRpc();
        }

        isDead.Value = true;
        SetPlayerVisibleClientRpc(false);
        currentHealth.Value = maxHP;
        lastHitterId.Value = 999;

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
        MeshRenderer meshRenderer = GetComponent<MeshRenderer>();
        if (meshRenderer != null)
            meshRenderer.enabled = visible;

        foreach (var renderer in GetComponentsInChildren<Renderer>())
            renderer.enabled = visible;

        Collider collider = GetComponent<Collider>();
        if (collider != null)
            collider.enabled = visible;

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