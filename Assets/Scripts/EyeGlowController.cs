using UnityEngine;

public class EyeGlowController : MonoBehaviour
{
    [Header("References")]
    public AudioSource audioSource;
    public Material leftEyeMaterial;
    public Material rightEyeMaterial;

    [Header("Color & Idle Breathing")]
    public Color eyeColor = Color.white;
    public float minIdleIntensity = 1.5f;
    public float maxIdleIntensity = 2.8f;
    public float breatheSpeed = 2f;

    [Header("Sound Reactivity")]
    public float audioMultiplier = 15f;
    public float maxAudioBoost = 4f;
    public float smoothSpeed = 12f;

    private readonly float[] _samples = new float[256];
    private float _currentAudioBoost;

    void Update()
    {
        // 1. Smooth idle oscillation (sine wave between min and max)
        float wave = (Mathf.Sin(Time.time * breatheSpeed) + 1f) * 0.5f;
        float idleIntensity = Mathf.Lerp(minIdleIntensity, maxIdleIntensity, wave);

        // 2. Measure overall audio volume (RMS)
        float targetBoost = 0f;
        if (audioSource != null && audioSource.isPlaying)
        {
            audioSource.GetOutputData(_samples, 0);
            float sumSquares = 0f;
            for (int i = 0; i < _samples.Length; i++)
            {
                sumSquares += _samples[i] * _samples[i];
            }
            float rms = Mathf.Sqrt(sumSquares / _samples.Length);
            targetBoost = Mathf.Clamp(rms * audioMultiplier, 0f, maxAudioBoost);
        }

        _currentAudioBoost = Mathf.Lerp(_currentAudioBoost, targetBoost, Time.deltaTime * smoothSpeed);

        // 3. Apply combined HDR intensity to both eyes
        Color finalHdrColor = eyeColor * (idleIntensity + _currentAudioBoost);
        finalHdrColor.a = 1f;

        if (leftEyeMaterial != null) leftEyeMaterial.SetColor("_GlowColor", finalHdrColor);
        if (rightEyeMaterial != null) rightEyeMaterial.SetColor("_GlowColor", finalHdrColor);
    }
}