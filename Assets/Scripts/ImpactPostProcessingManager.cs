using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class ImpactPostProcessingManager : MonoBehaviour
{
    public static ImpactPostProcessingManager Instance;

    [Header("Volume Reference")]
    public Volume targetVolume;

    [Header("Force Scaling Limits")]
    public float maxReferenceForce = 22.0f;

    [Header("Chromatic Aberration Settings")]
    [Range(0f, 1f)] public float maxChromaticIntensity = 0.85f;
    public float chromaticRecoverySpeed = 16.0f;

    [Header("Lens Distortion Settings (JJBA Style Snap)")]
    [Range(-0.8f, 0.8f)] public float maxLensDistortion = -0.35f;
    public float lensRecoverySpeed = 14.0f;

    [Header("JJBA Parry Palette Flip Settings")]
    [Tooltip("Hue Shift angle applied during Parry freeze (+180 gives total color inversion).")]
    public float parryHueShift = 180f;
    [Tooltip("Extra contrast multiplier during Parry freeze.")]
    public float parryContrast = 70f;
    [Tooltip("Extra saturation boost during Parry freeze.")]
    public float parrySaturation = 40f;
    public float paletteRecoverySpeed = 22.0f;

    // Runtime Volume Overrides
    private ChromaticAberration chromaticOverride;
    private LensDistortion lensDistortionOverride;
    private ColorAdjustments colorAdjustmentsOverride;

    private float currentChromatic = 0f;
    private float currentLensDistortion = 0f;
    private float currentHueShift = 0f;
    private float currentContrast = 0f;
    private float currentSaturation = 0f;

    private void Awake()
    {
        Instance = this;
        if (targetVolume != null && targetVolume.profile != null)
        {
            targetVolume.profile.TryGet(out chromaticOverride);
            targetVolume.profile.TryGet(out lensDistortionOverride);
            targetVolume.profile.TryGet(out colorAdjustmentsOverride);
        }
    }

    private void Update()
    {
        // Decay Chromatic Aberration
        if (currentChromatic > 0.001f)
        {
            currentChromatic = Mathf.Lerp(currentChromatic, 0f, Time.deltaTime * chromaticRecoverySpeed);
            if (chromaticOverride != null) chromaticOverride.intensity.value = currentChromatic;
        }

        // Decay Lens Distortion
        if (Mathf.Abs(currentLensDistortion) > 0.001f)
        {
            currentLensDistortion = Mathf.Lerp(currentLensDistortion, 0f, Time.deltaTime * lensRecoverySpeed);
            if (lensDistortionOverride != null) lensDistortionOverride.intensity.value = currentLensDistortion;
        }

        // Decay JJBA Parry Color Inversion
        if (Mathf.Abs(currentHueShift) > 0.1f)
        {
            currentHueShift = Mathf.Lerp(currentHueShift, 0f, Time.deltaTime * paletteRecoverySpeed);
            currentContrast = Mathf.Lerp(currentContrast, 0f, Time.deltaTime * paletteRecoverySpeed);
            currentSaturation = Mathf.Lerp(currentSaturation, 0f, Time.deltaTime * paletteRecoverySpeed);

            if (colorAdjustmentsOverride != null)
            {
                colorAdjustmentsOverride.hueShift.value = currentHueShift;
                colorAdjustmentsOverride.contrast.value = currentContrast;
                colorAdjustmentsOverride.saturation.value = currentSaturation;
            }
        }
    }

    public void TriggerImpactShock(float knockbackForce)
    {
        if (knockbackForce <= 1.0f) return;
        float forceRatio = Mathf.Clamp01(knockbackForce / maxReferenceForce);
        float intensity = Mathf.Pow(forceRatio, 1.3f);

        currentChromatic = intensity * maxChromaticIntensity;
        currentLensDistortion = intensity * maxLensDistortion;

        if (chromaticOverride != null)
        {
            chromaticOverride.active = true;
            chromaticOverride.intensity.value = currentChromatic;
        }
        if (lensDistortionOverride != null)
        {
            lensDistortionOverride.active = true;
            lensDistortionOverride.intensity.value = currentLensDistortion;
        }
    }

    /// <summary>
    /// Flips screen palette colors instantly in JJBA fashion on a successful parry.
    /// </summary>
    public void TriggerParryPaletteFlip()
    {
        currentHueShift = parryHueShift;
        currentContrast = parryContrast;
        currentSaturation = parrySaturation;

        if (colorAdjustmentsOverride != null)
        {
            colorAdjustmentsOverride.active = true;
            colorAdjustmentsOverride.hueShift.value = currentHueShift;
            colorAdjustmentsOverride.contrast.value = currentContrast;
            colorAdjustmentsOverride.saturation.value = currentSaturation;
        }

        TriggerImpactShock(18f); // Pair with lens distortion punch
    }
}