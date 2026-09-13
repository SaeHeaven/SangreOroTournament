using UnityEngine;
using Unity.Netcode;
using System.Collections.Generic;

public class LobbyDataStore : NetworkBehaviour
{
    public static LobbyDataStore Instance;

    [System.Serializable]
    public struct PlayerScoreEntry : INetworkSerializable, System.IEquatable<PlayerScoreEntry>
    {
        public ulong ClientId;
        public int Score;
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter {
            serializer.SerializeValue(ref ClientId);
            serializer.SerializeValue(ref Score);
        }
        public bool Equals(PlayerScoreEntry other) => ClientId == other.ClientId;
    }

    [System.Serializable]
    public struct PlayerClassEntry : INetworkSerializable, System.IEquatable<PlayerClassEntry>
    {
        public ulong ClientId;
        public int ClassId;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref ClientId);
            serializer.SerializeValue(ref ClassId);
        }

        public bool Equals(PlayerClassEntry other) => ClientId == other.ClientId;
    }

    public Dictionary<ulong, int> playerSelections = new Dictionary<ulong, int>();
    public NetworkList<PlayerScoreEntry> syncedScores;
    public NetworkList<PlayerClassEntry> syncedClasses;

    private void Awake()
    {
        syncedScores = new NetworkList<PlayerScoreEntry>();
        syncedClasses = new NetworkList<PlayerClassEntry>();

        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }
    }

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();
    }

    public override void OnNetworkDespawn()
    {
        base.OnNetworkDespawn();
    }

    public void InitializeScoresForMatch()
    {
        if (!IsServer) return;

        syncedScores.Clear();
        foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
        {
            syncedScores.Add(new PlayerScoreEntry { ClientId = client.ClientId, Score = 0 });
        }
        syncedScores.Add(new PlayerScoreEntry { ClientId = 99, Score = 0 });
    }

    public void OnScoresChanged()
    {
        if (IsServer)
        {
            RefreshAllScoreboardsClientRpc();
        }
    }

    public void ResetAllScores()
    {
        if (!IsServer) return;

        List<PlayerScoreEntry> newScores = new List<PlayerScoreEntry>();

        foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
        {
            newScores.Add(new PlayerScoreEntry { ClientId = client.ClientId, Score = 0 });
        }

        syncedScores.Clear();
        foreach (var entry in newScores)
        {
            syncedScores.Add(entry);
        }
    }

    public void AddScore(ulong playerId)
    {
        if (!IsServer) return;

        List<PlayerScoreEntry> tempList = new List<PlayerScoreEntry>();

        foreach (var entry in syncedScores)
        {
            tempList.Add(entry);
        }

        bool playerFound = false;
        for (int i = 0; i < tempList.Count; i++)
        {
            if (tempList[i].ClientId == playerId)
            {
                PlayerScoreEntry updatedEntry = tempList[i];
                updatedEntry.Score++;
                tempList[i] = updatedEntry;
                playerFound = true;
                break;
            }
        }

        if (!playerFound) return;

        syncedScores.Clear();
        foreach (var entry in tempList)
        {
            syncedScores.Add(entry);
        }
    }

    [ClientRpc]
    private void RefreshAllScoreboardsClientRpc()
    {
        ScoreboardUI[] scoreboards = GameObject.FindObjectsByType<ScoreboardUI>(FindObjectsSortMode.None);
        foreach (var scoreboard in scoreboards)
        {
            scoreboard.ForceUpdateScoreboard();
        }
    }

    public void SetPlayerClass(ulong clientId, int classId)
    {
        if (!IsServer) return;

        playerSelections[clientId] = classId;

        for (int i = 0; i < syncedClasses.Count; i++)
        {
            if (syncedClasses[i].ClientId == clientId)
            {
                var entry = syncedClasses[i];
                entry.ClassId = classId;
                syncedClasses[i] = entry;
                return;
            }
        }

        syncedClasses.Add(new PlayerClassEntry { ClientId = clientId, ClassId = classId });
    }

    public int GetPlayerClass(ulong clientId)
    {
        foreach (var entry in syncedClasses)
        {
            if (entry.ClientId == clientId)
                return entry.ClassId;
        }

        if (playerSelections.ContainsKey(clientId))
            return playerSelections[clientId];

        return 0;
    }

    public void EnsureSpawned()
    {
        // Placeholder for compatibility
    }
}