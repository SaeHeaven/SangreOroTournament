using UnityEngine;
using UnityEngine.InputSystem;

public class MenuCameraDirector : MonoBehaviour
{
    public static MenuCameraDirector Instance;

    [Header("Camera Anchors")]
    public Transform mainAnchor;
    public Transform hostAnchor;
    public Transform joinAnchor;

    [Header("Transition Feel (Persona Whip)")]
    [Tooltip("Higher = snappier whip between menu states.")]
    public float transitionSpeed = 9f;
    [Tooltip("Brief FOV kick when switching panels.")]
    public float transitionFovPunch = 4f;
    public float fovRecoverySpeed = 12f;

    [Header("Subtle Cursor Parallax")]
    public bool enableCursorParallax = true;
    [Tooltip("Max degrees the camera tilts toward the mouse cursor.")]
    public Vector2 maxParallaxAngles = new Vector2(2.5f, 3.5f);
    public float parallaxSmoothSpeed = 6f;

    private Transform activeAnchor;
    private Camera cam;
    private float baseFov = 60f;
    private float currentFovOffset = 0f;
    private Vector2 currentParallax;

    private void Awake()
    {
        Instance = this;
        cam = GetComponent<Camera>();
        if (cam == null) cam = Camera.main;
        if (cam != null) baseFov = cam.fieldOfView;
    }

    private void Start()
    {
        if (mainAnchor != null)
        {
            activeAnchor = mainAnchor;
            transform.position = mainAnchor.position;
            transform.rotation = mainAnchor.rotation;
        }
    }

    public void FocusMain() => SwitchAnchor(mainAnchor);
    public void FocusHost() => SwitchAnchor(hostAnchor);
    public void FocusJoin() => SwitchAnchor(joinAnchor);

    private void SwitchAnchor(Transform target)
    {
        if (target == null || target == activeAnchor) return;
        activeAnchor = target;
        currentFovOffset = transitionFovPunch;
    }

    private void LateUpdate()
    {
        if (activeAnchor == null) return;

        // 1. Snappy Persona-style interpolation toward target anchor
        float t = 1f - Mathf.Exp(-transitionSpeed * Time.deltaTime);
        transform.position = Vector3.Lerp(transform.position, activeAnchor.position, t);

        // 2. Subtle mouse parallax offset
        Vector2 targetParallax = Vector2.zero;
        if (enableCursorParallax && Mouse.current != null && Screen.width > 0 && Screen.height > 0)
        {
            Vector2 mousePos = Mouse.current.position.ReadValue();
            float normX = (mousePos.x / Screen.width - 0.5f) * 2f;   // -1 to +1
            float normY = (mousePos.y / Screen.height - 0.5f) * 2f;  // -1 to +1
            targetParallax = new Vector2(
                -Mathf.Clamp(normY, -1f, 1f) * maxParallaxAngles.x,
                 Mathf.Clamp(normX, -1f, 1f) * maxParallaxAngles.y
            );
        }

        currentParallax = Vector2.Lerp(currentParallax, targetParallax, Time.deltaTime * parallaxSmoothSpeed);
        Quaternion parallaxRot = Quaternion.Euler(currentParallax.x, currentParallax.y, 0f);
        Quaternion desiredRot = activeAnchor.rotation * parallaxRot;

        transform.rotation = Quaternion.Slerp(transform.rotation, desiredRot, t);

        // 3. FOV punch recovery
        if (cam != null)
        {
            currentFovOffset = Mathf.Lerp(currentFovOffset, 0f, Time.deltaTime * fovRecoverySpeed);
            cam.fieldOfView = baseFov + currentFovOffset;
        }
    }
}