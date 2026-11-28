using UnityEngine;
using UnityEngine.Audio;

public class PersonaMenuMusic : MonoBehaviour
{
    [Header("Menu Music Tracks")]
    [Tooltip("Plays once when the Main Menu scene first loads.")]
    public AudioClip starterIntroClip;
    [Tooltip("Starts at the exact sample the intro ends and loops infinitely.")]
    public AudioClip infiniteLoopClip;

    [Header("Playback Settings")]
    [Range(0f, 1f)]
    public float volume = 0.75f;
    [Tooltip("Optional AudioMixerGroup routing.")]
    public AudioMixerGroup outputMixerGroup;
    [Tooltip("Tiny buffer delay (in seconds) so the audio thread locks both clips cleanly on scene load.")]
    public double scheduleLeadTime = 0.1;

    private AudioSource introSource;
    private AudioSource loopSource;

    private void Awake()
    {
        // Create two dedicated AudioSources so both tracks can be sample-scheduled back-to-back
        introSource = gameObject.AddComponent<AudioSource>();
        loopSource = gameObject.AddComponent<AudioSource>();

        ConfigureSource(introSource, loop: false);
        ConfigureSource(loopSource, loop: true);
    }

    private void Start()
    {
        PlayMenuTheme();
    }

    private void Update()
    {
        // Keep volume live-adjustable in the Inspector during Play Mode
        if (introSource != null) introSource.volume = volume;
        if (loopSource != null) loopSource.volume = volume;
    }

    private void ConfigureSource(AudioSource source, bool loop)
    {
        source.playOnAwake = false;
        source.loop = loop;
        source.volume = volume;
        source.spatialBlend = 0f; // Pure 2D stereo music
        if (outputMixerGroup != null)
            source.outputAudioMixerGroup = outputMixerGroup;
    }

    public void PlayMenuTheme()
    {
        introSource.Stop();
        loopSource.Stop();

        double startTime = AudioSettings.dspTime + scheduleLeadTime;

        if (starterIntroClip != null && infiniteLoopClip != null)
        {
            introSource.clip = starterIntroClip;
            loopSource.clip = infiniteLoopClip;

            // Calculate exact intro duration from sample count for a sample-accurate seam
            double introDuration = (double)starterIntroClip.samples / starterIntroClip.frequency;

            introSource.PlayScheduled(startTime);
            loopSource.PlayScheduled(startTime + introDuration);
        }
        else if (infiniteLoopClip != null)
        {
            loopSource.clip = infiniteLoopClip;
            loopSource.PlayScheduled(startTime);
        }
        else if (starterIntroClip != null)
        {
            introSource.clip = starterIntroClip;
            introSource.PlayScheduled(startTime);
        }
    }

    public void StopMusic()
    {
        if (introSource != null) introSource.Stop();
        if (loopSource != null) loopSource.Stop();
    }
}