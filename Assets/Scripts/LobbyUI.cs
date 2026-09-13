using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

public class LobbyUI : MonoBehaviour
{
    [Header("UI Buttons")]
    [SerializeField] private Button normalClassButton;
    [SerializeField] private Button heavyClassButton;
    [SerializeField] private Button startGameButton;

    private void Start()
    {
        if (normalClassButton != null)
            normalClassButton.onClick.AddListener(SelectNormalClass);

        if (heavyClassButton != null)
            heavyClassButton.onClick.AddListener(SelectHeavyClass);

        if (startGameButton != null)
            startGameButton.onClick.AddListener(StartGame);
    }

    public void SelectNormalClass()
    {
        LobbyPlayer localPlayer = GetLocalLobbyPlayer();
        if (localPlayer != null)
        {
            localPlayer.RequestClassChangeServerRpc(0);
            Debug.Log("[LobbyUI] Selected Normal Class (0)");
        }
        else
        {
            Debug.LogWarning("[LobbyUI] Could not find local LobbyPlayer!");
        }
    }

    public void SelectHeavyClass()
    {
        LobbyPlayer localPlayer = GetLocalLobbyPlayer();
        if (localPlayer != null)
        {
            localPlayer.RequestClassChangeServerRpc(1);
            Debug.Log("[LobbyUI] Selected Heavy Class (1)");
        }
        else
        {
            Debug.LogWarning("[LobbyUI] Could not find local LobbyPlayer!");
        }
    }

    public void StartGame()
    {
        LobbyPlayer localPlayer = GetLocalLobbyPlayer();
        if (localPlayer != null)
        {
            localPlayer.RequestStartGameServerRpc();
            Debug.Log("[LobbyUI] Requested Start Game");
        }
        else if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
        {
            NetworkManager.Singleton.SceneManager.LoadScene("BattleScene", UnityEngine.SceneManagement.LoadSceneMode.Single);
        }
        else
        {
            Debug.LogWarning("[LobbyUI] Could not find local LobbyPlayer to start game!");
        }
    }

    private LobbyPlayer GetLocalLobbyPlayer()
    {
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClient != null)
        {
            var playerObj = NetworkManager.Singleton.LocalClient.PlayerObject;
            if (playerObj != null && playerObj.TryGetComponent<LobbyPlayer>(out var lp))
            {
                return lp;
            }
        }

        var players = GameObject.FindObjectsByType<LobbyPlayer>(FindObjectsSortMode.None);
        foreach (var p in players)
        {
            if (p.IsOwner) return p;
        }

        if (players.Length > 0) return players[0];

        return null;
    }
}