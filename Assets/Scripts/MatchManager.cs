using System.Collections;
using Unity.Netcode;
using UnityEngine;

public class MatchManager : NetworkBehaviour
{
    public static MatchManager Instance;

    public enum MatchState
    {
        Waiting,
        Countdown,
        Fighting,
        RoundEnd,
        MatchFinished
    }

    [Header("Match Settings")]
    public float roundCountdownDuration = 3f;
    public int totalRoundsToWin = 2;

    [Header("Network State")]
    public NetworkVariable<MatchState> currentMatchState = new NetworkVariable<MatchState>(MatchState.Waiting);
    public NetworkVariable<float> stateTimer = new NetworkVariable<float>(0f);
    public NetworkVariable<int> currentRound = new NetworkVariable<int>(1);

    private void Awake()
    {
        Instance = this;
    }

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            StartCoroutine(StartMatchSequence());
        }
    }

    private IEnumerator StartMatchSequence()
    {
        yield return new WaitForSeconds(1f);
        StartNewRound();
    }

    public void StartNewRound()
    {
        if (!IsServer) return;

        ResetAllPlayers();

        currentMatchState.Value = MatchState.Countdown;
        stateTimer.Value = roundCountdownDuration;

        StartCoroutine(CountdownRoutine());
    }

    private IEnumerator CountdownRoutine()
    {
        while (stateTimer.Value > 0f)
        {
            yield return new WaitForSeconds(1f);
            stateTimer.Value -= 1f;
        }

        currentMatchState.Value = MatchState.Fighting;
    }

    public void CheckRoundEnd()
    {
        if (!IsServer || currentMatchState.Value != MatchState.Fighting) return;

        int alivePlayers = 0;
        Health[] allHealths = GameObject.FindObjectsByType<Health>(FindObjectsSortMode.None);

        foreach (var hp in allHealths)
        {
            if (!hp.isDead.Value)
            {
                alivePlayers++;
            }
        }

        if (alivePlayers <= 1)
        {
            currentMatchState.Value = MatchState.RoundEnd;
            StartCoroutine(RoundEndSequence());
        }
    }

    private IEnumerator RoundEndSequence()
    {
        yield return new WaitForSeconds(2.5f);

        if (CheckMatchOverCondition())
        {
            currentMatchState.Value = MatchState.MatchFinished;
            TriggerEndGameVotingClientRpc();
        }
        else
        {
            currentRound.Value += 1;
            StartNewRound();
        }
    }

    private bool CheckMatchOverCondition()
    {
        return currentRound.Value >= totalRoundsToWin;
    }

    private void ResetAllPlayers()
    {
        Health[] allHealths = GameObject.FindObjectsByType<Health>(FindObjectsSortMode.None);
        foreach (var hp in allHealths)
        {
            hp.ResetForNewRound();

            Vector3 spawnPos = SpawnManager.Instance != null ? SpawnManager.Instance.GetNextSpawnPoint() : Vector3.zero;
            if (hp.TryGetComponent<Rigidbody>(out Rigidbody rb))
            {
                rb.position = spawnPos;
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            else
            {
                hp.transform.position = spawnPos;
            }
        }
    }

    [ClientRpc]
    private void TriggerEndGameVotingClientRpc()
    {
        MonoBehaviour endGameUI = GameObject.FindFirstObjectByType<EndGameUI>() as MonoBehaviour;
        if (endGameUI != null)
        {
            endGameUI.gameObject.SetActive(true);
        }
    }
}