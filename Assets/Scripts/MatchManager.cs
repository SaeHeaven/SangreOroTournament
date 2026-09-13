using Unity.Netcode;
using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using UnityEngine.InputSystem;

public class MatchManager : NetworkBehaviour
{
    public static MatchManager Instance;
    [SerializeField] private GameObject voteManagerPrefab;
    public NetworkVariable<int> currentRound = new NetworkVariable<int>(1);
    public int maxRounds = 3;
    private bool isSuddenDeath = false;
    private bool isRoundActive = false;
    private bool matchStarted = false;
    private bool matchEnded = false;

    public bool IsMatchEnded() => matchEnded;
    public bool IsRoundActive() => isRoundActive;
    public bool IsMatchStarted() => matchStarted;

    void Awake() => Instance = this;

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            StartCoroutine(WaitForLobbyDataStore());
        }
    }

    private void ResetAllPlayersForNewMatch()
    {
        if (!IsServer) return;

        foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
        {
            NetworkObject playerObj = client.PlayerObject;
            if (playerObj != null)
            {
                PlayerController pc = playerObj.GetComponent<PlayerController>();
                if (pc != null)
                {
                    ResetPlayerForNewMatchClientRpc(client.ClientId);
                }
            }
        }
    }

    [ClientRpc]
    private void ResetPlayerForNewMatchClientRpc(ulong clientId)
    {
        if (NetworkManager.Singleton.LocalClientId != clientId) return;

        var playerController = GetComponent<PlayerController>();
        if (playerController != null)
        {
            playerController.ResetForNewMatch();
        }
    }

    IEnumerator WaitForLobbyDataStore()
    {
        while (LobbyDataStore.Instance == null)
        {
            yield return null;
        }

        yield return new WaitForSeconds(1f);
        ResetAllPlayersForNewMatch();
        yield return new WaitForSeconds(0.5f);

        LobbyDataStore.Instance.InitializeScoresForMatch();
        yield return WaitForUI();
        StartCoroutine(StartFirstRound());
    }

    private IEnumerator WaitForUI()
    {
        float timeout = 5f;
        float elapsed = 0f;

        while (SimpleCountdownUI.Instance == null && elapsed < timeout)
        {
            elapsed += Time.deltaTime;
            yield return null;
        }

        yield return new WaitForSeconds(0.5f);
    }

    private void EnsureUIExists()
    {
        if (SimpleCountdownUI.Instance == null)
        {
            SimpleCountdownUI ui = GameObject.FindFirstObjectByType<SimpleCountdownUI>();
        }
    }

    IEnumerator StartFirstRound()
    {
        yield return new WaitForSeconds(1f);
        matchStarted = true;
        StartCoroutine(StartNewRound());
    }

    public void CheckRoundEnd()
    {
        if (!IsServer || !matchStarted || matchEnded) return;
        int playersAlive = 0;
        foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
        {
            if (client.PlayerObject != null && client.PlayerObject.GetComponent<MeshRenderer>().enabled)
                playersAlive++;
        }
        if (playersAlive <= 1)
        {
            StartCoroutine(EndRound());
        }
    }

    IEnumerator EndRound()
    {
        isRoundActive = false;
        yield return new WaitForSeconds(2f);
        if (currentRound.Value < maxRounds)
        {
            currentRound.Value++;
            StartCoroutine(StartNewRound());
        }
        else
        {
            CheckForWinner();
        }
    }

    public void ResetMatchState()
    {
        if (!IsServer) return;

        currentRound.Value = 1;
        matchStarted = false;
        matchEnded = false;
        isRoundActive = false;
        isSuddenDeath = false;

        EnableAllPlayerControllers();

        if (LobbyDataStore.Instance != null)
        {
            LobbyDataStore.Instance.InitializeScoresForMatch();
        }
    }

    private IEnumerator StartNewRound()
    {
        if (matchEnded) yield break;

        isRoundActive = false;
        EnsureUIExists();
        HideEndGameUI();
        DisableAllPlayerControllers();

        yield return new WaitForSeconds(0.5f);

        foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
        {
            ResetPlayerForNewRound(client.ClientId);
        }

        yield return new WaitForSeconds(0.5f);
        TryShowCountdown();

        yield return new WaitForSeconds(6.5f);

        EnableAllPlayerControllers();
        isRoundActive = true;
    }

    private void HideEndGameUI()
    {
        HideEndGameUIClientRpc();
    }

    [ClientRpc]
    private void HideEndGameUIClientRpc()
    {
        if (EndGameUI.Instance != null)
        {
            EndGameUI.Instance.HideEndGameScreen();
        }
    }

    private void TryShowCountdown()
    {
        if (matchEnded) return;

        if (SimpleCountdownUI.Instance != null)
        {
            SimpleCountdownUI.Instance.ShowCountdown(currentRound.Value);
        }
        else
        {
            SimpleCountdownUI ui = GameObject.FindFirstObjectByType<SimpleCountdownUI>();
            if (ui != null)
            {
                ui.ShowCountdown(currentRound.Value);
            }
        }

        StartCountdownClientRpc(currentRound.Value);
    }

    [ClientRpc]
    private void StartCountdownClientRpc(int roundNumber)
    {
        if (matchEnded) return;

        if (SimpleCountdownUI.Instance != null)
        {
            SimpleCountdownUI.Instance.ShowCountdown(roundNumber);
        }
    }

    private void EndMatch(ulong winnerClientId, string winnerName)
    {
        if (!IsServer || matchEnded) return;

        matchEnded = true;
        isRoundActive = false;

        ForceDisableAllPlayersClientRpc();
        StartCoroutine(ShowEndGameAndStartVoting(winnerClientId, winnerName));
    }

    private IEnumerator ShowEndGameAndStartVoting(ulong winnerClientId, string winnerName)
    {
        if (IsServer && VoteManager.Instance == null && voteManagerPrefab != null)
        {
            GameObject voteManagerObj = Instantiate(voteManagerPrefab);
            NetworkObject voteManagerNetObj = voteManagerObj.GetComponent<NetworkObject>();
            voteManagerNetObj.Spawn();

            yield return new WaitForSeconds(0.5f);
        }

        ShowEndGameScreenClientRpc(winnerClientId, winnerName);
    }

    public void ForceResetAllPlayerControllers()
    {
        if (!IsServer) return;

        foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
        {
            NetworkObject playerObj = client.PlayerObject;
            if (playerObj != null)
            {
                PlayerController pc = playerObj.GetComponent<PlayerController>();
                if (pc != null)
                {
                    ForceResetControllerClientRpc(client.ClientId);
                }
            }
        }
    }

    [ClientRpc]
    private void ForceResetControllerClientRpc(ulong clientId)
    {
        if (NetworkManager.Singleton.LocalClientId == clientId)
        {
            var playerControllers = GameObject.FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
            foreach (var pc in playerControllers)
            {
                if (pc.IsOwner)
                {
                    pc.enabled = true;
                    if (pc.TryGetComponent<PlayerInput>(out PlayerInput input))
                    {
                        input.enabled = true;
                    }
                    break;
                }
            }
        }
    }

    [ClientRpc]
    private void ForceDisableAllPlayersClientRpc()
    {
        foreach (var player in GameObject.FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
        {
            if (player.IsOwner)
            {
                player.enabled = false;
            }
        }

        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;

        var gameManager = GameObject.FindFirstObjectByType<GameManager>();
        if (gameManager != null)
        {
            gameManager.enabled = false;
        }
    }

    [ClientRpc]
    private void ShowEndGameScreenClientRpc(ulong winnerClientId, string winnerName)
    {
        StartCoroutine(ShowEndGameDelayed(winnerClientId, winnerName));
    }

    void CheckForWinner()
    {
        var scores = LobbyDataStore.Instance.syncedScores;

        int maxKills = 0;
        foreach (var entry in scores) {
            if (entry.Score > maxKills) maxKills = entry.Score;
        }

        var winners = new List<ulong>();
        foreach (var entry in scores) {
            if (entry.Score == maxKills) winners.Add(entry.ClientId);
        }

        if (winners.Count > 1 && !isSuddenDeath)
        {
            isSuddenDeath = true;
            StartCoroutine(StartNewRound());
        }
        else
        {
            string winnerName = "Player";
            if (winners.Count == 1)
            {
                if (LobbyDataStore.Instance != null)
                {
                    winnerName = $"Player {winners[0]}";
                }
            }
            else if (winners.Count > 1)
            {
                winnerName = "TIE";
                EndMatch(9999, "TIE");
                return;
            }

            EndMatch(winners[0], winnerName);
        }
    }

    private IEnumerator ShowEndGameDelayed(ulong winnerClientId, string winnerName)
    {
        yield return new WaitForSeconds(1f);

        EndGameUI endGameUI = EndGameUI.Instance;

        if (endGameUI == null)
        {
            endGameUI = GameObject.FindFirstObjectByType<EndGameUI>();
        }

        if (endGameUI != null)
        {
            if (!endGameUI.gameObject.activeSelf)
            {
                endGameUI.gameObject.SetActive(true);
            }
            yield return null;
            endGameUI.ShowEndGameScreen(winnerClientId, winnerName);
        }
    }

    private void ResetPlayerForNewRound(ulong clientId)
    {
        if (!IsServer) return;

        NetworkObject playerObj = NetworkManager.Singleton.ConnectedClients[clientId].PlayerObject;
        if (playerObj == null) return;

        GameObject player = playerObj.gameObject;
        Vector3 spawnPos = SpawnManager.Instance.GetNextSpawnPoint();

        PlayerController pc = player.GetComponent<PlayerController>();
        if (pc != null)
        {
            pc.RequestRespawnServerRpc(spawnPos);
        }
        else
        {
            player.transform.position = spawnPos;
        }

        Health health = player.GetComponent<Health>();
        if (health != null)
        {
            health.ResetForNewRound();
        }

        if (player.TryGetComponent<Rigidbody>(out Rigidbody rb))
        {
            rb.isKinematic = false;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
    }

    private void DisableAllPlayerControllers()
    {
        if (!IsServer) return;

        foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
        {
            NetworkObject playerObj = client.PlayerObject;
            if (playerObj != null)
            {
                PlayerController pc = playerObj.GetComponent<PlayerController>();
                if (pc != null)
                {
                    pc.SetEnabledServerRpc(false);
                }
            }
        }
    }

    private void EnableAllPlayerControllers()
    {
        if (!IsServer) return;

        foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
        {
            NetworkObject playerObj = client.PlayerObject;
            if (playerObj != null)
            {
                PlayerController pc = playerObj.GetComponent<PlayerController>();
                if (pc != null)
                {
                    pc.SetEnabledServerRpc(true);
                }
            }
        }
    }
}