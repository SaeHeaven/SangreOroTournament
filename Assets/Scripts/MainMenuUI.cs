using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.SceneManagement;

public class MainMenuUI : MonoBehaviour
{
    [Header("UI References")]
    [SerializeField] private GameObject mainPanel;
    [SerializeField] private GameObject hostPanel;
    [SerializeField] private GameObject joinPanel;
    [SerializeField] private GameObject loadingPanel;

    [Header("Main Panel")]
    [SerializeField] private Button hostButton;
    [SerializeField] private Button joinButton;
    [SerializeField] private Button quitButton;

    [Header("Host Panel")]
    [SerializeField] private Button startHostButton;
    [SerializeField] private Button backFromHostButton;
    [SerializeField] private TMP_InputField playerNameInput;
    [SerializeField] private TMP_Dropdown maxPlayersDropdown;

    [Header("Join Panel")]
    [SerializeField] private Button connectButton;
    [SerializeField] private Button backFromJoinButton;
    [SerializeField] private TMP_InputField ipAddressInput;
    [SerializeField] private TMP_InputField joinPlayerNameInput;

    [Header("Loading & Error Feedback")]
    [SerializeField] private TMP_Text loadingText;
    [SerializeField] private TMP_Text errorText;

    private string playerName = "Player";
    private string ipAddress = "127.0.0.1";

    private void Start()
    {
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;

        ShowPanel(mainPanel, false);
        SetupButtonListeners();
        SetupInputFields();

        if (NetworkManager.Singleton != null)
        {
            NetworkManager.Singleton.OnClientConnectedCallback += OnClientConnected;
            NetworkManager.Singleton.OnClientDisconnectCallback += OnClientDisconnected;
        }

        Debug.Log("Main Menu UI initialized");
    }

    private void OnDestroy()
    {
        if (NetworkManager.Singleton != null)
        {
            NetworkManager.Singleton.OnClientConnectedCallback -= OnClientConnected;
            NetworkManager.Singleton.OnClientDisconnectCallback -= OnClientDisconnected;
        }
    }

    private void SetupButtonListeners()
    {
        // Main Panel
        if (hostButton != null)
            hostButton.onClick.AddListener(OnHostButtonClicked);

        if (joinButton != null)
            joinButton.onClick.AddListener(OnJoinButtonClicked);

        if (quitButton != null)
            quitButton.onClick.AddListener(OnQuitButtonClicked);

        // Host Panel
        if (startHostButton != null)
            startHostButton.onClick.AddListener(OnStartHostClicked);

        if (backFromHostButton != null)
            backFromHostButton.onClick.AddListener(() =>
            {
                PersonaMenuJuice.Instance?.PlayBack();
                ShowPanel(mainPanel);
            });

        // Join Panel
        if (connectButton != null)
            connectButton.onClick.AddListener(OnConnectButtonClicked);

        if (backFromJoinButton != null)
            backFromJoinButton.onClick.AddListener(() =>
            {
                PersonaMenuJuice.Instance?.PlayBack();
                ShowPanel(mainPanel);
            });
    }

    private void SetupInputFields()
    {
        if (playerNameInput != null)
        {
            playerNameInput.text = playerName;
            playerNameInput.onValueChanged.AddListener((value) => playerName = value);
        }

        if (joinPlayerNameInput != null)
        {
            joinPlayerNameInput.text = playerName;
            joinPlayerNameInput.onValueChanged.AddListener((value) => playerName = value);
        }

        if (ipAddressInput != null)
        {
            ipAddressInput.text = ipAddress;
            ipAddressInput.onValueChanged.AddListener((value) => ipAddress = value);
        }

        if (maxPlayersDropdown != null)
        {
            maxPlayersDropdown.ClearOptions();
            maxPlayersDropdown.AddOptions(new System.Collections.Generic.List<string> { "2", "3", "4" });
            maxPlayersDropdown.value = 3;
        }
    }

    private void ShowPanel(GameObject panelToShow, bool useSlashWipe = true)
    {
        if (useSlashWipe && PersonaMenuJuice.Instance != null)
        {
            PersonaMenuJuice.Instance.TriggerSlashTransition(() => ApplyPanelSwitch(panelToShow));
        }
        else
        {
            ApplyPanelSwitch(panelToShow);
        }
    }

    private void ApplyPanelSwitch(GameObject panelToShow)
    {
        if (mainPanel != null) mainPanel.SetActive(false);
        if (hostPanel != null) hostPanel.SetActive(false);
        if (joinPanel != null) joinPanel.SetActive(false);
        if (loadingPanel != null) loadingPanel.SetActive(false);

        if (errorText != null)
        {
            errorText.text = "";
            errorText.gameObject.SetActive(false);
        }

        if (panelToShow != null)
        {
            panelToShow.SetActive(true);
            Debug.Log($"Showing panel: {panelToShow.name}");

            if (MenuCameraDirector.Instance != null)
            {
                if (panelToShow == mainPanel) MenuCameraDirector.Instance.FocusMain();
                else if (panelToShow == hostPanel) MenuCameraDirector.Instance.FocusHost();
                else if (panelToShow == joinPanel) MenuCameraDirector.Instance.FocusJoin();
            }
        }
    }

    private void OnHostButtonClicked()
    {
        PersonaMenuJuice.Instance?.PlayConfirm();
        Debug.Log("Host button clicked");
        ShowPanel(hostPanel);
    }

    private void OnJoinButtonClicked()
    {
        PersonaMenuJuice.Instance?.PlayConfirm();
        Debug.Log("Join button clicked");
        ShowPanel(joinPanel);
    }

    private void OnStartHostClicked()
    {
        PersonaMenuJuice.Instance?.PlayConfirm();
        Debug.Log($"Starting host with max players: {maxPlayersDropdown.value + 2}");

        if (PersonaMenuJuice.Instance != null)
        {
            PersonaMenuJuice.Instance.TriggerSlashTransition(ExecuteStartHost);
        }
        else
        {
            ExecuteStartHost();
        }
    }

    private void ExecuteStartHost()
    {
        ShowLoading("Starting Host...");

        bool success = NetworkManager.Singleton.StartHost();

        if (success)
        {
            Debug.Log("Host started successfully");

            if (LobbyDataStore.Instance != null)
            {
                LobbyDataStore.Instance.EnsureSpawned();
                Debug.Log("LobbyDataStore spawned");
            }

            NetworkManager.Singleton.SceneManager.LoadScene("Lobby", LoadSceneMode.Single);
        }
        else
        {
            Debug.LogError("Failed to start host");
            ShowPanel(hostPanel);
            ShowError("Failed to start host. Please try again.");
        }
    }

    private void OnConnectButtonClicked()
    {
        PersonaMenuJuice.Instance?.PlayConfirm();
        Debug.Log($"Connecting to IP: {ipAddress}");

        var transport = NetworkManager.Singleton.GetComponent<Unity.Netcode.Transports.UTP.UnityTransport>();
        if (transport != null)
        {
            transport.ConnectionData.Address = ipAddress;
            Debug.Log($"Set connection address to: {ipAddress}");
        }

        ShowLoading("Connecting...");

        bool success = NetworkManager.Singleton.StartClient();

        if (!success)
        {
            Debug.LogError("Failed to start client");
            ShowPanel(joinPanel);
            ShowError($"Failed to connect to {ipAddress}. Please check the IP address and try again.");
        }
    }

    private void OnQuitButtonClicked()
    {
        PersonaMenuJuice.Instance?.PlayBack();
        Debug.Log("Quit button clicked");

        #if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
        #else
            Application.Quit();
        #endif
    }

    private void ShowLoading(string message)
    {
        ShowPanel(loadingPanel);
        if (loadingText != null)
            loadingText.text = message;
    }

    private void ShowError(string errorMessage)
    {
        Debug.LogError(errorMessage);
        PersonaMenuJuice.Instance?.PlayError();

        if (errorText != null)
        {
            errorText.gameObject.SetActive(true);
            errorText.text = errorMessage.ToUpper();
        }
    }

    private void OnClientConnected(ulong clientId)
    {
        Debug.Log($"Client connected: {clientId}");

        if (clientId == NetworkManager.Singleton.LocalClientId)
        {
            if (!NetworkManager.Singleton.IsHost)
            {
                Debug.Log("Successfully connected to host!");
            }
        }
    }

    private void OnClientDisconnected(ulong clientId)
    {
        Debug.Log($"Client disconnected: {clientId}");

        if (clientId == NetworkManager.Singleton.LocalClientId && !NetworkManager.Singleton.IsHost)
        {
            Debug.LogWarning("Disconnected from host");
            NetworkManager.Singleton.Shutdown();
            ShowPanel(mainPanel);
            ShowError("Disconnected from host. Please try again.");
        }
    }
}