using UnityEngine;
using TMPro;
using System.Collections;

public class SimpleCountdownUI : MonoBehaviour
{
    public static SimpleCountdownUI Instance;
    
    public GameObject countdownPanel;
    public TextMeshProUGUI countdownText;
    public TextMeshProUGUI roundNumberText;
    
// MODIFY the Awake method:
private void Awake()
{
    Debug.Log($"SimpleCountdownUI Awake on {gameObject.name} in scene {gameObject.scene.name}");
    
    if (Instance == null)
    {
        Instance = this;
        Debug.Log("SimpleCountdownUI: Instance created");
        
        // Initialize references immediately
        InitializeReferences();
        
        // CRITICAL: Hide the panel immediately when the scene starts
        if (countdownPanel != null)
        {
            countdownPanel.SetActive(false);
        }
    }
    else if (Instance != this)
    {
        Debug.LogWarning($"SimpleCountdownUI: Duplicate instance on {gameObject.name}, destroying");
        Destroy(gameObject);
        return;
    }
}

// MODIFY InitializeReferences to be more thorough:
public void InitializeReferences()
{
    Debug.Log($"SimpleCountdownUI: Initializing references on {gameObject.name}");
    
    // If references are already set, keep them
    if (countdownPanel != null && countdownText != null)
    {
        Debug.Log("References already set, keeping them");
        return;
    }
    
    // Search in children for UI elements
    countdownPanel = FindChildGameObject("CountdownPanel");
    if (countdownPanel == null)
    {
        countdownPanel = FindChildGameObject("Panel");
    }
    
    // Find text components
    TextMeshProUGUI[] texts = GetComponentsInChildren<TextMeshProUGUI>(true);
    foreach (var text in texts)
    {
        if (text.name.Contains("Countdown") || text.name.Contains("Text"))
        {
            countdownText = text;
        }
        else if (text.name.Contains("Round") || text.name.Contains("Number"))
        {
            roundNumberText = text;
        }
    }
    
    // Fallback: assign first two text components if not found
    if (countdownText == null && texts.Length > 0)
        countdownText = texts[0];
    if (roundNumberText == null && texts.Length > 1)
        roundNumberText = texts[1];
    
    Debug.Log($"Initialized: Panel={countdownPanel != null}, Text={countdownText != null}, RoundText={roundNumberText != null}");
}

private GameObject FindChildGameObject(string name)
{
    foreach (Transform child in transform)
    {
        if (child.name.Contains(name))
            return child.gameObject;
    }
    return null;
}


private void Start()
{
    Debug.Log($"SimpleCountdownUI Start - Panel: {countdownPanel}, Text: {countdownText}");
    
    // Make absolutely sure panel is hidden
    if (countdownPanel != null && countdownPanel.activeSelf)
    {
        countdownPanel.SetActive(false);
    }
    
    // Clear any text
    if (countdownText != null)
        countdownText.text = "";
}
// ADD OnEnable method:
private void OnEnable()
{
    // Ensure panel is hidden when component is enabled
    if (countdownPanel != null && countdownPanel.activeSelf)
    {
        countdownPanel.SetActive(false);
    }
}
public void ShowCountdown(int roundNumber)
{
    // Check if we should show countdown (not during end game)
    if (EndGameUI.Instance != null && EndGameUI.Instance.endGamePanel != null && 
        EndGameUI.Instance.endGamePanel.activeSelf)
    {
        Debug.LogWarning("SimpleCountdownUI: Not showing countdown because EndGameUI is active");
        return;
    }
    
    Debug.Log($"SimpleCountdownUI: Showing countdown for round {roundNumber}");
    
    if (countdownPanel == null || countdownText == null)
    {
        Debug.LogError("SimpleCountdownUI: UI references not set!");
        return;
    }
    
    // Stop any existing countdown
    StopAllCoroutines();
    
    // Start the countdown
    StartCoroutine(DoCountdown(roundNumber));
}

    private IEnumerator DoCountdown(int roundNumber)
    {
        Debug.Log("SimpleCountdownUI: Countdown started");
        
        // Activate panel - this is when it FIRST becomes visible
        countdownPanel.SetActive(true);
        
        // Set initial texts
        roundNumberText.text = $"ROUND {roundNumber}";
        countdownText.text = "GET READY!";
        
        yield return new WaitForSeconds(1.5f);
        
        // Count 3
        countdownText.text = "3";
        yield return new WaitForSeconds(1f);
        
        // Count 2
        countdownText.text = "2";
        yield return new WaitForSeconds(1f);
        
        // Count 1
        countdownText.text = "1";
        yield return new WaitForSeconds(1f);
        
        // BRAWL!
        countdownText.text = "BRAWL!";
        yield return new WaitForSeconds(1f);
        
        // Hide panel again
        countdownPanel.SetActive(false);
        
        // Optional: Clear texts when done
        countdownText.text = "";
        roundNumberText.text = "";
        
        Debug.Log("SimpleCountdownUI: Countdown finished");
    }
}