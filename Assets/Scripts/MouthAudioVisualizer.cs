using UnityEngine;

public class MouthAudioVisualizer : MonoBehaviour
{
    public AudioSource audioSource;
    public Material mouthMaterial;
    [Range(1f, 50f)] public float sensitivity = 18f;
    [Range(1f, 30f)] public float smoothSpeed = 15f;

    private readonly float[] _spectrum = new float[256];
    private readonly float[] _currentBars = new float[6];

    // Splits 256 audio frequency bins into 6 bands: Bass (Bar0) -> Treble (Bar5)
    private static readonly int[] BandStart = { 0, 2, 6, 14, 32, 70 };
    private static readonly int[] BandEnd   = { 2, 6, 14, 32, 70, 160 };

    void Update()
    {
        if (audioSource == null || mouthMaterial == null) return;

        audioSource.GetSpectrumData(_spectrum, 0, FFTWindow.BlackmanHarris);

        for (int i = 0; i < 6; i++)
        {
            float sum = 0f;
            int count = BandEnd[i] - BandStart[i];
            for (int j = BandStart[i]; j < BandEnd[i]; j++)
            {
                sum += _spectrum[j];
            }

            // Boosts higher frequencies slightly so treble bars move as actively as bass
            float freqBoost = 1f + (i * 0.6f);
            float target = Mathf.Clamp01((sum / count) * sensitivity * freqBoost);

            _currentBars[i] = Mathf.Lerp(_currentBars[i], target, Time.deltaTime * smoothSpeed);
            mouthMaterial.SetFloat($"_Bar{i}", _currentBars[i]);
        }
    }
}