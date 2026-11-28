using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;

public class FatalBlowManager : MonoBehaviour
{
    public static FatalBlowManager Instance;

    [Header("Phase 1: Negative Flash Setup")]
    public Material flashAttackerMaterial;
    public Material flashVictimMaterial;
    public int flashFrameCount = 2;

    [Header("Phase 2: Main Freeze Setup")]
    public Material attackerImpactMaterial;
    public Material victimImpactMaterial;

    [Header("Death Destination Skull Setup")]
    public GameObject deathDestinationMarker;
    public Material skullImpactMaterial;
    public Vector3 skullWorldScale = Vector3.one;

    [Header("Sphere Camera Framing Setup")]
    public float cameraSphereRadius = 8.0f;
    public bool restrictToFrontHemisphere = true;
    public bool restrictCameraAboveGround = true;

    // ====================================================================
    // AUDIO — FRAME SFX
    // ====================================================================
    [Header("Audio — Frame SFX")]

    [Tooltip("Sound 4: White freeze SFX.")]
    public AudioClip lethalityWhiteFrameSFX;
    [Range(0f, 1f)] public float whiteFrameVolume = 0.5f;

    // ====================================================================
    // AUDIO — WHITE FRAME ECHO + REVERB
    // ====================================================================
    [Header("White Frame Echo & Reverb")]
    [Tooltip("Dry level of the white-frame SFX. Keep <= 1 so echoes add on top cleanly.")]
    [Range(0f, 1f)] public float whiteEchoDryMix = 0.85f;
    [Range(0f, 1f)] public float whiteEchoWetMix = 0.4f;
    public float whiteEchoDelayMs = 110f;
    [Range(0f, 1f)] public float whiteEchoDecayRatio = 0.55f;

    public float whiteReverbDecayTime = 3.5f;
    [Tooltip("Reverb level in mB. >1000 (+10 dB) will clip. Try 600–800.")]
    public float whiteReverbLevel = 700f;

    [Tooltip("Duration of the white-SFX fade after unfreeze.")]
    public float whiteAudioFadeDuration = 3.0f;

    // ====================================================================
    // AUDIO — LETHAL IMPACT (the hit that KILLS — this is the one that echoes)
    // ====================================================================
   [Header("Lethal Impact Echo (Heavy Hit)")]
    [Range(0f, 1f)] public float lethalImpactVolume = 0.7f;
    [Range(0f, 1f)] public float lethalEchoDryMix   = 0.85f;
    [Range(0f, 1f)] public float lethalEchoWetMix   = 0.55f;
    public float lethalEchoDelayMs        = 280f;
    [Range(0f, 1f)] public float lethalEchoDecayRatio = 0.7f;
    public float lethalImpactReverbDecayTime = 3.5f;
    public float lethalImpactReverbLevel     = 700f;

    [Tooltip("How long the echo source stays alive so the tail can decay. " +
            "Must be > (lethalEchoDelayMs * 6 / 1000) + lethalImpactReverbDecayTime.")]
    public float lethalTailDuration = 4.0f;    // ← NEW
    private AudioClip silentLethalPad;

    [Header("Layer Setup")]
    public LayerMask playerLayerMask;

    [Header("SOULKNOCKED UI Overlay")]
    public Image soulKnockedImage;
    public float textPunchSpeed = 15f;

    [Header("Trajectory Line")]
    public LineRenderer trajectoryLine;

    [Header("Timing Settings")]
    public float freezeDurationRealtime = 0.65f;
    public float freezeTimeScale = 0.001f;

    [Header("Debug System")]
    public bool enableGKeyDebug = true;

    // Runtime State
    private bool isExecutingFatalBlow = false;
    private bool isDebugToggled = false;
    private GameObject spawnedSkullInstance;
    private Dictionary<Renderer, Material[]> originalMaterialCache = new Dictionary<Renderer, Material[]>();

    // Dedicated Audio Components
    private AudioSource audioSourceWhite;
    private AudioEchoFilter whiteEchoFilter;
    private AudioReverbFilter whiteReverbFilter;

    private AudioSource audioSourceLethalImpact;
    private AudioEchoFilter lethalEchoFilter;
    private AudioReverbFilter lethalReverbFilter;

    private Camera mainCam;
    private CameraClearFlags originalClearFlags;
    private Color originalBackgroundColor;
    private int originalCullingMask;
    private Vector3 originalCamPos;
    private Quaternion originalCamRot;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);

        InitializeAudioComponents();
        InitializeSkullInstance();
        HideAllVisualOverlays();
    }

    private void InitializeAudioComponents()
    {

        // --- White frame source (echo + reverb) ---
        GameObject audioObjWhite = new GameObject("LethalityAudio_White");
        audioObjWhite.transform.SetParent(transform);
        audioSourceWhite = audioObjWhite.AddComponent<AudioSource>();
        audioSourceWhite.playOnAwake = false;
        audioSourceWhite.spatialBlend = 0f;
        audioSourceWhite.volume = whiteFrameVolume;

        whiteEchoFilter = audioObjWhite.AddComponent<AudioEchoFilter>();
        whiteEchoFilter.dryMix = whiteEchoDryMix;
        whiteEchoFilter.wetMix = whiteEchoWetMix;
        whiteEchoFilter.delay = whiteEchoDelayMs;
        whiteEchoFilter.decayRatio = whiteEchoDecayRatio;

        whiteReverbFilter = audioObjWhite.AddComponent<AudioReverbFilter>();
        ApplyReverbUser(whiteReverbFilter, whiteReverbDecayTime, whiteReverbLevel);

        // --- Lethal impact source (echo + reverb, THIS is the one you care about) ---
        GameObject audioObjLethal = new GameObject("LethalityAudio_LethalImpact");
        audioObjLethal.transform.SetParent(transform);
        audioSourceLethalImpact = audioObjLethal.AddComponent<AudioSource>();
        audioSourceLethalImpact.playOnAwake = false;
        audioSourceLethalImpact.spatialBlend = 0f;
        audioSourceLethalImpact.volume = lethalImpactVolume;

        lethalEchoFilter = audioObjLethal.AddComponent<AudioEchoFilter>();
        lethalEchoFilter.dryMix = lethalEchoDryMix;
        lethalEchoFilter.wetMix = lethalEchoWetMix;
        lethalEchoFilter.delay = lethalEchoDelayMs;
        lethalEchoFilter.decayRatio = lethalEchoDecayRatio;

        lethalReverbFilter = audioObjLethal.AddComponent<AudioReverbFilter>();
        ApplyReverbUser(lethalReverbFilter, lethalImpactReverbDecayTime, lethalImpactReverbLevel);
        // Silent pad — keeps the filter graph alive so the tail never gets cut
        int sr  = AudioSettings.outputSampleRate;
        int len = Mathf.Max(1, (int)(lethalTailDuration * sr));
        silentLethalPad = AudioClip.Create("SilentLethalPad", len, 1, sr, false);
    }

    /// <summary>
    /// CRITICAL: reverbPreset MUST be User, otherwise decayTime/reverbLevel setters silently no-op.
    /// </summary>
    private void ApplyReverbUser(AudioReverbFilter filter, float decaySeconds, float levelmB)
    {
        filter.reverbPreset  = AudioReverbPreset.User;
        filter.decayTime     = decaySeconds;
        filter.reverbLevel   = levelmB;
        filter.room          = 0f;      // 0 mB = full reverb tail
        filter.roomHF        = -2000f;  // dampen harsh highs (cavern feel)
        filter.decayHFRatio  = 0.5f;
        filter.diffusion     = 100f;
        filter.density       = 100f;
        filter.reverbDelay   = 0.05f;
    }

    private void InitializeSkullInstance()
    {
        if (deathDestinationMarker == null) return;

        if (deathDestinationMarker.scene.IsValid())
        {
            spawnedSkullInstance = deathDestinationMarker;
        }
        else
        {
            spawnedSkullInstance = Instantiate(deathDestinationMarker);
            spawnedSkullInstance.name = "Spawned_DeathDestination_Skull";
            DontDestroyOnLoad(spawnedSkullInstance);
        }

        spawnedSkullInstance.SetActive(false);
    }

    private void Update()
    {
        if (!enableGKeyDebug) return;
        bool gPressed = Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame;
        if (gPressed) ToggleDebugImpactFrame();
    }

    public void ToggleDebugImpactFrame()
    {
        isDebugToggled = !isDebugToggled;

        if (isDebugToggled)
        {
            Debug.Log("<color=yellow>[FATAL BLOW DEBUG] 'G' -> LOCKING AUDIO & FREEZE TEST</color>");

            PlayerController[] players = GameObject.FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
            GameObject debugAttacker = players.Length > 0 ? players[0].gameObject : null;
            GameObject debugVictim = players.Length > 1 ? players[1].gameObject : debugAttacker;

            if (debugAttacker == null) return;

            Vector3 impactPoint = debugVictim.transform.position + Vector3.up * 1f;
            Vector3 killPoint = debugVictim.transform.position + Vector3.up * 12f + debugAttacker.transform.forward * 6f;

            PrepareCameraAndScene(debugVictim.transform.position, killPoint);

            Time.timeScale = 0.0001f;

            ApplyImpactMaterial(debugAttacker, attackerImpactMaterial);
            ApplyImpactMaterial(debugVictim, victimImpactMaterial);

            SetupSkullMarker(killPoint, debugVictim.transform.position);

            if (trajectoryLine != null)
            {
                trajectoryLine.enabled = true;
                trajectoryLine.positionCount = 2;
                trajectoryLine.SetPosition(0, impactPoint);
                trajectoryLine.SetPosition(1, killPoint);
            }

            if (soulKnockedImage != null)
            {
                soulKnockedImage.gameObject.SetActive(true);
                soulKnockedImage.transform.localScale = Vector3.one;
            }

            if (lethalityWhiteFrameSFX != null)
            {
                audioSourceWhite.volume = whiteFrameVolume;
                audioSourceWhite.clip = lethalityWhiteFrameSFX;
                audioSourceWhite.Play();
            }
        }
        else
        {
            Debug.Log("<color=green>[FATAL BLOW DEBUG] 'G' -> UNLOCKING DEBUG FREEZE</color>");
            EndFatalBlowVisuals();
        }
    }

    /// <summary>
    /// NEW signature: passes the heavy impact clip so the manager can play it WITH echo.
    /// </summary>
    public void TriggerFatalBlowSequence(
        GameObject attacker,
        GameObject victim,
        Vector3 impactPoint,
        Vector3 killPoint,
        AudioClip lethalImpactClip,
        System.Action onFreezeComplete)
    {
        if (isExecutingFatalBlow) return;
        StartCoroutine(FatalBlowCoroutine(attacker, victim, impactPoint, killPoint, lethalImpactClip, onFreezeComplete));
    }

    private IEnumerator FatalBlowCoroutine(
        GameObject attacker,
        GameObject victim,
        Vector3 impactPoint,
        Vector3 killPoint,
        AudioClip lethalImpactClip,
        System.Action onFreezeComplete)
    {
        isExecutingFatalBlow = true;
        originalMaterialCache.Clear();

        PrepareCameraAndScene(victim.transform.position, killPoint);

        Time.timeScale = freezeTimeScale;

        HideAllVisualOverlays();

        // =====================================================================
        // LETHAL IMPACT WITH ECHO — plays FIRST, tail rings through everything.
        // Note: AudioSource is unaffected by Time.timeScale, so the echo/reverb
        // will continue through the freeze AND the black/white phases.
        // =====================================================================
        if (lethalImpactClip != null && audioSourceLethalImpact != null)
        {
            lethalEchoFilter.dryMix     = lethalEchoDryMix;
            lethalEchoFilter.wetMix     = lethalEchoWetMix;
            lethalEchoFilter.delay      = lethalEchoDelayMs;
            lethalEchoFilter.decayRatio = lethalEchoDecayRatio;

            ApplyReverbUser(lethalReverbFilter, lethalImpactReverbDecayTime, lethalImpactReverbLevel);

            audioSourceLethalImpact.volume = lethalImpactVolume;

            // Stop the previous run cleanly, then:
            audioSourceLethalImpact.Stop();

            // Pad keeps the source alive for lethalTailDuration.
            audioSourceLethalImpact.clip = silentLethalPad;
            audioSourceLethalImpact.Play();

            // Impact overlay — filters process this on top of the silent pad.
            audioSourceLethalImpact.PlayOneShot(lethalImpactClip);
        }
        // =====================================================================
        // PHASE 1: STENCIL FLASH + BLACK FRAME AUDIO
        // =====================================================================
        if (mainCam != null) mainCam.backgroundColor = Color.black;

        ApplyImpactMaterial(attacker, flashAttackerMaterial != null ? flashAttackerMaterial : attackerImpactMaterial);
        ApplyImpactMaterial(victim, flashVictimMaterial != null ? flashVictimMaterial : victimImpactMaterial);


        for (int i = 0; i < flashFrameCount; i++)
            yield return null;

        // =====================================================================
        // PHASE 2: MAIN FREEZE + WHITE FRAME AUDIO
        // =====================================================================
        if (mainCam != null) mainCam.backgroundColor = Color.white;

        ApplyImpactMaterial(attacker, attackerImpactMaterial);
        ApplyImpactMaterial(victim, victimImpactMaterial);

        SetupSkullMarker(killPoint, victim.transform.position);

        if (trajectoryLine != null)
        {
            trajectoryLine.enabled = true;
            trajectoryLine.positionCount = 2;
            trajectoryLine.SetPosition(0, impactPoint);
            trajectoryLine.SetPosition(1, killPoint);
        }

        if (soulKnockedImage != null)
        {
            soulKnockedImage.gameObject.SetActive(true);
            soulKnockedImage.transform.localScale = Vector3.one * 2.2f;
        }

        if (lethalityWhiteFrameSFX != null)
        {
            whiteEchoFilter.dryMix      = whiteEchoDryMix;
            whiteEchoFilter.wetMix      = whiteEchoWetMix;
            whiteEchoFilter.delay       = whiteEchoDelayMs;
            whiteEchoFilter.decayRatio  = whiteEchoDecayRatio;
            ApplyReverbUser(whiteReverbFilter, whiteReverbDecayTime, whiteReverbLevel);

            audioSourceWhite.volume = whiteFrameVolume;
            audioSourceWhite.clip   = lethalityWhiteFrameSFX;
            audioSourceWhite.Play();
        }

        if (ImpactPostProcessingManager.Instance != null)
            ImpactPostProcessingManager.Instance.TriggerImpactShock(22f);

        float elapsed = 0f;
        while (elapsed < freezeDurationRealtime)
        {
            elapsed += Time.unscaledDeltaTime;

            if (soulKnockedImage != null)
            {
                soulKnockedImage.transform.localScale = Vector3.Lerp(
                    soulKnockedImage.transform.localScale,
                    Vector3.one,
                    Time.unscaledDeltaTime * textPunchSpeed
                );
            }

            yield return null;
        }

        // =====================================================================
        // UNFREEZE — white SFX fades; lethal impact tail keeps ringing on its own
        // =====================================================================
        EndFatalBlowVisuals();

        StartCoroutine(FadeOutAudioSource(audioSourceWhite, whiteAudioFadeDuration));

        // Lethal impact intentionally NOT faded — let its echo/reverb tail decay naturally
        onFreezeComplete?.Invoke();
    }

    private IEnumerator FadeOutAudioSource(AudioSource source, float fadeDuration)
    {
        if (source == null || !source.isPlaying) yield break;

        float startVolume = source.volume;
        float elapsed = 0f;

        while (elapsed < fadeDuration)
        {
            elapsed += Time.deltaTime;
            source.volume = Mathf.Lerp(startVolume, 0f, elapsed / fadeDuration);
            yield return null;
        }

        source.Stop();
        source.volume = startVolume;
    }

    private void PrepareCameraAndScene(Vector3 victimPos, Vector3 killPoint)
    {
        if (TargetingCamera.Instance != null)
            TargetingCamera.Instance.enabled = false;

        mainCam = Camera.main;
        if (mainCam == null) return;

        originalClearFlags      = mainCam.clearFlags;
        originalBackgroundColor = mainCam.backgroundColor;
        originalCullingMask     = mainCam.cullingMask;

        originalCamPos = mainCam.transform.position;
        originalCamRot = mainCam.transform.rotation;

        mainCam.clearFlags = CameraClearFlags.SolidColor;

        if (playerLayerMask.value != 0)
            mainCam.cullingMask = playerLayerMask.value;

        Vector3 randomDir  = Random.onUnitSphere;
        Vector3 skullForward = (victimPos - killPoint).normalized;
        if (skullForward.sqrMagnitude < 0.001f) skullForward = Vector3.forward;

        if (restrictToFrontHemisphere && Vector3.Dot(randomDir, skullForward) < 0f)
            randomDir = Vector3.Reflect(randomDir, skullForward);

        if (restrictCameraAboveGround && randomDir.y < 0.15f)
        {
            randomDir.y = Mathf.Abs(randomDir.y) + 0.2f;
            randomDir.Normalize();
        }

        Vector3 camPositionOnSphere = killPoint + (randomDir * cameraSphereRadius);
        Vector3 midpoint = (killPoint + victimPos) * 0.5f;
        Vector3 lookDir = (midpoint - camPositionOnSphere).normalized;

        mainCam.transform.position = camPositionOnSphere;
        mainCam.transform.rotation = Quaternion.LookRotation(lookDir);
    }

    private void SetupSkullMarker(Vector3 spawnPosition, Vector3 targetToFace)
    {
        if (spawnedSkullInstance == null && deathDestinationMarker != null)
            InitializeSkullInstance();

        if (spawnedSkullInstance != null)
        {
            spawnedSkullInstance.transform.position   = spawnPosition;
            spawnedSkullInstance.transform.localScale = skullWorldScale;

            Vector3 lookDir = (targetToFace - spawnPosition).normalized;
            if (lookDir.sqrMagnitude > 0.001f)
                spawnedSkullInstance.transform.rotation = Quaternion.LookRotation(lookDir);

            Material targetSkullMat = skullImpactMaterial != null ? skullImpactMaterial : attackerImpactMaterial;
            ApplyImpactMaterial(spawnedSkullInstance, targetSkullMat);

            spawnedSkullInstance.SetActive(true);
        }
    }

    private void HideAllVisualOverlays()
    {
        if (soulKnockedImage != null) soulKnockedImage.gameObject.SetActive(false);
        if (trajectoryLine   != null) trajectoryLine.enabled = false;
        if (spawnedSkullInstance != null) spawnedSkullInstance.SetActive(false);
    }

    private void EndFatalBlowVisuals()
    {
        if (mainCam != null)
        {
            mainCam.clearFlags      = originalClearFlags;
            mainCam.backgroundColor = originalBackgroundColor;
            mainCam.cullingMask     = originalCullingMask;

            mainCam.transform.position = originalCamPos;
            mainCam.transform.rotation = originalCamRot;
        }

        if (TargetingCamera.Instance != null) TargetingCamera.Instance.enabled = true;
;

        HideAllVisualOverlays();
        RestoreOriginalMaterials();

        Time.timeScale      = 1.0f;
        isExecutingFatalBlow = false;
    }

    private int ApplyImpactMaterial(GameObject targetObj, Material impactMat)
    {
        if (targetObj == null || impactMat == null) return 0;

        Renderer[] renderers = targetObj.GetComponentsInChildren<Renderer>();
        foreach (Renderer rend in renderers)
        {
            if (!originalMaterialCache.ContainsKey(rend))
                originalMaterialCache[rend] = rend.sharedMaterials;

            Material[] overrideArray = new Material[rend.sharedMaterials.Length];
            for (int i = 0; i < overrideArray.Length; i++)
                overrideArray[i] = impactMat;
            rend.materials = overrideArray;
        }
        return renderers.Length;
    }

    private void RestoreOriginalMaterials()
    {
        foreach (var kvp in originalMaterialCache)
        {
            if (kvp.Key != null) kvp.Key.materials = kvp.Value;
        }
        originalMaterialCache.Clear();
    }
}