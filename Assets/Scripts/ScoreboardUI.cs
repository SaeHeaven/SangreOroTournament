using UnityEngine;
using TMPro;
using Unity.Netcode;

public class ScoreboardUI : MonoBehaviour
{
    public TextMeshProUGUI scoreTextDisplay;
    
    private float lastUpdateTime;
    private const float UPDATE_INTERVAL = 2f; // Update every 2 seconds (less frequent)
    private bool isSubscribed = false;

    void Start()
    {
        lastUpdateTime = Time.time;
        SubscribeToScoreChanges();
    }

    void Update()
    {
        if (!isSubscribed)
        {
            SubscribeToScoreChanges();
        }
        
        // Update less frequently for performance
        if (Time.time - lastUpdateTime < UPDATE_INTERVAL) return;
        lastUpdateTime = Time.time;
        
        UpdateScoreboard();
    }
    
    private void SubscribeToScoreChanges()
    {
        if (LobbyDataStore.Instance == null) return;
        if (isSubscribed) return;
        
        LobbyDataStore.Instance.syncedScores.OnListChanged += OnScoresChanged;
        isSubscribed = true;
    }
    
    private void UnsubscribeFromScoreChanges()
    {
        if (LobbyDataStore.Instance == null) return;
        if (!isSubscribed) return;
        
        LobbyDataStore.Instance.syncedScores.OnListChanged -= OnScoresChanged;
        isSubscribed = false;
    }
    
    private void OnScoresChanged(NetworkListEvent<LobbyDataStore.PlayerScoreEntry> changeEvent)
    {
        // Update immediately when scores change
        UpdateScoreboard();
    }
    
    private void OnDestroy()
    {
        UnsubscribeFromScoreChanges();
    }

    private void UpdateScoreboard()
    {
        if (LobbyDataStore.Instance == null || !LobbyDataStore.Instance.IsSpawned)
        {
            SetDisplayText("Waiting for Game Data...");
            return;
        }

        if (LobbyDataStore.Instance.syncedScores == null || LobbyDataStore.Instance.syncedScores.Count == 0)
        {
            SetDisplayText("No Players Joined Yet");
            return;
        }

        // Build the scoreboard
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        sb.AppendLine("<b><size=+4>SCOREBOARD</size></b>");
        sb.AppendLine("");
        
        foreach (var entry in LobbyDataStore.Instance.syncedScores)
        {
            string playerName;
            string classInfo = "";
            
            int playerClass = LobbyDataStore.Instance.GetPlayerClass(entry.ClientId);
            string className = GetClassName(playerClass);
            
            if (entry.ClientId == 99)
            {
                playerName = "Dummy Bot";
                classInfo = $" ({className})";
            }
            else if (NetworkManager.Singleton != null && entry.ClientId == NetworkManager.Singleton.LocalClientId)
            {
                playerName = "YOU";
                classInfo = $" ({className})";
            }
            else
            {
                playerName = $"Player {entry.ClientId}";
                classInfo = $" ({className})";
            }
            
            sb.AppendLine($"<b>{playerName}{classInfo}:</b> {entry.Score} Kills");
        }
        
        SetDisplayText(sb.ToString());
    }
    
    private void SetDisplayText(string text)
    {
        if (scoreTextDisplay != null)
        {
            scoreTextDisplay.text = text;
        }
    }
    
    private string GetClassName(int classId)
    {
        return classId switch
        {
            0 => "Warrior",
            1 => "Mage",
            2 => "Archer",
            3 => "Healer",
            _ => $"Class {classId}"
        };
    }
    
    public void ForceUpdateScoreboard()
    {
        UpdateScoreboard();
    }
}