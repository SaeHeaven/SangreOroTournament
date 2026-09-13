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
    
    [Header("Loading Panel")]
    [SerializeField] private TMP_Text loadingText;
    
    private string playerName = "Player";
    private string ipAddress = "127.0.0.1";
    
    private void Start()
    {
        // Ensure cursor is visible and unlocked
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        
        // Hide all panels except main
        ShowPanel(mainPanel);
        
        // Setup button listeners
        SetupButtonListeners();
        
        // Setup input field defaults
        SetupInputFields();
        
        // Subscribe to network events
        NetworkManager.Singleton.OnClientConnectedCallback += OnClientConnected;
        NetworkManager.Singleton.OnClientDisconnectCallback += OnClientDisconnected;
        
        Debug.Log("Main Menu UI initialized");
    }
    
    private void OnDestroy()
    {
        // Unsubscribe from network events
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
            backFromHostButton.onClick.AddListener(() => ShowPanel(mainPanel));
        
        // Join Panel
        if (connectButton != null)
            connectButton.onClick.AddListener(OnConnectButtonClicked);
        
        if (backFromJoinButton != null)
            backFromJoinButton.onClick.AddListener(() => ShowPanel(mainPanel));
    }
    
    private void SetupInputFields()
    {
        // Player name input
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
        
        // IP Address input
        if (ipAddressInput != null)
        {
            ipAddressInput.text = ipAddress;
            ipAddressInput.onValueChanged.AddListener((value) => ipAddress = value);
        }
        
        // Max players dropdown
        if (maxPlayersDropdown != null)
        {
            maxPlayersDropdown.ClearOptions();
            maxPlayersDropdown.AddOptions(new System.Collections.Generic.List<string> { "2", "3", "4"});
            maxPlayersDropdown.value = 3; // Default to 4 players (0-indexed: 3 = 4)
        }
    }
    
    private void ShowPanel(GameObject panelToShow)
    {
        // Hide all panels
        if (mainPanel != null) mainPanel.SetActive(false);
        if (hostPanel != null) hostPanel.SetActive(false);
        if (joinPanel != null) joinPanel.SetActive(false);
        if (loadingPanel != null) loadingPanel.SetActive(false);
        
        // Show the requested panel
        if (panelToShow != null)
        {
            panelToShow.SetActive(true);
            Debug.Log($"Showing panel: {panelToShow.name}");
        }
    }
    
    private void OnHostButtonClicked()
    {
        Debug.Log("Host button clicked");
        ShowPanel(hostPanel);
    }
    
    private void OnJoinButtonClicked()
    {
        Debug.Log("Join button clicked");
        ShowPanel(joinPanel);
    }
    
    private void OnStartHostClicked()
    {
        Debug.Log($"Starting host with max players: {maxPlayersDropdown.value + 2}");
        
        // Set max players if needed (you'll need to handle this in your NetworkManager)
        // NetworkManager.Singleton.GetComponent<Unity.Netcode.Transports.UTP.UnityTransport>().MaxConnections = maxPlayersDropdown.value + 2;
        
        ShowLoading("Starting Host...");
        
        // Start the host
        bool success = NetworkManager.Singleton.StartHost();
        
        if (success)
        {
            Debug.Log("Host started successfully");
            
            // Ensure LobbyDataStore is spawned
            if (LobbyDataStore.Instance != null)
            {
                LobbyDataStore.Instance.EnsureSpawned();
                Debug.Log("LobbyDataStore spawned");
            }
            
            // Load the Lobby scene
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
        Debug.Log($"Connecting to IP: {ipAddress}");
        
        // Set the IP address for connection
        var transport = NetworkManager.Singleton.GetComponent<Unity.Netcode.Transports.UTP.UnityTransport>();
        if (transport != null)
        {
            transport.ConnectionData.Address = ipAddress;
            Debug.Log($"Set connection address to: {ipAddress}");
        }
        
        ShowLoading("Connecting...");
        
        // Start the client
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
        // You could add an error panel or use a toast message
        Debug.LogError(errorMessage);
        // For now, just log to console - you could add UI feedback here
    }
    
    private void OnClientConnected(ulong clientId)
    {
        Debug.Log($"Client connected: {clientId}");
        
        if (clientId == NetworkManager.Singleton.LocalClientId)
        {
            // This is us
            if (NetworkManager.Singleton.IsHost)
            {
                // Host is already handled in OnStartHostClicked
            }
            else
            {
                // Client successfully connected
                Debug.Log("Successfully connected to host!");
                // Scene loading will happen automatically via NetworkSceneManager
            }
        }
    }
    
    private void OnClientDisconnected(ulong clientId)
    {
        Debug.Log($"Client disconnected: {clientId}");
        
        if (clientId == NetworkManager.Singleton.LocalClientId && !NetworkManager.Singleton.IsHost)
        {
            // We got disconnected
            Debug.LogWarning("Disconnected from host");
            
            // Go back to main menu
            NetworkManager.Singleton.Shutdown();
            ShowPanel(mainPanel);
            
            ShowError("Disconnected from host. Please try again.");
        }
    }
}