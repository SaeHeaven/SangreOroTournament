using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

public class PersonaMenuButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
{
    [Header("Visual References")]
    [Tooltip("Main background Image of the button plate.")]
    public Image plateImage;
    [Tooltip("Accent slash/ribbon Image behind the text that slams in on hover.")]
    public RectTransform slashHighlight;
    [Tooltip("Button label text.")]
    public TMP_Text labelText;

    [Header("Voice Line (Optional)")]
    [Tooltip("Plays on top of the normal click sound when assigned. Leave empty for standard click only.")]
    public AudioClip voiceLineClip;
    [Range(0f, 1.5f)]
    public float voiceLineVolume = 1f;
    [Tooltip("Stops any currently playing menu voice line so rapid clicks don't overlap.")]
    public bool interruptPreviousVoice = true;

    [Header("High-Contrast Persona Palette")]
    public Color normalPlateColor = new Color(0.08f, 0.08f, 0.10f, 0.95f);
    public Color hoverPlateColor  = new Color(0.95f, 0.95f, 0.95f, 1.0f);
    public Color normalTextColor  = Color.white;
    public Color hoverTextColor   = new Color(0.06f, 0.06f, 0.08f, 1.0f);

    [Header("Snappy Motion Tuning")]
    [Tooltip("How far (in UI pixels) the button kicks outward on hover.")]
    public Vector2 hoverSlideOffset = new Vector2(38f, 6f);
    [Tooltip("Extra Z-rotation degrees added on hover.")]
    public float hoverAngleKick = 3.5f;
    [Tooltip("Scale multiplier on hover.")]
    public float hoverScale = 1.08f;
    [Tooltip("Scale multiplier when actively clicked down.")]
    public float pressedScale = 0.94f;
    [Tooltip("Spring speed for position, rotation, and scale.")]
    public float snapSpeed = 18f;

    [Header("Idle Micro-Jitter (Optional)")]
    public bool enableSubtleIdleWave = true;
    public float idleWaveAmount = 1.2f;
    public float idleWaveSpeed = 2.5f;

    private RectTransform rectTransform;
    private Button uiButton;
    private Vector2 baseAnchoredPos;
    private float baseZAngle;
    private Vector3 baseScale;

    private bool isHovered = false;
    private bool isPressed = false;
    private float randomPhase;

    private void Awake()
    {
        rectTransform = GetComponent<RectTransform>();
        uiButton = GetComponent<Button>();
        if (plateImage == null) plateImage = GetComponent<Image>();
        if (labelText == null) labelText = GetComponentInChildren<TMP_Text>();

        baseAnchoredPos = rectTransform.anchoredPosition;
        baseZAngle = rectTransform.localEulerAngles.z;
        if (baseZAngle > 180f) baseZAngle -= 360f;
        baseScale = rectTransform.localScale;
        randomPhase = Random.Range(0f, Mathf.PI * 2f);
    }

    private void OnEnable()
    {
        isHovered = false;
        isPressed = false;
        rectTransform.anchoredPosition = baseAnchoredPos;
        rectTransform.localRotation = Quaternion.Euler(0f, 0f, baseZAngle);
        rectTransform.localScale = baseScale;

        if (slashHighlight != null)
            slashHighlight.localScale = new Vector3(0f, 1f, 1f);

        ApplyColorsInstant(false);
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        float t = 1f - Mathf.Exp(-snapSpeed * dt);

        Vector2 idleOffset = Vector2.zero;
        if (enableSubtleIdleWave && !isHovered)
        {
            idleOffset.y = Mathf.Sin(Time.unscaledTime * idleWaveSpeed + randomPhase) * idleWaveAmount;
        }
        Vector2 targetPos = baseAnchoredPos + (isHovered ? hoverSlideOffset : idleOffset);
        rectTransform.anchoredPosition = Vector2.Lerp(rectTransform.anchoredPosition, targetPos, t);

        float targetAngle = baseZAngle + (isHovered ? hoverAngleKick : 0f);
        float currentAngle = rectTransform.localEulerAngles.z;
        if (currentAngle > 180f) currentAngle -= 360f;
        float nextAngle = Mathf.Lerp(currentAngle, targetAngle, t);
        rectTransform.localRotation = Quaternion.Euler(0f, 0f, nextAngle);

        float scaleMult = isPressed ? pressedScale : (isHovered ? hoverScale : 1f);
        rectTransform.localScale = Vector3.Lerp(rectTransform.localScale, baseScale * scaleMult, t);

        if (slashHighlight != null)
        {
            Vector3 targetSlashScale = isHovered ? Vector3.one : new Vector3(0f, 1f, 1f);
            slashHighlight.localScale = Vector3.Lerp(slashHighlight.localScale, targetSlashScale, t);
        }

        Color targetPlate = isHovered ? hoverPlateColor : normalPlateColor;
        Color targetText  = isHovered ? hoverTextColor  : normalTextColor;

        if (plateImage != null)
            plateImage.color = Color.Lerp(plateImage.color, targetPlate, t);
        if (labelText != null)
            labelText.color = Color.Lerp(labelText.color, targetText, t);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        isHovered = true;
        PersonaMenuJuice.Instance?.PlayHover();
        transform.SetAsLastSibling();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        isHovered = false;
        isPressed = false;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        isPressed = true;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        isPressed = false;
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left) return;
        if (uiButton != null && !uiButton.interactable) return;

        // If a voice line clip is assigned, play it on top of the normal button click SFX
        if (voiceLineClip != null)
        {
            PersonaMenuJuice.Instance?.PlayVoiceLine(voiceLineClip, voiceLineVolume, interruptPreviousVoice);
        }
    }

    private void ApplyColorsInstant(bool hovered)
    {
        if (plateImage != null)
            plateImage.color = hovered ? hoverPlateColor : normalPlateColor;
        if (labelText != null)
            labelText.color = hovered ? hoverTextColor : normalTextColor;
    }
}