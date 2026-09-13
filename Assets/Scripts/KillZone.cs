using Unity.Netcode;
using UnityEngine;

public class KillZone : MonoBehaviour
{
    private void OnTriggerEnter(Collider other)
    {
        if (!NetworkManager.Singleton.IsServer) return;

        if (other.TryGetComponent<Health>(out var health))
        {
            // This triggers the scoring, the hiding, and the MatchManager check!
            health.Die(); 
        }
    }

    void RespawnPlayer(NetworkObject playerNetObj)
    {
        // Ask the manager for a point
        Vector3 spawnPos = SpawnManager.Instance.GetNextSpawnPoint();
        
        playerNetObj.transform.position = spawnPos;
        
        if (playerNetObj.TryGetComponent<Rigidbody>(out Rigidbody rb))
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero; // Stops them from spinning wildly
        }

        if (playerNetObj.TryGetComponent<Health>(out Health health))
        {
            health.currentHealth.Value = 100;
        }
    }
}