using Unity.Netcode;
using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;

public class VoteManager : NetworkBehaviour
{
    public static VoteManager Instance;

    private Dictionary<ulong, int> playerVotes = new Dictionary<ulong, int>();
    private NetworkVariable<int> playAgainVotes = new NetworkVariable<int>(0);
    private NetworkVariable<int> lobbyVotes = new NetworkVariable<int>(0);
    private NetworkVariable<int> totalPlayers = new NetworkVariable<int>(0);
    private NetworkVariable<bool> votingActive = new NetworkVariable<bool>(false);

    public const int VOTE_NOT_VOTED = -1;
    public const int VOTE_PLAY_AGAIN = 0;
    public const int VOTE_BACK_TO_LOBBY = 1;

    private float votingTimeRemaining = 30f;
    private bool voteEnded = false;

    public delegate void VoteUpdateDelegate();
    public static event VoteUpdateDelegate OnVotesUpdated;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else
        {
            Destroy(gameObject);
        }
    }

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();

        if (Instance == null)
        {
            Instance = this;
        }

        if (IsServer)
        {
            SetInstanceClientRpc();
            InitializeVoting();
            StartCoroutine(VotingTimer());
        }

        playAgainVotes.OnValueChanged += OnVotesChanged;
        lobbyVotes.OnValueChanged += OnVotesChanged;
        totalPlayers.OnValueChanged += OnTotalPlayersChanged;
    }

    [ClientRpc]
    private void SetInstanceClientRpc()
    {
        if (Instance == null)
        {
            Instance = this;
        }
    }

    private void OnTotalPlayersChanged(int oldValue, int newValue)
    {
        OnVotesUpdated?.Invoke();
    }

    private void OnVotesChanged(int oldValue, int newValue)
    {
        OnVotesUpdated?.Invoke();
    }

    private void InitializeVoting()
    {
        playerVotes.Clear();

        var connectedClients = NetworkManager.Singleton.ConnectedClientsList;
        totalPlayers.Value = connectedClients.Count;

        foreach (var client in connectedClients)
        {
            playerVotes[client.ClientId] = VOTE_NOT_VOTED;
        }

        playAgainVotes.Value = 0;
        lobbyVotes.Value = 0;
        votingActive.Value = true;
        voteEnded = false;
        votingTimeRemaining = 30f;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void SubmitVoteServerRpc(int voteType, RpcParams rpcParams = default)
    {
        if (!votingActive.Value || voteEnded) return;

        ulong clientId = rpcParams.Receive.SenderClientId;

        if (playerVotes.ContainsKey(clientId))
        {
            int previousVote = playerVotes[clientId];

            if (previousVote == VOTE_PLAY_AGAIN)
                playAgainVotes.Value--;
            else if (previousVote == VOTE_BACK_TO_LOBBY)
                lobbyVotes.Value--;

            playerVotes[clientId] = voteType;

            if (voteType == VOTE_PLAY_AGAIN)
                playAgainVotes.Value++;
            else if (voteType == VOTE_BACK_TO_LOBBY)
                lobbyVotes.Value++;

            CheckVotingComplete();
        }
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void PlayerLeavingServerRpc(ulong clientId, RpcParams rpcParams = default)
    {
        if (!votingActive.Value || voteEnded) return;

        if (playerVotes.ContainsKey(clientId))
        {
            int vote = playerVotes[clientId];
            if (vote == VOTE_PLAY_AGAIN)
                playAgainVotes.Value--;
            else if (vote == VOTE_BACK_TO_LOBBY)
                lobbyVotes.Value--;

            playerVotes.Remove(clientId);
            totalPlayers.Value = playerVotes.Count;

            if (totalPlayers.Value <= 1)
            {
                EndVotingEarly();
            }
            else
            {
                CheckVotingComplete();
            }
        }
    }

    private void CheckVotingComplete()
    {
        int totalVotes = playAgainVotes.Value + lobbyVotes.Value;

        if (totalVotes >= totalPlayers.Value)
        {
            EndVoting();
        }
        else if (totalPlayers.Value > 0)
        {
            float majorityThreshold = totalPlayers.Value / 2f;

            if (playAgainVotes.Value > majorityThreshold || lobbyVotes.Value > majorityThreshold)
            {
                EndVoting();
            }
        }
    }

    private void EndVoting()
    {
        if (voteEnded) return;

        voteEnded = true;
        votingActive.Value = false;

        int winner = playAgainVotes.Value > lobbyVotes.Value ? VOTE_PLAY_AGAIN : VOTE_BACK_TO_LOBBY;
        if (playAgainVotes.Value == lobbyVotes.Value) winner = VOTE_PLAY_AGAIN;

        AnnounceResultClientRpc(winner);
        StartCoroutine(TransitionAfterDelay(winner, 3f));
    }

    private void EndVotingEarly()
    {
        if (voteEnded) return;

        voteEnded = true;
        votingActive.Value = false;

        if (totalPlayers.Value <= 1)
        {
            AnnounceResultClientRpc(VOTE_BACK_TO_LOBBY);
            StartCoroutine(TransitionAfterDelay(VOTE_BACK_TO_LOBBY, 2f));
        }
    }

    [ClientRpc]
    private void AnnounceResultClientRpc(int winningVote)
    {
        if (EndGameUI.Instance != null)
        {
            EndGameUI.Instance.ShowVotingResult(winningVote);
        }
    }

    private IEnumerator TransitionAfterDelay(int winningVote, float delay)
    {
        yield return new WaitForSeconds(delay);

        votingActive.Value = false;

        if (winningVote == VOTE_PLAY_AGAIN)
        {
            if (IsServer)
            {
                HideAndCleanUIClientRpc();
                yield return new WaitForSeconds(0.5f);
                DespawnAllPlayerObjectsClientRpc();
                yield return new WaitForSeconds(0.5f);

                NetworkManager.Singleton.SceneManager.LoadScene("BattleScene", LoadSceneMode.Single);
            }
        }
        else
        {
            if (IsServer)
            {
                HideAndCleanUIClientRpc();
                yield return new WaitForSeconds(0.5f);
                NetworkManager.Singleton.SceneManager.LoadScene("Lobby", LoadSceneMode.Single);
            }
        }
    }

    [ClientRpc]
    private void HideAndCleanUIClientRpc()
    {
        if (EndGameUI.Instance != null)
        {
            EndGameUI.Instance.HideEndGameScreen();
        }

        if (SimpleCountdownUI.Instance != null && SimpleCountdownUI.Instance.countdownPanel != null)
        {
            SimpleCountdownUI.Instance.countdownPanel.SetActive(false);
        }

        if (SimpleCountdownUI.Instance != null)
        {
            if (SimpleCountdownUI.Instance.countdownText != null)
                SimpleCountdownUI.Instance.countdownText.text = "";
            if (SimpleCountdownUI.Instance.roundNumberText != null)
                SimpleCountdownUI.Instance.roundNumberText.text = "";
        }
    }

    [ClientRpc]
    private void DespawnAllPlayerObjectsClientRpc()
    {
        List<GameObject> objectsToDestroy = new List<GameObject>();

        PlayerController[] players = GameObject.FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        foreach (PlayerController player in players)
        {
            if (player != null && player.gameObject != null)
            {
                if (player.gameObject.name.Contains("Player") ||
                    player.gameObject.name.Contains("Character") ||
                    player.GetComponent<NetworkObject>() != null)
                {
                    objectsToDestroy.Add(player.gameObject);
                }
            }
        }

        foreach (GameObject obj in objectsToDestroy)
        {
            if (obj != null)
            {
                Destroy(obj);
            }
        }
    }

    [ClientRpc]
    private void ResetPlayerControllersClientRpc()
    {
        foreach (var player in GameObject.FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
        {
            if (player.IsOwner)
            {
                player.enabled = true;
                if (player.TryGetComponent<PlayerInput>(out PlayerInput input))
                {
                    input.enabled = true;
                }
            }
        }

        Cursor.visible = false;
        Cursor.lockState = CursorLockMode.Locked;
    }

    private IEnumerator VotingTimer()
    {
        while (votingTimeRemaining > 0 && !voteEnded)
        {
            yield return new WaitForSeconds(1f);
            votingTimeRemaining -= 1f;

            UpdateTimerClientRpc(votingTimeRemaining);

            if (votingTimeRemaining <= 0 && !voteEnded)
            {
                EndVoting();
            }
        }
    }

    [ClientRpc]
    private void UpdateTimerClientRpc(float timeRemaining)
    {
        votingTimeRemaining = timeRemaining;

        if (EndGameUI.Instance != null)
        {
            EndGameUI.Instance.UpdateVoteTimer(timeRemaining);
        }
    }

    public int GetPlayAgainVotes() => playAgainVotes.Value;
    public int GetLobbyVotes() => lobbyVotes.Value;
    public int GetTotalPlayers() => totalPlayers.Value;
    public float GetTimeRemaining() => votingTimeRemaining;
    public bool IsVotingActive() => votingActive.Value;

    public override void OnNetworkDespawn()
    {
        playAgainVotes.OnValueChanged -= OnVotesChanged;
        lobbyVotes.OnValueChanged -= OnVotesChanged;
        totalPlayers.OnValueChanged -= OnTotalPlayersChanged;

        if (Instance == this)
        {
            Instance = null;
        }

        base.OnNetworkDespawn();
    }
}