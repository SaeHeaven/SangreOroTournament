using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(RawImage))]
public class PersonaBackgroundScroller : MonoBehaviour
{
    [Header("Tiling Density")]
    [Tooltip("How many times the icon repeats horizontally and vertically.")]
    public Vector2 tileCount = new Vector2(12f, 7f);

    [Header("Scroll Speed & Direction")]
    [Tooltip("Scroll velocity in tiles per second (e.g. X = 0.25, Y = 0.15).")]
    public Vector2 scrollSpeed = new Vector2(0.25f, 0.15f);

    [Header("Optional Persona Pulse")]
    [Tooltip("Subtle breathing scale pulse synced with the menu vibe.")]
    public bool enableSubtleZoomPulse = false;
    public float pulseAmount = 0.03f;
    public float pulseSpeed = 1.2f;

    private RawImage rawImage;
    private Rect currentUVRect;
    private Vector3 baseScale;

    private void Awake()
    {
        rawImage = GetComponent<RawImage>();
        baseScale = transform.localScale;
        currentUVRect = new Rect(0f, 0f, tileCount.x, tileCount.y);
        rawImage.uvRect = currentUVRect;
    }

    private void Update()
    {
        // Keep tile count live-editable in Play Mode
        currentUVRect.width = tileCount.x;
        currentUVRect.height = tileCount.y;

        // Advance UV offset smoothly
        currentUVRect.x = Mathf.Repeat(currentUVRect.x + scrollSpeed.x * Time.unscaledDeltaTime, 1f);
        currentUVRect.y = Mathf.Repeat(currentUVRect.y + scrollSpeed.y * Time.unscaledDeltaTime, 1f);

        rawImage.uvRect = currentUVRect;

        if (enableSubtleZoomPulse)
        {
            float wave = Mathf.Sin(Time.unscaledTime * pulseSpeed) * pulseAmount;
            transform.localScale = baseScale * (1f + wave);
        }
    }
}