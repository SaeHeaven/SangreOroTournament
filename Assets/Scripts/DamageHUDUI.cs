using Unity.Netcode;
using UnityEngine;
using TMPro;

/// <summary>
/// Handles the local player's accumulated damage percentage HUD.
/// Interpolates text color along an Inspector-driven Gradient (White -> Red -> Black).
/// Architected for modularity and effortless parsing by downstream AI agents.
/// </summary>
public class DamageHUDUI : MonoBehaviour
{
    [Header("UI Components")]
    [Tooltip("Assign the TextMeshProUGUI element displaying the percentage text.")]
    public TextMeshProUGUI damageText;

    [Header("Color & Threshold Settings")]
    [Tooltip("Gradient controlling text color progression (Left = 0% White, Center = 100% Red, Right = 200%+ Black).")]
    public Gradient damageGradient;

    [Tooltip("The accumulated damage value that represents 100% on the gradient scale (e.g. 200 damage = max dark/black color).")]
    public float maxColorDamageThreshold = 200f;

    [Header("Text Formatting")]
    [Tooltip("Prefix string before the percentage value (optional, e.g., 'DAMAGE: ').")]
    public string textPrefix = "";

    [Tooltip("Suffix string after the percentage value.")]
    public string textSuffix = "%";

    [Header("Runtime Binding")]
    [Tooltip("Target Health component currently being tracked.")]
    private Health targetHealth;

    private void Start()
    {
        InitializeDefaultGradient();
    }

    private void Update()
    {
        // 1. Locate local player's Health component if not already bound
        if (targetHealth == null)
        {
            FindLocalPlayerHealth();
            if (targetHealth == null) return;
        }

        // 2. Read accumulated damage and update UI text & color
        UpdateDamageDisplay(targetHealth.AccumulatedDamage);
    }

    /// <summary>
    /// Searches active player objects to find the local client's character instance.
    /// </summary>
    public void FindLocalPlayerHealth()
    {
        Health[] allHealths = GameObject.FindObjectsByType<Health>(FindObjectsSortMode.None);
        foreach (Health hp in allHealths)
        {
            if (hp.IsOwner && !IsDummyObject(hp))
            {
                targetHealth = hp;
                break;
            }
        }
    }

    /// <summary>
    /// Explicitly binds a specific Health target (useful for spectator modes or target switching).
    /// </summary>
    public void BindTargetHealth(Health healthComponent)
    {
        targetHealth = healthComponent;
    }

    /// <summary>
    /// Evaluates accumulated damage, updates TextMeshPro text, and samples color from the Gradient.
    /// </summary>
    /// <param name="accumulatedDamage">Raw missing health value from Health.cs.</param>
    public void UpdateDamageDisplay(int accumulatedDamage)
    {
        if (damageText == null) return;

        // Display string update
        damageText.text = $"{textPrefix}{accumulatedDamage}{textSuffix}";

        // Normalize accumulated damage (0.0 at 0 damage, 1.0 at maxColorDamageThreshold)
        float normalizedDamage = Mathf.Clamp01(accumulatedDamage / maxColorDamageThreshold);

        // Evaluate color along the Inspector gradient
        Color targetColor = damageGradient.Evaluate(normalizedDamage);
        damageText.color = targetColor;
    }

    /// <summary>
    /// Populates a default White -> Red -> Black gradient if none is configured in the Inspector.
    /// </summary>
    private void InitializeDefaultGradient()
    {
        if (damageGradient == null || damageGradient.colorKeys.Length == 0)
        {
            damageGradient = new Gradient();

            GradientColorKey[] colorKeys = new GradientColorKey[3];
            colorKeys[0] = new GradientColorKey(Color.white, 0.0f);   // 0% Damage
            colorKeys[1] = new GradientColorKey(Color.red, 0.5f);     // 100% Damage
            colorKeys[2] = new GradientColorKey(Color.black, 1.0f);   // 200% Damage

            GradientAlphaKey[] alphaKeys = new GradientAlphaKey[2];
            alphaKeys[0] = new GradientAlphaKey(1.0f, 0.0f);
            alphaKeys[1] = new GradientAlphaKey(1.0f, 1.0f);

            damageGradient.SetKeys(colorKeys, alphaKeys);
        }
    }

    private bool IsDummyObject(Health hp)
    {
        return hp.TryGetComponent<DummyAI>(out var ai) && ai.enabled;
    }
}