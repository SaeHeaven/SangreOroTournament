using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

public class GuardHUDUI : MonoBehaviour
{
    [Header("UI Components")]
    [Tooltip("Assign the Image element used as the filled bar (Image Type must be 'Filled').")]
    public Image fillImage;
    [Tooltip("Optional border/background frame container.")]
    public GameObject barContainer;

    [Header("Color Customization")]
    public Color fullGuardColor = new Color(0f, 0.8f, 1f, 1f);  // Cyan
    public Color lowGuardColor = new Color(1f, 0.2f, 0.2f, 1f);   // Red
    public Color brokenColor = new Color(0.2f, 0.2f, 0.2f, 0.5f);  // Dark Grey (when GuardBroken)

    [Header("Runtime Binding")]
    private PlayerCombat targetCombat;

    private void Update()
    {
        // 1. Locate local player's PlayerCombat component if not already bound
        if (targetCombat == null)
        {
            FindLocalPlayerCombat();
            if (targetCombat == null) return;
        }

        // 2. Update fill amount & color based on guard health
        UpdateGuardDisplay();
    }

    /// <summary>
    /// Searches active combat objects to find the local client's character instance.
    /// </summary>
    public void FindLocalPlayerCombat()
    {
        PlayerCombat[] allCombats = GameObject.FindObjectsByType<PlayerCombat>(FindObjectsSortMode.None);
        foreach (PlayerCombat pc in allCombats)
        {
            if (pc.IsOwner && !IsDummyObject(pc))
            {
                targetCombat = pc;
                break;
            }
        }
    }

    private void UpdateGuardDisplay()
    {
        if (fillImage == null || targetCombat == null) return;

        // Hide bar if dead or unavailable
        if (targetCombat.TryGetComponent<Health>(out var hp) && hp.isDead.Value)
        {
            if (barContainer != null) barContainer.SetActive(false);
            return;
        }

        if (barContainer != null && !barContainer.activeSelf)
            barContainer.SetActive(true);

        // Guard Broken State
        if (targetCombat.CurrentState == PlayerCombat.CombatState.GuardBroken)
        {
            fillImage.fillAmount = 1.0f;
            fillImage.color = brokenColor;
            return;
        }

        // Calculate fill ratio
        float ratio = Mathf.Clamp01(targetCombat.CurrentGuardHealth / targetCombat.maxGuardHealth);
        fillImage.fillAmount = ratio;

        // Smoothly lerp color from Cyan (Full) -> Red (Low)
        fillImage.color = Color.Lerp(lowGuardColor, fullGuardColor, ratio);
    }

    private bool IsDummyObject(PlayerCombat pc)
    {
        return pc.TryGetComponent<DummyAI>(out var ai) && ai.enabled;
    }
}