using Unity.Netcode;
using UnityEngine;

public class ArenaSpawner : NetworkBehaviour
{
    // Now you can drag your player prefab directly here in the Inspector
    public GameObject playerPrefab;

    
        public override void OnNetworkSpawn()
    {
        if (!IsServer) return;

        // Trigger the score initialization before spawning players
        if (LobbyDataStore.Instance != null)
        {
            LobbyDataStore.Instance.InitializeScoresForMatch();
        }

        foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
        {
            SpawnPlayer(client.ClientId);
        }
    }
    private void SpawnPlayer(ulong clientId)
    {
        Vector3 spawnPos = SpawnManager.Instance.GetNextSpawnPoint();
        
        // Instantiate the prefab
        GameObject playerInstance = Instantiate(playerPrefab, spawnPos, Quaternion.identity);

        // Turn it into the official Player Object for that client
        playerInstance.GetComponent<NetworkObject>().SpawnAsPlayerObject(clientId);
    }
}