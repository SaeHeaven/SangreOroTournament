using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;  
public class GameManager : MonoBehaviour
{
    private bool isGameStarted = false;
    public static bool IsUIOpen { get; private set; } = false; // Track UI state
    
   // MODIFY GameManager.cs - Check for this line:
public static void SetUIOpen(bool uiOpen)
{
    IsUIOpen = uiOpen;
    
    if (uiOpen)
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }
    // ADD THIS:
    else
    {
        // When UI closes, lock cursor for gameplay
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }
}
    
    void Start()
    {
        // Only run in BattleScene
        string currentScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        if (currentScene != "BattleScene")
        {
            Debug.Log($"GameManager disabled in {currentScene} scene");
            this.enabled = false;
            return;
        }
        
        NetworkManager.Singleton.OnClientConnectedCallback += OnPlayerJoined;
        
        if (NetworkManager.Singleton.IsClient || NetworkManager.Singleton.IsServer)
        {
            LockCursor();
            isGameStarted = true;
        }
    }

    private void OnPlayerJoined(ulong clientId)
    {
        if (NetworkManager.Singleton.LocalClientId == clientId)
        {
            LockCursor();
            isGameStarted = true;
        }
    }

// Also check if GameManager is being disabled/enabled properly
void Update()
{
    if (!isGameStarted || IsUIOpen) return;

    if (Mouse.current.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked)
    {
        LockCursor();
    }

    if (Keyboard.current.escapeKey.wasPressedThisFrame)
    {
        UnlockCursor();
    }
}

    void LockCursor()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void UnlockCursor()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    void OnDestroy()
    {
        if (NetworkManager.Singleton != null)
            NetworkManager.Singleton.OnClientConnectedCallback -= OnPlayerJoined;
    }
}