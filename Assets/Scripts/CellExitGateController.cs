using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class CellExitGateController : MonoBehaviour
{
    public static CellExitGateController Instance { get; private set; }

    [Header("Ready / Auto-Start Trigger")]
    [Tooltip("Automatically open the gate once players are ready (active for testing).")]
    public bool autoStartWhenReady = true;
    [Tooltip("Waits until the player finishes diving out of the CRT TV view into the cell before starting.")]
    public bool waitUntilPlayerEntersCell = true;
    [Tooltip("Delay in seconds after entering the cell before the alarm starts blinking and the gate lifts.")]
    public float autoStartDelay = 1.0f;

    [Header("Gate Movement")]
    [Tooltip("The gate block transform that will lift upward.")]
    public Transform gateTransform;
    [Tooltip("Empty GameObject marking the exact open position for the gate.")]
    public Transform gateOpenTarget;
    [Tooltip("How many seconds it takes the gate to reach the empty GameObject.")]
    public float gateLiftDuration = 4.5f;
    [Tooltip("Controls the gate's acceleration/deceleration curve (linear by default for heavy mechanical movement).")]
    public AnimationCurve gateLiftCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);

    [Header("Alarm Light (HDR Material Emission)")]
    [Tooltip("MeshRenderer of the alarm light above the door.")]
    public Renderer alarmLightRenderer;
    [Tooltip("Material slot index on the Renderer (usually 0).")]
    public int alarmMaterialIndex = 0;
    [Tooltip("Optional real Unity Light inside the alarm housing to sync color & intensity.")]
    public Light alarmPointLight;
    [ColorUsage(false, false)]
    public Color redAlarmColor = new Color(1f, 0.04f, 0.04f, 1f);
    [ColorUsage(false, false)]
    public Color greenClearColor = new Color(0.05f, 1f, 0.18f, 1f);
    [Tooltip("HDR Emission Intensity (EV stops, matching Unity's HDR Color Picker intensity slider).")]
    public float maxEmissionIntensity = 4.5f;
    [Tooltip("How many times per second the red alarm blinks while the gate is lifting.")]
    public float redBlinkFrequency = 3.5f;
    [Tooltip("True = sharp on/off blink between 0 and max; False = smooth pulse between 0 and max.")]
    public bool sharpBlink = true;

    [Header("Camera Shake During Gate Lift")]
    public bool enableCameraShake = true;
    [Tooltip("Strength of the camera shake while the gate is moving.")]
    public float cameraShakeIntensity = 0.08f;
    [Tooltip("Speed/rumble frequency of the camera shake.")]
    public float cameraShakeFrequency = 26f;

    [Header("Alarm & Gate Audio (Optional)")]
    public AudioSource alarmSfxSource;
    [Tooltip("Dedicated AudioSource for the looping gate motor/chain sound. Auto-created on the gate if left empty.")]
    public AudioSource gateSfxSource;
    public AudioClip alarmBuzzerLoopClip;
    public AudioClip gateLiftLoopClip;
    [Range(0f, 1.5f)]
    public float gateLiftLoopVolume = 1.0f;
    public AudioClip gateLockedOpenClip;

    [Header("Training HUD Cleanup")]
    [Tooltip("Drag your Training HUD Canvas or root GameObject(s) here so they disappear when entering BattleScene.")]
    public GameObject[] trainingHudObjects;
    [Tooltip("Also automatically finds and hides any active GameObject in BattleScene matching these names or tags.")]
    public string[] autoHideHudNamesOrTags = new[]
    {
        "TrainingHUD",
        "Training_HUD",
        "Training HUD",
        "TrainingCanvas",
        "TrainingUI"
    };

    [Header("White Plane Exit -> BattleScene")]
    [Tooltip("Name of the battle scene to load when a player touches the white plane.")]
    public string battleSceneName = "BattleScene";
    [Tooltip("Use NetworkManager.SceneManager when hosting/connected in Netcode.")]
    public bool useNetcodeSceneLoad = true;
    [Tooltip("Optional CanvasGroup for a full-screen pure white Image. Leave empty to auto-create a standalone overlay.")]
    public CanvasGroup whiteScreenOverlay;
    [Tooltip("How fast the screen flashes to pure white when touching the plane.")]
    public float whiteFadeInDuration = 0.45f;
    [Tooltip("Brief hold on pure white before loading BattleScene.")]
    public float whiteHoldBeforeLoad = 0.25f;
    [Tooltip("Smoothly fades out the white screen once BattleScene finishes loading.")]
    public bool fadeOutWhiteAfterSceneLoads = true;
    public float whiteFadeOutDuration = 0.65f;

    private Material _alarmMaterialInstance;
    private CellGateCameraShaker _activeCameraShaker;
    private bool _sequenceStarted;
    private bool _exitTriggered;

    private static readonly int EmissionColorID = Shader.PropertyToID("_EmissionColor");

    private void Awake()
    {
        Instance = this;

        if (alarmLightRenderer != null)
        {
            Material[] mats = alarmLightRenderer.materials;
            if (alarmMaterialIndex >= 0 && alarmMaterialIndex < mats.Length)
            {
                _alarmMaterialInstance = mats[alarmMaterialIndex];
                _alarmMaterialInstance.EnableKeyword("_EMISSION");
            }
        }

        EnsureGateAudioSource();
        SetAlarmVisualState(redAlarmColor, maxEmissionIntensity);

        if (whiteScreenOverlay != null)
        {
            whiteScreenOverlay.alpha = 0f;
            whiteScreenOverlay.blocksRaycasts = false;
            whiteScreenOverlay.gameObject.SetActive(false);
        }
    }

    private void EnsureGateAudioSource()
    {
        if (gateSfxSource != null) return;

        Transform parent = gateTransform != null ? gateTransform : transform;
        GameObject gateAudioGo = new GameObject("GateLift_LoopAudioSource");
        gateAudioGo.transform.SetParent(parent, false);
        gateSfxSource = gateAudioGo.AddComponent<AudioSource>();
        gateSfxSource.playOnAwake = false;

        // Match 3D spatialization & mixer routing from alarmSfxSource if one is assigned
        if (alarmSfxSource != null)
        {
            gateSfxSource.spatialBlend = alarmSfxSource.spatialBlend;
            gateSfxSource.minDistance = alarmSfxSource.minDistance;
            gateSfxSource.maxDistance = alarmSfxSource.maxDistance;
            gateSfxSource.rolloffMode = alarmSfxSource.rolloffMode;
            gateSfxSource.outputAudioMixerGroup = alarmSfxSource.outputAudioMixerGroup;
        }
    }

    private void Start()
    {
        if (autoStartWhenReady)
        {
            StartCoroutine(AutoTriggerWhenReadyRoutine());
        }
    }

    private IEnumerator AutoTriggerWhenReadyRoutine()
    {
        if (waitUntilPlayerEntersCell)
        {
            yield return null;
            while (RetroTVController.Instance != null && RetroTVController.Instance.IsTVActive)
            {
                yield return null;
            }
        }

        if (autoStartDelay > 0f)
        {
            yield return new WaitForSeconds(autoStartDelay);
        }

        TriggerCellExitSequence();
    }

    public void TriggerCellExitSequence()
    {
        if (_sequenceStarted) return;
        _sequenceStarted = true;
        StartCoroutine(OpenGateWithAlarmRoutine());
    }

    private IEnumerator OpenGateWithAlarmRoutine()
    {
        Vector3 startPos = gateTransform != null ? gateTransform.position : Vector3.zero;
        Vector3 targetPos = gateOpenTarget != null ? gateOpenTarget.position : startPos + Vector3.up * 4f;
        float duration = Mathf.Max(0.05f, gateLiftDuration);

        // Start looping red alarm buzzer
        if (alarmSfxSource != null && alarmBuzzerLoopClip != null)
        {
            alarmSfxSource.clip = alarmBuzzerLoopClip;
            alarmSfxSource.loop = true;
            alarmSfxSource.Play();
        }

        // Start looping gate lift motor/chain audio until the gate reaches gateOpenTarget
        EnsureGateAudioSource();
        if (gateSfxSource != null && gateLiftLoopClip != null)
        {
            gateSfxSource.clip = gateLiftLoopClip;
            gateSfxSource.volume = gateLiftLoopVolume;
            gateSfxSource.loop = true;
            gateSfxSource.Play();
        }

        if (enableCameraShake)
        {
            AttachCameraShaker();
            if (_activeCameraShaker != null)
                _activeCameraShaker.SetShake(cameraShakeIntensity, cameraShakeFrequency);
        }

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float linearT = Mathf.Clamp01(elapsed / duration);
            float curvedT = gateLiftCurve != null ? gateLiftCurve.Evaluate(linearT) : linearT;

            if (gateTransform != null)
            {
                gateTransform.position = Vector3.LerpUnclamped(startPos, targetPos, curvedT);
            }

            float blinkFactor = sharpBlink
                ? (Mathf.Sin(elapsed * redBlinkFrequency * Mathf.PI * 2f) >= 0f ? 1f : 0f)
                : (0.5f + 0.5f * Mathf.Sin(elapsed * redBlinkFrequency * Mathf.PI * 2f));

            SetAlarmVisualState(redAlarmColor, maxEmissionIntensity * blinkFactor);

            yield return null;
        }

        // Snap gate cleanly to final open position
        if (gateTransform != null)
            gateTransform.position = targetPos;

        // Stop camera shake
        if (_activeCameraShaker != null)
            _activeCameraShaker.SetShake(0f, 0f);

        // Stop looping gate lift noise immediately upon arrival
        if (gateSfxSource != null)
        {
            if (gateSfxSource.isPlaying && gateSfxSource.clip == gateLiftLoopClip)
                gateSfxSource.Stop();

            gateSfxSource.loop = false;

            if (gateLockedOpenClip != null)
                gateSfxSource.PlayOneShot(gateLockedOpenClip);
        }
        else if (alarmSfxSource != null && gateLockedOpenClip != null)
        {
            alarmSfxSource.PlayOneShot(gateLockedOpenClip);
        }

        // Stop looping alarm buzzer
        if (alarmSfxSource != null && alarmSfxSource.isPlaying && alarmSfxSource.clip == alarmBuzzerLoopClip)
        {
            alarmSfxSource.Stop();
            alarmSfxSource.loop = false;
        }

        // Set alarm light constantly GREEN at max HDR emission intensity
        SetAlarmVisualState(greenClearColor, maxEmissionIntensity);
    }

    public void TriggerWhiteOutAndLoadBattleScene()
    {
        if (_exitTriggered) return;
        _exitTriggered = true;

        CanvasGroup standaloneWhiteOverlay = CreateStandaloneWhiteOverlay();
        WhiteScreenTransitionRunner runner = standaloneWhiteOverlay.gameObject.AddComponent<WhiteScreenTransitionRunner>();
        runner.BeginTransition(
            standaloneWhiteOverlay,
            battleSceneName,
            useNetcodeSceneLoad,
            whiteFadeInDuration,
            whiteHoldBeforeLoad,
            fadeOutWhiteAfterSceneLoads,
            whiteFadeOutDuration,
            trainingHudObjects,
            autoHideHudNamesOrTags
        );
    }

    private CanvasGroup CreateStandaloneWhiteOverlay()
    {
        if (whiteScreenOverlay != null)
        {
            whiteScreenOverlay.gameObject.SetActive(false);
        }

        GameObject canvasGo = new GameObject("CellExit_WhiteOutCanvas");
        Canvas canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000;
        canvasGo.AddComponent<CanvasScaler>();

        CanvasGroup group = canvasGo.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = true;

        GameObject imgGo = new GameObject("FullWhiteImage");
        imgGo.transform.SetParent(canvasGo.transform, false);
        Image img = imgGo.AddComponent<Image>();
        img.color = Color.white;
        img.raycastTarget = false;

        RectTransform rt = img.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        DontDestroyOnLoad(canvasGo);
        return group;
    }

    private void SetAlarmVisualState(Color baseColor, float intensityEV)
    {
        if (_alarmMaterialInstance != null)
        {
            float linearMultiplier = intensityEV <= 0.001f ? 0f : Mathf.Pow(2f, intensityEV);
            Color hdrEmission = baseColor.linear * linearMultiplier;
            _alarmMaterialInstance.SetColor(EmissionColorID, hdrEmission);
        }

        if (alarmPointLight != null)
        {
            alarmPointLight.color = baseColor;
            alarmPointLight.intensity = Mathf.Max(0f, intensityEV * 0.8f);
            alarmPointLight.enabled = intensityEV > 0.01f;
        }
    }

    private void AttachCameraShaker()
    {
        Camera targetCam = Camera.main;
        if (targetCam == null) return;

        _activeCameraShaker = targetCam.GetComponent<CellGateCameraShaker>();
        if (_activeCameraShaker == null)
            _activeCameraShaker = targetCam.gameObject.AddComponent<CellGateCameraShaker>();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;

        if (_activeCameraShaker != null)
            _activeCameraShaker.SetShake(0f, 0f);

        if (_alarmMaterialInstance != null)
            Destroy(_alarmMaterialInstance);
    }
}

public class WhiteScreenTransitionRunner : MonoBehaviour
{
    public void BeginTransition(
        CanvasGroup whiteOverlay,
        string battleSceneName,
        bool useNetcodeSceneLoad,
        float fadeInDuration,
        float holdBeforeLoad,
        bool fadeOutAfterLoad,
        float fadeOutDuration,
        GameObject[] explicitTrainingHuds,
        string[] autoHideNamesOrTags)
    {
        StartCoroutine(TransitionRoutine(
            whiteOverlay,
            battleSceneName,
            useNetcodeSceneLoad,
            fadeInDuration,
            holdBeforeLoad,
            fadeOutAfterLoad,
            fadeOutDuration,
            explicitTrainingHuds,
            autoHideNamesOrTags
        ));
    }

    private IEnumerator TransitionRoutine(
        CanvasGroup whiteOverlay,
        string battleSceneName,
        bool useNetcodeSceneLoad,
        float fadeInDuration,
        float holdBeforeLoad,
        bool fadeOutAfterLoad,
        float fadeOutDuration,
        GameObject[] explicitTrainingHuds,
        string[] autoHideNamesOrTags)
    {
        float fadeInTime = Mathf.Max(0.05f, fadeInDuration);
        float elapsed = 0f;
        while (elapsed < fadeInTime)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / fadeInTime);
            whiteOverlay.alpha = t * t;
            yield return null;
        }
        whiteOverlay.alpha = 1f;

        HideTrainingHuds(explicitTrainingHuds, autoHideNamesOrTags);

        if (holdBeforeLoad > 0f)
            yield return new WaitForSecondsRealtime(holdBeforeLoad);

        if (RetroTVController.Instance != null && RetroTVController.Instance.IsTVActive)
            RetroTVController.Instance.DeactivateTVMode();

        if (useNetcodeSceneLoad && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
        {
            if (NetworkManager.Singleton.IsServer)
            {
                bool loadDone = false;
                void OnNetcodeLoaded(string sceneName, LoadSceneMode mode, List<ulong> completed, List<ulong> timedOut)
                {
                    if (sceneName == battleSceneName)
                        loadDone = true;
                }

                NetworkManager.Singleton.SceneManager.OnLoadEventCompleted += OnNetcodeLoaded;
                NetworkManager.Singleton.SceneManager.LoadScene(battleSceneName, LoadSceneMode.Single);

                while (!loadDone)
                    yield return null;

                NetworkManager.Singleton.SceneManager.OnLoadEventCompleted -= OnNetcodeLoaded;
            }
            else
            {
                while (SceneManager.GetActiveScene().name != battleSceneName)
                    yield return null;
            }
        }
        else
        {
            AsyncOperation asyncLoad = SceneManager.LoadSceneAsync(battleSceneName, LoadSceneMode.Single);
            if (asyncLoad != null)
            {
                while (!asyncLoad.isDone)
                    yield return null;
            }
        }

        yield return null;
        HideTrainingHuds(explicitTrainingHuds, autoHideNamesOrTags);

        whiteOverlay.blocksRaycasts = false;
        if (fadeOutAfterLoad)
        {
            float fadeOutTime = Mathf.Max(0.05f, fadeOutDuration);
            float outElapsed = 0f;
            while (outElapsed < fadeOutTime)
            {
                outElapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(outElapsed / fadeOutTime);
                whiteOverlay.alpha = 1f - t;
                yield return null;
            }
        }

        whiteOverlay.alpha = 0f;
        Destroy(gameObject);
    }

    private static void HideTrainingHuds(GameObject[] explicitHuds, string[] namesOrTags)
    {
        if (explicitHuds != null)
        {
            for (int i = 0; i < explicitHuds.Length; i++)
            {
                if (explicitHuds[i] != null)
                    explicitHuds[i].SetActive(false);
            }
        }

        if (namesOrTags == null || namesOrTags.Length == 0) return;

        Transform[] allTransforms = FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < allTransforms.Length; i++)
        {
            GameObject go = allTransforms[i].gameObject;
            if (go == null || !go.activeInHierarchy) continue;

            for (int j = 0; j < namesOrTags.Length; j++)
            {
                string key = namesOrTags[j];
                if (string.IsNullOrWhiteSpace(key)) continue;

                if (string.Equals(go.name, key, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(go.tag, key, StringComparison.OrdinalIgnoreCase))
                {
                    go.SetActive(false);
                    break;
                }
            }
        }
    }
}

[DefaultExecutionOrder(200)]
public class CellGateCameraShaker : MonoBehaviour
{
    private float _intensity;
    private float _frequency;
    private float _seed;

    private void Awake()
    {
        _seed = UnityEngine.Random.Range(0f, 100f);
    }

    public void SetShake(float intensity, float frequency)
    {
        _intensity = Mathf.Max(0f, intensity);
        _frequency = Mathf.Max(0f, frequency);
    }

    private void LateUpdate()
    {
        if (_intensity <= 0.0001f) return;

        float t = Time.time * _frequency;
        float offsetX = (Mathf.PerlinNoise(_seed, t) * 2f - 1f) * _intensity;
        float offsetY = (Mathf.PerlinNoise(_seed + 31.7f, t) * 2f - 1f) * _intensity;
        float offsetZ = (Mathf.PerlinNoise(_seed + 73.1f, t) * 2f - 1f) * (_intensity * 0.5f);

        transform.position += transform.TransformDirection(new Vector3(offsetX, offsetY, offsetZ));
    }
}