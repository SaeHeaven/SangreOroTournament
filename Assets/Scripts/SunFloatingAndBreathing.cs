using UnityEngine;

public class SunFloatingAndBreathing : MonoBehaviour
{
    [Header("Floating Sine Wave (Position)")]
    [Tooltip("How far up and down (in meters) the sun floats from its starting position.")]
    public float floatAmplitude = 0.35f;
    [Tooltip("Speed of the floating/breathing cycle (cycles per second).")]
    public float floatFrequency = 0.45f;
    [Tooltip("Gentle side-to-side sway amplitude so the whole body traces a subtle circle.")]
    public float horizontalSwayAmplitude = 0.08f;

    [Header("Subtle Breathing Scale")]
    [Tooltip("How much the sun expands/contracts during inspiration/expiration (0.025 = 2.5% pulse).")]
    public float breatheScaleAmount = 0.025f;
    [Tooltip("Phase offset in radians between float peak and breath expansion.")]
    public float breathePhaseOffset = -0.5f;

    [Header("Head Tilt & Circular Nose Trace (Rotation)")]
    [Tooltip("Pitch angle (degrees): tilts forward when rising (inspiration) and backward when falling (expiration).")]
    public float pitchTiltAngle = 6.5f;
    [Tooltip("Flip sign if your Blender export has +X pointing backward instead of downward.")]
    public bool invertPitchDirection = false;
    [Tooltip("Yaw angle (degrees) on the vertical axis so the nose traces a circle.")]
    public float yawCircleAngle = 5.0f;
    [Tooltip("Subtle side-to-side roll tilt (degrees) to complete the circular head motion.")]
    public float rollCircleAngle = 2.5f;

    [Header("Lagging Jaw (BlendShape)")]
    [Tooltip("Assign the main Sun SkinnedMeshRenderer containing your BlendShapes.")]
    public SkinnedMeshRenderer faceMeshRenderer;
    [Tooltip("Index of the Mouth_Open / Jaw_Open BlendShape (0 = first shape in list).")]
    public int jawBlendShapeIndex = 0;
    [Tooltip("Maximum BlendShape weight (0 to 100) reached when the jaw lags open.")]
    [Range(0f, 100f)]
    public float maxJawBlendShapeWeight = 40f;
    [Tooltip("Phase delay in radians behind the vertical wave (1.1 to 1.6 gives heavy floating jaw lag).")]
    [Range(0.2f, 3.0f)]
    public float jawLagPhase = 1.25f;
    [Tooltip("Minimum resting mouth openness (0 = fully closed, 0.15 = slightly parted).")]
    [Range(0f, 0.5f)]
    public float restingOpenRatio = 0.12f;

    private Vector3 startLocalPos;
    private Quaternion startLocalRot;
    private Vector3 startLocalScale;
    private float phaseTimer;

    private void Start()
    {
        startLocalPos = transform.localPosition;
        startLocalRot = transform.localRotation;
        startLocalScale = transform.localScale;
    }

    private void Update()
    {
        // Advance cycle smoothly
        phaseTimer += Time.deltaTime * floatFrequency * Mathf.PI * 2f;

        float sinWave = Mathf.Sin(phaseTimer);
        float cosWave = Mathf.Cos(phaseTimer);

        // 1. Circular / Elliptical Position Float (Sin on Y, Cos on X)
        Vector3 posOffset = new Vector3(
            cosWave * horizontalSwayAmplitude,
            sinWave * floatAmplitude,
            0f
        );
        transform.localPosition = startLocalPos + posOffset;

        // 2. Breathing Scale Pulse
        if (breatheScaleAmount > 0f)
        {
            float breatheWave = Mathf.Sin(phaseTimer + breathePhaseOffset);
            transform.localScale = startLocalScale * (1f + breatheWave * breatheScaleAmount);
        }

        // 3. Inspiration/Expiration Pitch + Circular Nose-Tracing Yaw & Roll
        // cosWave is positive while rising (inspiration -> tilt forward)
        // and negative while falling (expiration -> tilt backward).
        float pitchDir = invertPitchDirection ? -1f : 1f;
        float pitch = cosWave * pitchTiltAngle * pitchDir;
        float yaw = sinWave * yawCircleAngle;
        float roll = cosWave * rollCircleAngle;

        transform.localRotation = startLocalRot * Quaternion.Euler(pitch, yaw, roll);

        // 4. Lagging BlendShape Jaw
        if (faceMeshRenderer != null && jawBlendShapeIndex >= 0)
        {
            float laggedWave = Mathf.Sin(phaseTimer - jawLagPhase);
            float normalizedOpen = Mathf.Clamp01(restingOpenRatio + ((laggedWave + 1f) * 0.5f) * (1f - restingOpenRatio));
            faceMeshRenderer.SetBlendShapeWeight(jawBlendShapeIndex, maxJawBlendShapeWeight * normalizedOpen);
        }
    }
}