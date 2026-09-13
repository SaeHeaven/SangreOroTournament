using UnityEngine;
using TMPro;
using UnityEngine.UI;
using System.Collections;
using Unity.Netcode;
using UnityEngine.SceneManagement;

public class EndGameUI : MonoBehaviour
{
    public static EndGameUI Instance;

    public GameObject endGamePanel;
    public TextMeshProUGUI winnerText;

    public GameObject votingUI;
    public TextMeshProUGUI voteStatusText;
    public TextMeshProUGUI timerText;
    public Button playAgainButton;
    public Button lobbyButton;
    public Button mainMenuButton;

    public GameObject resultUI;
    public TextMeshProUGUI resultText;
    public TextMeshProUGUI countdownText;

    private bool hasVoted = false;
    private int currentVote = -1;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            ResetUIReferences();
            if (endGamePanel != null)
                endGamePanel.SetActive(false);
        }
        else if (Instance != this)
        {
            Destroy(gameObject);
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Start()
    {
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }

        if (playAgainButton != null)
        {
            playAgainButton.onClick.RemoveAllListeners();
            playAgainButton.onClick.AddListener(() => OnVoteButtonClicked(VoteManager.VOTE_PLAY_AGAIN));
        }

        if (lobbyButton != null)
        {
            lobbyButton.onClick.RemoveAllListeners();
            lobbyButton.onClick.AddListener(() => OnVoteButtonClicked(VoteManager.VOTE_BACK_TO_LOBBY));
        }

        if (mainMenuButton != null)
        {
            mainMenuButton.onClick.RemoveAllListeners();
            mainMenuButton.onClick.AddListener(OnMainMenuClicked);
        }

        if (VoteManager.Instance != null)
        {
            VoteManager.OnVotesUpdated += UpdateVoteDisplay;
        }
    }

    private void OnEnable()
    {
        ResetUIReferences();
        HideEndGameScreen();
    }

    public void ResetUIReferences()
    {
        if (endGamePanel == null)
        {
            Transform panelTransform = transform.Find("EndGamePanel");
            if (panelTransform != null)
            {
                endGamePanel = panelTransform.gameObject;
            }
            else
            {
                GameObject foundPanel = GameObject.Find("EndGamePanel");
                if (foundPanel != null)
                {
                    endGamePanel = foundPanel;
                }
            }
        }

        if (playAgainButton == null || lobbyButton == null || mainMenuButton == null)
        {
            FindButtonReferences();
        }
    }

    private void FindButtonReferences()
    {
        Button[] buttons = GetComponentsInChildren<Button>();
        foreach (Button button in buttons)
        {
            if (button.name.Contains("PlayAgain") && playAgainButton == null)
                playAgainButton = button;
            else if (button.name.Contains("Lobby") && lobbyButton == null)
                lobbyButton = button;
            else if (button.name.Contains("MainMenu") && mainMenuButton == null)
                mainMenuButton = button;
        }
    }

    public void ResetForNewScene()
    {
        hasVoted = false;
        currentVote = -1;
        ResetButtonColors();
        HideEndGameScreen();

        if (winnerText != null) winnerText.text = "";
        if (voteStatusText != null) voteStatusText.text = "";
        if (timerText != null) timerText.text = "";
        if (resultText != null) resultText.text = "";
        if (countdownText != null) countdownText.text = "";

        if (VoteManager.Instance != null)
        {
            VoteManager.OnVotesUpdated -= UpdateVoteDisplay;
            VoteManager.OnVotesUpdated += UpdateVoteDisplay;
        }
    }

    public void ShowEndGameScreen(ulong winnerClientId, string winnerName)
    {
        StopAllCoroutines();

        var gameManager = GameObject.FindFirstObjectByType<GameManager>();
        if (gameManager != null)
        {
            gameManager.enabled = false;
            GameManager.SetUIOpen(true);
        }

        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;

        SwitchToUIMode();

        if (winnerText != null)
        {
            if (winnerClientId == 9999)
                winnerText.text = "TIE GAME!";
            else
                winnerText.text = $"{winnerName.ToUpper()} WON!";
        }

        if (endGamePanel != null && !endGamePanel.activeSelf)
        {
            endGamePanel.SetActive(true);

            if (votingUI != null)
            {
                votingUI.SetActive(true);
                hasVoted = false;
                currentVote = -1;
                UpdateVoteButtons();
                StartCoroutine(WaitForVoteManager());
            }
        }
    }

    public static EndGameUI GetInstance()
    {
        if (Instance != null) return Instance;

        EndGameUI foundUI = GameObject.FindFirstObjectByType<EndGameUI>();
        if (foundUI != null)
        {
            Instance = foundUI;
        }

        return Instance;
    }

    private IEnumerator WaitForVoteManager()
    {
        float timeout = 10f;
        float elapsed = 0f;

        EndGameUI uiInstance = GetInstance();

        while ((VoteManager.Instance == null || uiInstance == null) && elapsed < timeout)
        {
            elapsed += Time.deltaTime;
            if (voteStatusText != null)
                voteStatusText.text = $"Waiting for systems... ({Mathf.CeilToInt(timeout - elapsed)}s)";
            yield return null;
        }

        if (VoteManager.Instance != null && uiInstance != null)
        {
            VoteManager.OnVotesUpdated += UpdateVoteDisplay;
            UpdateVoteDisplay();
        }
    }

    private void OnVoteButtonClicked(int voteType)
    {
        if (hasVoted) return;

        if (VoteManager.Instance == null) return;

        VoteManager.Instance.SubmitVoteServerRpc(voteType);
        hasVoted = true;
        currentVote = voteType;

        UpdateVoteButtons();
    }

    private void UpdateVoteButtons()
    {
        if (playAgainButton != null)
        {
            if (hasVoted && currentVote == VoteManager.VOTE_PLAY_AGAIN)
            {
                var colors = playAgainButton.colors;
                colors.normalColor = Color.green;
                playAgainButton.colors = colors;
                playAgainButton.interactable = false;
            }
            else
            {
                playAgainButton.interactable = !hasVoted;
            }
        }

        if (lobbyButton != null)
        {
            if (hasVoted && currentVote == VoteManager.VOTE_BACK_TO_LOBBY)
            {
                var colors = lobbyButton.colors;
                colors.normalColor = Color.green;
                lobbyButton.colors = colors;
                lobbyButton.interactable = false;
            }
            else
            {
                lobbyButton.interactable = !hasVoted;
            }
        }
    }

    private void UpdateVoteDisplay()
    {
        if (VoteManager.Instance == null)
        {
            if (voteStatusText != null)
                voteStatusText.text = "Waiting for voting system...";
            return;
        }

        int playAgainVotes = VoteManager.Instance.GetPlayAgainVotes();
        int lobbyVotes = VoteManager.Instance.GetLobbyVotes();
        int totalPlayers = VoteManager.Instance.GetTotalPlayers();

        if (voteStatusText != null)
        {
            voteStatusText.text = $"Votes: Play Again ({playAgainVotes}) | Lobby ({lobbyVotes})\n" +
                                 $"Players Voted: {playAgainVotes + lobbyVotes}/{totalPlayers}";
        }

        UpdateVoteTimer(VoteManager.Instance.GetTimeRemaining());
    }

    public void UpdateVoteTimer(float timeRemaining)
    {
        if (timerText != null)
        {
            timerText.text = $"Time: {Mathf.CeilToInt(timeRemaining)}s";
        }
    }

    public void ShowVotingResult(int winningVote)
    {
        if (votingUI != null)
            votingUI.SetActive(false);

        if (resultUI != null)
        {
            resultUI.SetActive(true);

            string result = winningVote == VoteManager.VOTE_PLAY_AGAIN ?
                "PLAYING AGAIN!" : "RETURNING TO LOBBY!";

            if (resultText != null)
                resultText.text = result;

            StartCoroutine(ShowResultCountdown());
        }
    }

    private IEnumerator ShowResultCountdown()
    {
        for (int i = 3; i > 0; i--)
        {
            if (countdownText != null)
                countdownText.text = $"Starting in {i}...";
            yield return new WaitForSeconds(1f);
        }

        if (countdownText != null)
            countdownText.text = "Starting now!";
    }

    private void OnMainMenuClicked()
    {
        if (VoteManager.Instance != null && NetworkManager.Singleton != null)
        {
            VoteManager.Instance.PlayerLeavingServerRpc(NetworkManager.Singleton.LocalClientId);
        }

        SetButtonsInteractable(false);
        StartCoroutine(ReturnToMainMenuCoroutine());
    }

    private void SwitchToUIMode()
    {
        var playerControllers = GameObject.FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        foreach (var pc in playerControllers)
        {
            pc.enabled = false;
        }
    }

    private IEnumerator ReturnToMainMenuCoroutine()
    {
        NetworkManager networkManager = NetworkManager.Singleton;

        if (networkManager != null && networkManager.IsListening)
        {
            networkManager.Shutdown();
            yield return new WaitForSeconds(0.5f);
        }

        SceneManager.LoadScene("MainMenu");
    }

    private void SetButtonsInteractable(bool interactable)
    {
        if (playAgainButton != null)
            playAgainButton.interactable = interactable;
        if (lobbyButton != null)
            lobbyButton.interactable = interactable;
        if (mainMenuButton != null)
            mainMenuButton.interactable = interactable;
    }

    public void HideEndGameScreen()
    {
        if (endGamePanel != null && endGamePanel.activeSelf)
        {
            endGamePanel.SetActive(false);
        }

        var gameManager = GameObject.FindFirstObjectByType<GameManager>();
        if (gameManager != null)
        {
            gameManager.enabled = true;
            GameManager.SetUIOpen(false);
        }
        if (votingUI != null && votingUI.activeSelf)
            votingUI.SetActive(false);

        if (resultUI != null && resultUI.activeSelf)
            resultUI.SetActive(false);

        if (winnerText != null) winnerText.text = "";
        if (voteStatusText != null) voteStatusText.text = "";
        if (timerText != null) timerText.text = "";
        if (resultText != null) resultText.text = "";
        if (countdownText != null) countdownText.text = "";

        hasVoted = false;
        currentVote = -1;

        ResetButtonColors();
    }

    private void ResetButtonColors()
    {
        if (playAgainButton != null)
        {
            var colors = playAgainButton.colors;
            colors.normalColor = Color.white;
            playAgainButton.colors = colors;
            playAgainButton.interactable = true;
        }

        if (lobbyButton != null)
        {
            var colors = lobbyButton.colors;
            colors.normalColor = Color.white;
            lobbyButton.colors = colors;
            lobbyButton.interactable = true;
        }
    }
}