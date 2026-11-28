using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Handles stage blast zones and boundary triggers.
/// Triggers player death upon entry and manages server-side respawning.
/// </summary>
public class KillZone : MonoBehaviour
{
    private void OnTriggerEnter(Collider other)
    {
        if (!NetworkManager.Singleton.IsServer) return;

        if (other.TryGetComponent<Health>(out var health))
        {
            // Triggers scoring, hides mesh, and reports round status to MatchManager
            health.Die();
        }
    }

    /// <summary>
    /// Repositions player to a valid spawn point, clears rigidbodies, and resets accumulated damage to 0%.
    /// </summary>
    public void RespawnPlayer(NetworkObject playerNetObj)
    {
        if (!NetworkManager.Singleton.IsServer || playerNetObj == null) return;

        Vector3 spawnPos = SpawnManager.Instance != null ? SpawnManager.Instance.GetNextSpawnPoint() : Vector3.zero;
        playerNetObj.transform.position = spawnPos;

        if (playerNetObj.TryGetComponent<Rigidbody>(out Rigidbody rb))
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        if (playerNetObj.TryGetComponent<Health>(out Health health))
        {
            // Resets accumulated damage percentage back to 0%
            health.InitializeHealth(0);
        }
    }
}