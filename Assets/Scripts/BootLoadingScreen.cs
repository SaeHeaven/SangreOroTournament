using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class BootLoadingScreen : MonoBehaviour
{
    [Header("Boot Behavior")]
    [Tooltip("Only run the initial black boot screen once when launching the game (skips if returning to MainMenu later).")]
    public bool onlyOnFirstLaunch = true;
    [Tooltip("Extra frames to absorb Unity's initial shader/UI initialization stutter while the screen is pure black.")]
    [Range(1, 10)]
    public int warmupFrames = 3;

    [Header("Non-Diegetic Overlay References (Screen Space - Overlay)")]
    [Tooltip("Root CanvasGroup for the full-screen pitch-black backdrop (must start active in the scene).")]
    public CanvasGroup blackBackdropGroup;
    [Tooltip("Child CanvasGroup holding your game logo, loading text, and spinner icon.")]
    public CanvasGroup loadingContentGroup;
    [Tooltip("Optional: Your MainMenu UI CanvasGroup so buttons cannot be clicked while the screen is black.")]
    public CanvasGroup mainMenuCanvasGroup;

    [Header("Optional Loading Text & Spinner")]
    public TextMeshProUGUI loadingText;
    public string loadingBaseWord = "LOADING";
    public float dotStepInterval = 0.38f;
    public RectTransform spinnerIcon;
    public float spinnerDegreesPerSecond = -200f;

    [Header("Timing (Seconds)")]
    [Tooltip("Brief pause on pure black before fading in the loading graphic.")]
    public float initialBlackHold = 0.15f;
    [Tooltip("How long the loading logo/text takes to fade in over the black screen.")]
    public float loadingFadeInDuration = 0.45f;
    [Tooltip("Minimum total time the loading screen stays visible so everything finishes loading cleanly.")]
    public float minimumLoadingDuration = 2.0f;
    [Tooltip("How long the loading logo/text takes to fade out before revealing the menu.")]
    public float loadingFadeOutDuration = 0.35f;
    [Tooltip("How long the black curtain takes to fade out and reveal the Main Menu.")]
    public float menuRevealDuration = 0.75f;

    [Header("Main Menu Music")]
    [Tooltip("Assign your Main Menu AudioSource here (uncheck 'Play On Awake' on the AudioSource).")]
    public AudioSource menuMusicSource;
    [Range(0f, 1f)]
    public float targetMusicVolume = 0.8f;
    [Tooltip("Smoothly ramps music volume in as the menu reveals so there is no audio pop or stutter.")]
    public float musicFadeInDuration = 0.65f;

    private static bool _hasBootedThisSession;
    private bool _animateLoadingElements;
    private float _dotTimer;
    private int _dotCount = 1;

    private void Awake()
    {
        // If returning to MainMenu after already booting the game, bypass the cold-boot curtain
        if (onlyOnFirstLaunch && _hasBootedThisSession)
        {
            if (mainMenuCanvasGroup != null)
            {
                mainMenuCanvasGroup.alpha = 1f;
                mainMenuCanvasGroup.interactable = true;
                mainMenuCanvasGroup.blocksRaycasts = true;
            }

            if (menuMusicSource != null && !menuMusicSource.isPlaying)
            {
                menuMusicSource.volume = targetMusicVolume;
                menuMusicSource.Play();
            }

            gameObject.SetActive(false);
            return;
        }

        // Prevent music from starting early during Frame 1 lag even if Play On Awake was left checked
        if (menuMusicSource != null)
        {
            menuMusicSource.Stop();
            menuMusicSource.volume = 0f;
        }

        // Lock Main Menu interaction while covered by the black boot screen
        if (mainMenuCanvasGroup != null)
        {
            mainMenuCanvasGroup.interactable = false;
            mainMenuCanvasGroup.blocksRaycasts = false;
        }

        // Guarantee Frame 0 is 100% pitch black with loading elements hidden
        if (blackBackdropGroup != null)
        {
            blackBackdropGroup.gameObject.SetActive(true);
            blackBackdropGroup.alpha = 1f;
            blackBackdropGroup.blocksRaycasts = true;
        }

        if (loadingContentGroup != null)
        {
            loadingContentGroup.alpha = 0f;
        }
    }

    private void Start()
    {
        if (onlyOnFirstLaunch && _hasBootedThisSession)
            return;

        StartCoroutine(BootSequenceRoutine());
    }

    private void Update()
    {
        if (!_animateLoadingElements) return;

        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

        if (loadingText != null)
        {
            _dotTimer += dt;
            if (_dotTimer >= dotStepInterval)
            {
                _dotTimer = 0f;
                _dotCount = (_dotCount % 3) + 1;
                loadingText.text = $"{loadingBaseWord}{new string('.', _dotCount)}";
            }
        }

        if (spinnerIcon != null)
        {
            spinnerIcon.Rotate(0f, 0f, spinnerDegreesPerSecond * dt);
        }
    }

    private IEnumerator BootSequenceRoutine()
    {
        // 1. Absorb initial frame-0 / frame-1 shader compilation & layout hitches behind pure black
        for (int i = 0; i < warmupFrames; i++)
            yield return null;

        if (initialBlackHold > 0f)
            yield return new WaitForSecondsRealtime(initialBlackHold);

        // 2. Fade in the non-diegetic loading screen
        _animateLoadingElements = true;
        _dotTimer = 0f;
        _dotCount = 1;
        if (loadingText != null)
            loadingText.text = $"{loadingBaseWord}.";

        float loadStartTime = Time.unscaledTime;

        if (loadingContentGroup != null && loadingFadeInDuration > 0f)
        {
            float elapsed = 0f;
            while (elapsed < loadingFadeInDuration)
            {
                // Clamping deltaTime prevents a single background spike from skipping the fade
                elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                float t = Mathf.Clamp01(elapsed / loadingFadeInDuration);
                loadingContentGroup.alpha = EaseOutCubic(t);
                yield return null;
            }
            loadingContentGroup.alpha = 1f;
        }

        // 3. Hold until the minimum loading duration has elapsed so everything settles smoothly
        while ((Time.unscaledTime - loadStartTime) < minimumLoadingDuration)
        {
            yield return null;
        }

        // 4. Fade out the loading graphic back to clean black
        if (loadingContentGroup != null && loadingFadeOutDuration > 0f)
        {
            float elapsed = 0f;
            while (elapsed < loadingFadeOutDuration)
            {
                elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                float t = Mathf.Clamp01(elapsed / loadingFadeOutDuration);
                loadingContentGroup.alpha = 1f - EaseInCubic(t);
                yield return null;
            }
            loadingContentGroup.alpha = 0f;
        }

        _animateLoadingElements = false;

        // 5. Start Main Menu music and smoothly fade out the black curtain to reveal the menu
        if (menuMusicSource != null)
        {
            menuMusicSource.volume = musicFadeInDuration > 0f ? 0f : targetMusicVolume;
            menuMusicSource.Play();
        }

        if (mainMenuCanvasGroup != null)
        {
            mainMenuCanvasGroup.alpha = 1f;
            mainMenuCanvasGroup.interactable = true;
            mainMenuCanvasGroup.blocksRaycasts = true;
        }

        float maxRevealTime = Mathf.Max(menuRevealDuration, musicFadeInDuration);
        float revealElapsed = 0f;

        while (revealElapsed < maxRevealTime)
        {
            revealElapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);

            if (blackBackdropGroup != null)
            {
                float screenT = menuRevealDuration > 0f
                    ? Mathf.Clamp01(revealElapsed / menuRevealDuration)
                    : 1f;
                blackBackdropGroup.alpha = 1f - EaseInOutCubic(screenT);
            }

            if (menuMusicSource != null && musicFadeInDuration > 0f)
            {
                float musicT = Mathf.Clamp01(revealElapsed / musicFadeInDuration);
                menuMusicSource.volume = Mathf.Lerp(0f, targetMusicVolume, musicT);
            }

            yield return null;
        }

        if (blackBackdropGroup != null)
        {
            blackBackdropGroup.alpha = 0f;
            blackBackdropGroup.blocksRaycasts = false;
        }

        if (menuMusicSource != null)
            menuMusicSource.volume = targetMusicVolume;

        _hasBootedThisSession = true;
        gameObject.SetActive(false);
    }

    private static float EaseOutCubic(float t) => 1f - Mathf.Pow(1f - t, 3f);
    private static float EaseInCubic(float t) => t * t * t;
    private static float EaseInOutCubic(float t) => t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) / 2f;
}