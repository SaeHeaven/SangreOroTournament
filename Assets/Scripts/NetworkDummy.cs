using Unity.Netcode;
using UnityEngine;

public class NetworkDummy : NetworkBehaviour
{
    public override void OnNetworkSpawn()
    {
        // Only the Host should manage the dummy's stats
        if (!IsServer) return;

        // Give the dummy a fake entry in our Scoreboard/Lobby system
        // We use a high ID like 99 to avoid clashing with real players
        if (LobbyDataStore.Instance != null)
        {
            if (!LobbyDataStore.Instance.playerSelections.ContainsKey(99))
            {
                LobbyDataStore.Instance.AddScore(99);
            }
        }
    }
}