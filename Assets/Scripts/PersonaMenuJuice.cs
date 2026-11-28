using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public class PersonaMenuJuice : MonoBehaviour
{
    public static PersonaMenuJuice Instance;

    [Header("UI SFX Source & Clips")]
    public AudioSource uiAudioSource;
    [Tooltip("Crisp short swish/tick when hovering over a button.")]
    public AudioClip hoverTickSFX;
    [Tooltip("Punchy confirm impact when clicking Host, Join, Start, or Connect.")]
    public AudioClip confirmClickSFX;
    [Tooltip("Quick reverse whoosh when clicking Back.")]
    public AudioClip backClickSFX;
    [Tooltip("Sharp alert buzz when an error flashes.")]
    public AudioClip errorBuzzSFX;
    [Tooltip("Whoosh/slash sound played whenever the screen wipe transitions between panels.")]
    public AudioClip panelSwipeSFX;

    [Header("Voice Line Source (Auto-created if empty)")]
    [Tooltip("Dedicated AudioSource so hover pitch variation never warps voice lines.")]
    public AudioSource voiceAudioSource;

    [Header("Diagonal Screen Slash Wipe (Optional Overlay)")]
    public RectTransform slashWipePanel;
    public float wipeDuration = 0.28f;

    private Coroutine wipeRoutine;

    private void Awake()
    {
        Instance = this;
        if (slashWipePanel != null)
            slashWipePanel.gameObject.SetActive(false);

        if (voiceAudioSource == null)
        {
            voiceAudioSource = gameObject.AddComponent<AudioSource>();
            voiceAudioSource.playOnAwake = false;
        }
    }

    public void PlayHover()
    {
        PlayClip(hoverTickSFX, 0.96f, 1.04f, 0.65f);
    }

    public void PlayConfirm()
    {
        PlayClip(confirmClickSFX, 0.98f, 1.02f, 0.9f);
    }

    public void PlayBack()
    {
        PlayClip(backClickSFX, 0.95f, 1.0f, 0.8f);
    }

    public void PlayError()
    {
        PlayClip(errorBuzzSFX, 0.95f, 1.0f, 0.85f);
    }

    public void PlayPanelSwipe()
    {
        PlayClip(panelSwipeSFX, 0.97f, 1.03f, 0.85f);
    }

    public void PlayVoiceLine(AudioClip voiceClip, float volume = 1f, bool interruptPrevious = true)
    {
        if (voiceClip == null || voiceAudioSource == null) return;

        if (interruptPrevious && voiceAudioSource.isPlaying)
        {
            voiceAudioSource.Stop();
        }

        voiceAudioSource.pitch = 1f;
        voiceAudioSource.PlayOneShot(voiceClip, volume);
    }

    private void PlayClip(AudioClip clip, float pitchMin, float pitchMax, float volume)
    {
        if (uiAudioSource == null || clip == null) return;
        uiAudioSource.pitch = Random.Range(pitchMin, pitchMax);
        uiAudioSource.PlayOneShot(clip, volume);
    }

    public void TriggerSlashTransition(System.Action onScreenCovered)
    {
        PlayPanelSwipe();

        if (slashWipePanel == null)
        {
            onScreenCovered?.Invoke();
            return;
        }

        if (wipeRoutine != null) StopCoroutine(wipeRoutine);
        wipeRoutine = StartCoroutine(SlashWipeCoroutine(onScreenCovered));
    }

    private IEnumerator SlashWipeCoroutine(System.Action onScreenCovered)
    {
        slashWipePanel.gameObject.SetActive(true);
        slashWipePanel.SetAsLastSibling();

        float half = wipeDuration * 0.5f;
        Vector2 startPos = new Vector2(-2400f, 0f);
        Vector2 centerPos = Vector2.zero;
        Vector2 endPos = new Vector2(2400f, 0f);

        float elapsed = 0f;
        while (elapsed < half)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.SmoothStep(0f, 1f, elapsed / half);
            slashWipePanel.anchoredPosition = Vector2.Lerp(startPos, centerPos, t);
            yield return null;
        }

        slashWipePanel.anchoredPosition = centerPos;
        onScreenCovered?.Invoke();

        yield return new WaitForSecondsRealtime(0.06f);

        elapsed = 0f;
        while (elapsed < half)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.SmoothStep(0f, 1f, elapsed / half);
            slashWipePanel.anchoredPosition = Vector2.Lerp(centerPos, endPos, t);
            yield return null;
        }

        slashWipePanel.gameObject.SetActive(false);
    }
}