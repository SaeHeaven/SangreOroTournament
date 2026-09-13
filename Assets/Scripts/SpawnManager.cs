using UnityEngine;
using Unity.Netcode;
using System.Collections.Generic;

public class SpawnManager : NetworkBehaviour
{
    public static SpawnManager Instance;
    private GameObject[] spawnPoints;
    
    // Change this to NetworkVariable
    public NetworkVariable<int> nextSpawnIndex = new NetworkVariable<int>(0);

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        
        spawnPoints = GameObject.FindGameObjectsWithTag("Respawn");
    }

    public Vector3 GetNextSpawnPoint()
    {
        if (spawnPoints.Length == 0) return Vector3.up * 5; // Fallback

        Vector3 pos = spawnPoints[nextSpawnIndex.Value].transform.position;
        
        // Only server should increment the index
        if (IsServer)
        {
            // Cycle through points (0, 1, 2, 3, then back to 0)
            nextSpawnIndex.Value = (nextSpawnIndex.Value + 1) % spawnPoints.Length;
        }
        
        return pos;
    }
}