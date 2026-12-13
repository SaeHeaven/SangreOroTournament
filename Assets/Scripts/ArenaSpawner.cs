using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public class ArenaSpawner : NetworkBehaviour
{
    [Header("Character Roster")]
    [Tooltip("Assign all CharacterData assets in the exact same order as your prison cell channels.")]
    public CharacterData[] characterRoster;
    [Tooltip("Fallback prefab if roster is empty or index is out of range.")]
    public GameObject fallbackPlayerPrefab;

    [Header("Spawner Settings")]
    [Tooltip("If checked, automatically spawns an AI Dummy when hosting alone.")]
    public bool spawnDummyInSoloPlay = true;

    public override void OnNetworkSpawn()
    {
        if (!IsServer) return;

        if (LobbyDataStore.Instance != null)
        {
            LobbyDataStore.Instance.InitializeScoresForMatch();
        }

        foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
        {
            SpawnPlayer(client.ClientId);
        }

        if (spawnDummyInSoloPlay && NetworkManager.Singleton.ConnectedClientsList.Count == 1)
        {
            SpawnDummy();
        }
    }

    private GameObject ResolveCharacterPrefab(int characterIndex)
    {
        if (characterRoster != null && characterIndex >= 0 && characterIndex < characterRoster.Length)
        {
            if (characterRoster[characterIndex] != null && characterRoster[characterIndex].fighterPrefab != null)
                return characterRoster[characterIndex].fighterPrefab;
        }
        return fallbackPlayerPrefab;
    }

    private void SpawnPlayer(ulong clientId)
    {
        int selectedIndex = LobbyDataStore.Instance != null
            ? LobbyDataStore.Instance.GetPlayerClass(clientId)
            : ClassSelectionManager.GetClass(clientId);

        GameObject prefabToSpawn = ResolveCharacterPrefab(selectedIndex);
        if (prefabToSpawn == null)
        {
            Debug.LogError("[ArenaSpawner] No fighterPrefab assigned for selected character!");
            return;
        }

        Vector3 spawnPos = SpawnManager.Instance != null ? SpawnManager.Instance.GetNextSpawnPoint() : Vector3.zero;
        GameObject playerInstance = Instantiate(prefabToSpawn, spawnPos, Quaternion.identity);

        if (playerInstance.TryGetComponent<DummyAI>(out var ai))
        {
            ai.enabled = false;
        }

        playerInstance.GetComponent<NetworkObject>().SpawnAsPlayerObject(clientId);
    }

    private void SpawnDummy()
    {
        GameObject dummyPrefab = ResolveCharacterPrefab(0);
        if (dummyPrefab == null) return;

        Vector3 spawnPos = SpawnManager.Instance != null ? SpawnManager.Instance.GetNextSpawnPoint() : new Vector3(0f, 0f, 3f);
        GameObject dummyInstance = Instantiate(dummyPrefab, spawnPos, Quaternion.identity);

        if (dummyInstance.TryGetComponent<PlayerInput>(out var input))
        {
            input.enabled = false;
        }

        if (dummyInstance.TryGetComponent<DummyAI>(out var ai))
        {
            ai.enabled = true;
        }

        dummyInstance.GetComponent<NetworkObject>().Spawn();
    }
}