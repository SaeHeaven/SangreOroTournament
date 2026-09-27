using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public class ArenaSpawner : NetworkBehaviour
{
    [Header("Spawner Settings")]
    public GameObject playerPrefab;
    [Tooltip("If checked, automatically spawns an AI Dummy when hosting alone.")]
    public bool spawnDummyInSoloPlay = true;

    public override void OnNetworkSpawn()
    {
        if (!IsServer) return;

        if (LobbyDataStore.Instance != null)
        {
            LobbyDataStore.Instance.InitializeScoresForMatch();
        }

        // 1. Spawn connected human players
        foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
        {
            SpawnPlayer(client.ClientId);
        }

        // 2. If testing solo as Host, spawn an AI Dummy
        if (spawnDummyInSoloPlay && NetworkManager.Singleton.ConnectedClientsList.Count == 1)
        {
            SpawnDummy();
        }
    }

    private void SpawnPlayer(ulong clientId)
    {
        Vector3 spawnPos = SpawnManager.Instance != null ? SpawnManager.Instance.GetNextSpawnPoint() : Vector3.zero;
        GameObject playerInstance = Instantiate(playerPrefab, spawnPos, Quaternion.identity);

        // Disable AI logic on human player
        if (playerInstance.TryGetComponent<DummyAI>(out var ai))
        {
            ai.enabled = false;
        }

        playerInstance.GetComponent<NetworkObject>().SpawnAsPlayerObject(clientId);
    }

    private void SpawnDummy()
    {
        Vector3 spawnPos = SpawnManager.Instance != null ? SpawnManager.Instance.GetNextSpawnPoint() : new Vector3(0f, 0f, 3f);
        GameObject dummyInstance = Instantiate(playerPrefab, spawnPos, Quaternion.identity);

        // Disable human inputs on AI dummy
        if (dummyInstance.TryGetComponent<PlayerInput>(out var input))
        {
            input.enabled = false;
        }

        // Enable AI decision script on dummy
        if (dummyInstance.TryGetComponent<DummyAI>(out var ai))
        {
            ai.enabled = true;
        }

        dummyInstance.GetComponent<NetworkObject>().Spawn();
        Debug.Log("[ArenaSpawner] AI Dummy Bot successfully spawned!");
    }
}