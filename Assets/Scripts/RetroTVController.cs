using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using TMPro;

public class RetroTVController : MonoBehaviour
{
    public static RetroTVController Instance { get; private set; }

    [Header("Persistence")]
    [Tooltip("Keep this RetroTVSystem alive across every scene (MainMenu, Lobby, BattleScene, etc.).")]
    public bool persistAcrossScenes = true;

    [Header("3D Camera & TV Screen Display")]
    [Tooltip("Automatically binds to Camera.main whenever a new scene loads.")]
    public Camera tvCamera;
    [Tooltip("Full-screen black Image behind the 4:3 TV screen.")]
    public GameObject tvBlackCasingBackdrop;
    [Tooltip("RawImage displaying the live CRT feed using the UI/Soulknocked_CRTVHS material.")]
    public RawImage tvScreenRawImage;
    public Material crtVhsMaterial;

    [Header("Distorted TV UI Camera & Canvas")]
    [Tooltip("Dedicated UI Camera that renders TV_UI_Canvas into the CRT shader.")]
    public Camera tvUiCamera;
    [Tooltip("Canvas holding all TV overlays, loading screen, and diegetic prompts (Screen Space - Camera).")]
    public Canvas tvUiCanvas;
    public int uiRenderWidth = 960;
    public int uiRenderHeight = 720;

    [Header("Retro Resolution & Aspect Ratio")]
    public int crtWidth = 1280;
    public int crtHeight = 960;
    public bool enforce4x3Aspect = true;

    [Header("TV Loading Screen (Inside TV View)")]
    [Tooltip("Root panel inside TV_UI_Canvas containing the loading image, loading text, and spinning icon.")]
    public GameObject loadingScreenRoot;
    public Image loadingFeatureImage;
    public TextMeshProUGUI loadingText;
    public string loadingBaseWord = "loading";
    [Tooltip("Seconds between 'loading.', 'loading..', and 'loading...' steps.")]
    public float loadingDotInterval = 0.38f;
    [Tooltip("Image next to the loading text that rotates continuously.")]
    public RectTransform loadingSpinnerImage;
    [Tooltip("Rotation speed in degrees per second (negative = clockwise).")]
    public float spinnerRotationSpeed = -220f;

    [Header("MainMenu Zoom-Out -> Static/Black -> Loading Timing")]
    public float zoomOutFromSceneDuration = 0.90f;
    public float staticToBlackDuration = 0.45f;
    public float blackHoldDuration = 0.20f;
    public float relitDuration = 0.35f;
    public float minimumLoadingDuration = 1.6f;
    public float postSwitchHoldBeforeDive = 0.40f;
    public float defaultDiveDuration = 0.75f;

    [Header("Diegetic CRT Prompts (Non-Clickable)")]
    [Tooltip("Root object inside TV_UI_Canvas holding both the PRESS ENTER and bottom-right A/D prompts.")]
    public GameObject cctvControlsRoot;
    [Tooltip("CanvasGroup holding the 'PRESS ENTER' text + Enter key icon.")]
    public CanvasGroup enterPromptGroup;
    public TextMeshProUGUI enterPromptText;
    public Image enterKeyImage;
    public string enterPromptLabel = "PRESS ENTER";
    [Tooltip("Seconds per on/off blink phase for the PRESS ENTER prompt.")]
    public float enterFlickerInterval = 0.55f;
    [Tooltip("True = sharp 90s arcade on/off blink; False = smooth CRT phosphor pulse.")]
    public bool crispArcadeBlink = true;

    [Header("Bottom-Right Channel Switch Prompt (A / D)")]
    [Tooltip("CanvasGroup anchored to the bottom-right corner of TV_UI_Canvas.")]
    public CanvasGroup channelSwitchPromptGroup;
    public Image prevKeyImage;
    public Image nextKeyImage;
    public TextMeshProUGUI channelSwitchLabelText;
    public string channelSwitchLabel = "SWITCH CH";
    public Color keyIdleColor = new Color(0.85f, 0.95f, 0.85f, 0.92f);
    public Color keyPressedFlashColor = new Color(0.35f, 1.0f, 0.45f, 1.0f);

    [HideInInspector] public Button prevChannelButton;
    [HideInInspector] public Button nextChannelButton;
    [HideInInspector] public Button selectFighterButton;

    public event Action OnPrevChannelInput;
    public event Action OnNextChannelInput;
    public event Action OnSelectFighterInput;

    [Header("TV Audio")]
    public AudioSource tvStaticHumSource;
    [Range(0f, 1f)]
    
    public float staticHumMaxVolume = 0.45f;
    [Tooltip("Extra static hiss volume added when a character's vhsInterferenceLevel approaches 1.0.")]
    [Range(0f, 0.5f)]
    public float interferenceStaticBoost = 0.25f;
    public AudioSource tvSfxSource;
    public AudioClip tvPowerOnClip;
    public AudioClip tvPowerOffClip;
    public AudioClip channelSwitchStaticClip;

    [Header("TV Button & Confirm SFX")]
    [Tooltip("Sound played when pressing A / D (or Left / Right arrows) to switch channels. Auto-generates a TV click if left empty.")]
    public AudioClip channelButtonPressClip;
    [Range(0f, 1.5f)]
    public float channelButtonVolume = 0.95f;
    [Tooltip("Slight random pitch variation so rapid channel flipping sounds organic.")]
    [Range(0f, 0.2f)]
    public float channelButtonPitchJitter = 0.05f;
    [Tooltip("Sound played when pressing Enter to select a fighter and dive into the TV. Auto-generates a retro confirm sound if left empty.")]
    public AudioClip enterConfirmClip;
    [Range(0f, 1.5f)]
    public float enterConfirmVolume = 1.0f;

    [Header("Retro TV Speaker Audio Filter")]
    public bool enableRetroTVSpeakerFilter = true;
    [Range(100f, 600f)]
    public float tvSpeakerHighPassHz = 280f;
    [Range(1800f, 6000f)]
    public float tvSpeakerLowPassHz = 3300f;
    [Range(1f, 3f)]
    public float tvSpeakerConeResonance = 1.25f;
    [Range(0f, 0.4f)]
    public float tvSpeakerAnalogGrit = 0.10f;
    [Range(0f, 0.4f)]
    public float tvSpeakerCabinetEchoWet = 0.14f;
    public bool bypassFilterOnTVShellSounds = true;

    [Header("Top-Right Classic TV OSD (Green Phosphor)")]
    public CanvasGroup topRightOsdGroup;
    public TextMeshProUGUI osdChannelText;
    public TextMeshProUGUI osdInputSourceText;
    public float osdVisibleSeconds = 3.5f;

    [Header("Top-Left VHS Tape Overlay")]
    public GameObject vhsOverlayRoot;
    public TextMeshProUGUI vhsPlayStateText;
    public TextMeshProUGUI vhsTapeCounterText;
    public TextMeshProUGUI vhsDateStampText;
    public GameObject vhsRecDot;
    public bool useRealSystemDateTime = true;
    public bool use24HourClock = true;
    public string fallbackDateLabel = "NOV 28 1998";

    [Header("Bottom SkyTV / Cablevision EPG Banner (Auto-Hides)")]
    public CanvasGroup cableBannerGroup;
    public TextMeshProUGUI bannerChannelBadgeText;
    public TextMeshProUGUI bannerFighterNameText;
    public TextMeshProUGUI bannerArchetypeText;
    public TextMeshProUGUI bannerNowPlayingText;
    public TextMeshProUGUI bannerNextUpText;
    public TextMeshProUGUI bannerClockText;
    public float bannerVisibleSeconds = 4.0f;
    public float bannerFadeDuration = 0.35f;

    [Header("VHS & Channel Glitch Tuning")]
    public float staticBurstDecayTime = 0.32f;
    public float rollDecayTime = 0.25f;

    private RenderTexture _crtRenderTexture;
    private RenderTexture _uiRenderTexture;
    private Material _runtimeMaterial;
    private AspectRatioFitter _aspectFitter;
    private Image _backdropImage;
    private Camera _display1KeepAliveCamera;
    private AudioClip _generatedButtonClickClip;
    private AudioClip _generatedEnterConfirmClip;
    private Coroutine _glitchRoutine;
    private Coroutine _osdFadeRoutine;
    private Coroutine _bannerFadeRoutine;
    private Coroutine _transitionRoutine;
    private float _vhsTapeSeconds;
    private int _lastDisplayedSecond = -1;
    private float _loadingDotTimer;
    private int _loadingDotCount = 1;
    private bool _isTVActive;
    private bool _isLoadingScreenActive;
    private bool _blockWorldFeedDuringLoading;
    private bool _isDivingToGameplay;
    private float _currentFrameScale = 1f;
    private float _currentCrtBlend;
    private float _currentChannelInterference;
    private float _prevKeyFlashTimer;
    private float _nextKeyFlashTimer;
    private CharacterData _pendingChannelData;

    private GameObject _boundListenerObject;
    private AudioHighPassFilter _tvHighPass;
    private AudioLowPassFilter _tvLowPass;
    private AudioDistortionFilter _tvDistortion;
    private AudioEchoFilter _tvCabinetEcho;

    private static readonly int BlendAmountID = Shader.PropertyToID("_BlendAmount");
    private static readonly int PowerOnBeamID = Shader.PropertyToID("_PowerOnBeam");
    private static readonly int StaticBurstID = Shader.PropertyToID("_StaticBurst");
    private static readonly int VerticalRollID = Shader.PropertyToID("_VerticalRoll");
    private static readonly int TrackingIntensityID = Shader.PropertyToID("_VHSTrackingIntensity");
    private static readonly int UITexID = Shader.PropertyToID("_UITex");
    private static readonly int HasUITexID = Shader.PropertyToID("_HasUITex");

    public float CurrentFrameScale => _currentFrameScale;
    public bool IsTVActive => _isTVActive;
    public bool IsTransitioningScene => _transitionRoutine != null;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        if (persistAcrossScenes)
            DontDestroyOnLoad(gameObject);

        InitializeBuffersAndUI();
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void InitializeBuffersAndUI()
    {
        BindSceneCamera();

        _crtRenderTexture = new RenderTexture(crtWidth, crtHeight, 24, RenderTextureFormat.ARGB32);
        _crtRenderTexture.filterMode = FilterMode.Bilinear;
        _crtRenderTexture.Create();
        ClearRenderTextureToBlack();

        if (tvUiCamera != null)
        {
            _uiRenderTexture = new RenderTexture(uiRenderWidth, uiRenderHeight, 24, RenderTextureFormat.ARGB32);
            _uiRenderTexture.filterMode = FilterMode.Bilinear;
            _uiRenderTexture.Create();

            tvUiCamera.clearFlags = CameraClearFlags.SolidColor;
            tvUiCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            tvUiCamera.targetTexture = _uiRenderTexture;
        }

        if (crtVhsMaterial != null)
        {
            _runtimeMaterial = new Material(crtVhsMaterial);
            _runtimeMaterial.SetFloat(PowerOnBeamID, 1f);
            if (_uiRenderTexture != null)
            {
                _runtimeMaterial.SetTexture(UITexID, _uiRenderTexture);
                _runtimeMaterial.SetFloat(HasUITexID, 1f);
            }

            if (tvScreenRawImage != null)
            {
                tvScreenRawImage.material = _runtimeMaterial;
                tvScreenRawImage.texture = _crtRenderTexture;
                tvScreenRawImage.raycastTarget = false;
            }
        }

        if (enforce4x3Aspect && tvScreenRawImage != null)
        {
            _aspectFitter = tvScreenRawImage.GetComponent<AspectRatioFitter>();
            if (_aspectFitter == null)
                _aspectFitter = tvScreenRawImage.gameObject.AddComponent<AspectRatioFitter>();

            _aspectFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            _aspectFitter.aspectRatio = 4f / 3f;
        }

        if (tvBlackCasingBackdrop != null)
            _backdropImage = tvBlackCasingBackdrop.GetComponent<Image>();

        InitializeTVAudio();
        SetupDiegeticPrompts();

        if (loadingScreenRoot != null)
            loadingScreenRoot.SetActive(false);

        GameObject dummyCamGo = new GameObject("TV_Display1_OutputCamera");
        dummyCamGo.transform.SetParent(transform, false);
        _display1KeepAliveCamera = dummyCamGo.AddComponent<Camera>();
        _display1KeepAliveCamera.cullingMask = 0;
        _display1KeepAliveCamera.clearFlags = CameraClearFlags.SolidColor;
        _display1KeepAliveCamera.backgroundColor = Color.black;
        _display1KeepAliveCamera.depth = -100f;
        _display1KeepAliveCamera.targetTexture = null;
        _display1KeepAliveCamera.enabled = false;

        DeactivateTVMode();
    }

    private void InitializeTVAudio()
    {
        if (tvSfxSource == null)
        {
            GameObject sfxGo = new GameObject("TV_Shell_SFX_Source");
            sfxGo.transform.SetParent(transform, false);
            tvSfxSource = sfxGo.AddComponent<AudioSource>();
            tvSfxSource.playOnAwake = false;
            tvSfxSource.spatialBlend = 0f;
        }

        tvSfxSource.bypassListenerEffects = bypassFilterOnTVShellSounds;

        if (channelButtonPressClip == null)
        {
            _generatedButtonClickClip = CreateProceduralTVButtonClickClip();
            channelButtonPressClip = _generatedButtonClickClip;
        }

        if (enterConfirmClip == null)
        {
            _generatedEnterConfirmClip = CreateProceduralEnterConfirmClip();
            enterConfirmClip = _generatedEnterConfirmClip;
        }
    }

    private void PlayTVShellSfx(AudioClip clip, float volume = 1f, float pitchJitter = 0f)
    {
        if (tvSfxSource == null || clip == null) return;

        tvSfxSource.pitch = pitchJitter > 0.0001f
            ? 1f + UnityEngine.Random.Range(-pitchJitter, pitchJitter)
            : 1f;

        tvSfxSource.PlayOneShot(clip, Mathf.Max(0f, volume));
    }

    private void SetupDiegeticPrompts()
    {
        if (enterPromptText != null)
        {
            enterPromptText.text = enterPromptLabel;
            enterPromptText.raycastTarget = false;
        }

        if (channelSwitchLabelText != null)
        {
            channelSwitchLabelText.text = channelSwitchLabel;
            channelSwitchLabelText.raycastTarget = false;
        }

        if (enterKeyImage != null)
        {
            enterKeyImage.raycastTarget = false;
            if (enterKeyImage.sprite == null)
                enterKeyImage.sprite = CreateKeycapSprite("ENTER");
        }

        if (prevKeyImage != null)
        {
            prevKeyImage.raycastTarget = false;
            prevKeyImage.color = keyIdleColor;
            if (prevKeyImage.sprite == null)
                prevKeyImage.sprite = CreateKeycapSprite("A");
        }

        if (nextKeyImage != null)
        {
            nextKeyImage.raycastTarget = false;
            nextKeyImage.color = keyIdleColor;
            if (nextKeyImage.sprite == null)
                nextKeyImage.sprite = CreateKeycapSprite("D");
        }

        if (enterPromptGroup != null)
        {
            enterPromptGroup.interactable = false;
            enterPromptGroup.blocksRaycasts = false;
        }

        if (channelSwitchPromptGroup != null)
        {
            channelSwitchPromptGroup.interactable = false;
            channelSwitchPromptGroup.blocksRaycasts = false;
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        BindSceneCamera();

        if (_isTVActive && tvCamera != null && _crtRenderTexture != null)
        {
            if (_blockWorldFeedDuringLoading)
            {
                tvCamera.targetTexture = null;
                ClearRenderTextureToBlack();
            }
            else
            {
                tvCamera.targetTexture = _crtRenderTexture;
            }
        }
    }

    public void BindSceneCamera(Camera explicitCamera = null)
    {
        if (explicitCamera != null && explicitCamera != tvUiCamera && explicitCamera != _display1KeepAliveCamera)
        {
            tvCamera = explicitCamera;
        }
        else if (Camera.main != null && Camera.main != tvUiCamera && Camera.main != _display1KeepAliveCamera)
        {
            tvCamera = Camera.main;
        }
        else
        {
            Camera[] allCameras = FindObjectsByType<Camera>(FindObjectsSortMode.None);
            foreach (Camera cam in allCameras)
            {
                if (cam != null && cam != tvUiCamera && cam != _display1KeepAliveCamera)
                {
                    tvCamera = cam;
                    break;
                }
            }
        }

        BindSceneAudioListener();
    }

    private void BindSceneAudioListener()
    {
        AudioListener listener = null;
        if (tvCamera != null)
            listener = tvCamera.GetComponent<AudioListener>();

        if (listener == null)
            listener = FindFirstObjectByType<AudioListener>();

        if (listener == null) return;

        GameObject listenerGo = listener.gameObject;
        if (_boundListenerObject != listenerGo)
        {
            if (_boundListenerObject != null)
            {
                if (_tvHighPass != null) _tvHighPass.enabled = false;
                if (_tvLowPass != null) _tvLowPass.enabled = false;
                if (_tvDistortion != null) _tvDistortion.enabled = false;
                if (_tvCabinetEcho != null) _tvCabinetEcho.enabled = false;
            }

            _boundListenerObject = listenerGo;

            _tvHighPass = listenerGo.GetComponent<AudioHighPassFilter>();
            if (_tvHighPass == null) _tvHighPass = listenerGo.AddComponent<AudioHighPassFilter>();

            _tvLowPass = listenerGo.GetComponent<AudioLowPassFilter>();
            if (_tvLowPass == null) _tvLowPass = listenerGo.AddComponent<AudioLowPassFilter>();

            _tvDistortion = listenerGo.GetComponent<AudioDistortionFilter>();
            if (_tvDistortion == null) _tvDistortion = listenerGo.AddComponent<AudioDistortionFilter>();

            _tvCabinetEcho = listenerGo.GetComponent<AudioEchoFilter>();
            if (_tvCabinetEcho == null) _tvCabinetEcho = listenerGo.AddComponent<AudioEchoFilter>();
        }

        ApplyRetroAudioBlend(_currentCrtBlend);
    }

    public void ApplyRetroAudioBlend(float crtIntensity)
    {
        _currentCrtBlend = Mathf.Clamp01(crtIntensity);

        if (_boundListenerObject == null)
            BindSceneAudioListener();

        if (_boundListenerObject == null) return;

        bool active = enableRetroTVSpeakerFilter && _currentCrtBlend > 0.001f;

        if (_tvHighPass != null)
        {
            _tvHighPass.enabled = active;
            if (active)
            {
                _tvHighPass.cutoffFrequency = Mathf.Lerp(10f, tvSpeakerHighPassHz, _currentCrtBlend);
                _tvHighPass.highpassResonanceQ = Mathf.Lerp(1f, tvSpeakerConeResonance, _currentCrtBlend);
            }
        }

        if (_tvLowPass != null)
        {
            _tvLowPass.enabled = active;
            if (active)
            {
                float logMin = Mathf.Log(Mathf.Max(500f, tvSpeakerLowPassHz));
                float logMax = Mathf.Log(22000f);
                _tvLowPass.cutoffFrequency = Mathf.Exp(Mathf.Lerp(logMax, logMin, _currentCrtBlend));
                _tvLowPass.lowpassResonanceQ = Mathf.Lerp(1f, tvSpeakerConeResonance * 0.95f, _currentCrtBlend);
            }
        }

        if (_tvDistortion != null)
        {
            _tvDistortion.enabled = active && tvSpeakerAnalogGrit > 0.001f;
            if (_tvDistortion.enabled)
            {
                _tvDistortion.distortionLevel = tvSpeakerAnalogGrit * _currentCrtBlend;
            }
        }

        if (_tvCabinetEcho != null)
        {
            _tvCabinetEcho.enabled = active && tvSpeakerCabinetEchoWet > 0.001f;
            if (_tvCabinetEcho.enabled)
            {
                _tvCabinetEcho.delay = 18f;
                _tvCabinetEcho.decayRatio = 0.12f;
                _tvCabinetEcho.wetMix = tvSpeakerCabinetEchoWet * _currentCrtBlend;
                _tvCabinetEcho.dryMix = Mathf.Lerp(1f, 0.92f, _currentCrtBlend);
            }
        }
    }

    private void Update()
    {
        if (!_isTVActive) return;

        _vhsTapeSeconds += Time.unscaledDeltaTime;
        UpdateVHSTapeCounter();
        UpdateLiveDateAndTime();

        if (vhsRecDot != null)
            vhsRecDot.SetActive(Mathf.FloorToInt(Time.unscaledTime / 0.7f) % 2 == 0);

        if (_isLoadingScreenActive)
        {
            UpdateLoadingAnimation();
            return;
        }

        UpdateDiegeticPrompts();
        HandleDiegeticTVKeyboardInput();
    }

    private void UpdateDiegeticPrompts()
    {
        bool showPrompts = !_isDivingToGameplay && !IsTransitioningScene && _currentCrtBlend > 0.85f;

        if (cctvControlsRoot != null && cctvControlsRoot.activeSelf != showPrompts)
            cctvControlsRoot.SetActive(showPrompts);

        if (!showPrompts) return;

        if (enterPromptGroup != null)
        {
            float interval = Mathf.Max(0.12f, enterFlickerInterval);
            if (crispArcadeBlink)
            {
                bool isOn = Mathf.FloorToInt(Time.unscaledTime / interval) % 2 == 0;
                float crtJitter = isOn ? (0.90f + 0.10f * Mathf.PerlinNoise(Time.unscaledTime * 28f, 0f)) : 0f;
                enterPromptGroup.alpha = crtJitter;
            }
            else
            {
                float wave = 0.5f + 0.5f * Mathf.Sin((Time.unscaledTime / interval) * Mathf.PI);
                enterPromptGroup.alpha = Mathf.Lerp(0.08f, 1f, wave);
            }
        }

        if (_prevKeyFlashTimer > 0f)
            _prevKeyFlashTimer = Mathf.Max(0f, _prevKeyFlashTimer - Time.unscaledDeltaTime);

        if (_nextKeyFlashTimer > 0f)
            _nextKeyFlashTimer = Mathf.Max(0f, _nextKeyFlashTimer - Time.unscaledDeltaTime);

        if (prevKeyImage != null)
            prevKeyImage.color = Color.Lerp(keyIdleColor, keyPressedFlashColor, _prevKeyFlashTimer / 0.18f);

        if (nextKeyImage != null)
            nextKeyImage.color = Color.Lerp(keyIdleColor, keyPressedFlashColor, _nextKeyFlashTimer / 0.18f);
    }

    private void HandleDiegeticTVKeyboardInput()
    {
        if (Keyboard.current == null || _isDivingToGameplay || IsTransitioningScene) return;

        if (Keyboard.current.iKey.wasPressedThisFrame)
        {
            ToggleInfoBanner();
        }

        if (Keyboard.current.aKey.wasPressedThisFrame || Keyboard.current.leftArrowKey.wasPressedThisFrame)
        {
            _prevKeyFlashTimer = 0.18f;
            PlayTVShellSfx(channelButtonPressClip, channelButtonVolume, channelButtonPitchJitter);

            if (prevChannelButton != null && prevChannelButton.onClick != null)
                prevChannelButton.onClick.Invoke();
            OnPrevChannelInput?.Invoke();
        }
        else if (Keyboard.current.dKey.wasPressedThisFrame || Keyboard.current.rightArrowKey.wasPressedThisFrame)
        {
            _nextKeyFlashTimer = 0.18f;
            PlayTVShellSfx(channelButtonPressClip, channelButtonVolume, channelButtonPitchJitter);

            if (nextChannelButton != null && nextChannelButton.onClick != null)
                nextChannelButton.onClick.Invoke();
            OnNextChannelInput?.Invoke();
        }
        else if (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.numpadEnterKey.wasPressedThisFrame)
        {
            PlayTVShellSfx(enterConfirmClip, enterConfirmVolume, 0f);

            if (selectFighterButton != null && selectFighterButton.onClick != null)
                selectFighterButton.onClick.Invoke();
            OnSelectFighterInput?.Invoke();
        }
    }

    private void UpdateLoadingAnimation()
    {
        _loadingDotTimer += Time.unscaledDeltaTime;
        if (_loadingDotTimer >= loadingDotInterval)
        {
            _loadingDotTimer = 0f;
            _loadingDotCount = (_loadingDotCount % 3) + 1;
            ApplyLoadingText();
        }

        if (loadingSpinnerImage != null)
        {
            loadingSpinnerImage.Rotate(0f, 0f, spinnerRotationSpeed * Time.unscaledDeltaTime);
        }
    }

    private void ApplyLoadingText()
    {
        if (loadingText == null) return;
        string dots = new string('.', _loadingDotCount);
        loadingText.text = $"{loadingBaseWord}{dots}";
    }

    public void PrepareChannelMetadataForReveal(CharacterData data)
    {
        _pendingChannelData = data;
        PopulateChannelMetadata(data);
    }

    public void TransitionToSceneViaTV(
        string targetSceneName,
        bool useNetcodeSceneManager = false,
        bool diveToGameplayAfterLoad = false,
        Action onBeforeSceneLoad = null)
    {
        if (_transitionRoutine != null)
            StopCoroutine(_transitionRoutine);

        _transitionRoutine = StartCoroutine(SceneTransitionViaTVRoutine(
            targetSceneName,
            useNetcodeSceneManager,
            diveToGameplayAfterLoad,
            onBeforeSceneLoad
        ));
    }

    private IEnumerator SceneTransitionViaTVRoutine(
        string targetSceneName,
        bool useNetcodeSceneManager,
        bool diveToGameplayAfterLoad,
        Action onBeforeSceneLoad)
    {
        _pendingChannelData = null;
        _blockWorldFeedDuringLoading = false;
        BindSceneCamera();

        bool wasAlreadyInTV = _isTVActive;
        List<Canvas> capturedSceneCanvases = new List<Canvas>();
        int savedCameraCullingMask = tvCamera != null ? tvCamera.cullingMask : ~0;

        if (!wasAlreadyInTV)
        {
            capturedSceneCanvases = CaptureSceneOverlayCanvasesForCRT();

            EnableTVRendering(null);
            SetLoadingScreenVisible(false);
            if (cctvControlsRoot != null)
                cctvControlsRoot.SetActive(false);

            if (cableBannerGroup != null)
            {
                cableBannerGroup.alpha = 0f;
                cableBannerGroup.gameObject.SetActive(false);
            }
            if (topRightOsdGroup != null)
                topRightOsdGroup.alpha = 0f;

            if (_runtimeMaterial != null)
            {
                _runtimeMaterial.SetFloat(PowerOnBeamID, 1f);
                _runtimeMaterial.SetFloat(StaticBurstID, 0f);
                _runtimeMaterial.SetFloat(VerticalRollID, 0f);
            }

            SetTransitionBlend(0f);
            StartStaticHum(0f);

            float baseFov = tvCamera != null ? tvCamera.fieldOfView : 60f;
            float zoomElapsed = 0f;

            while (zoomElapsed < zoomOutFromSceneDuration)
            {
                zoomElapsed += Time.unscaledDeltaTime;
                float linearT = Mathf.Clamp01(zoomElapsed / zoomOutFromSceneDuration);
                float easedT = EaseInOutQuintic(linearT);

                SetTransitionBlend(easedT);
                SetStaticHumVolume(easedT);

                if (tvCamera != null)
                {
                    float halfRad = baseFov * 0.5f * Mathf.Deg2Rad;
                    float compHalfRad = Mathf.Atan(Mathf.Tan(halfRad) * Mathf.Max(1f, _currentFrameScale));
                    tvCamera.fieldOfView = compHalfRad * 2f * Mathf.Rad2Deg;
                }

                yield return null;
            }

            SetTransitionBlend(1f);
            SetStaticHumVolume(1f);
            if (tvCamera != null)
                tvCamera.fieldOfView = baseFov;
        }
        else
        {
            if (cctvControlsRoot != null)
                cctvControlsRoot.SetActive(false);
        }

        AudioClip offClip = tvPowerOffClip != null ? tvPowerOffClip : channelSwitchStaticClip;
        PlayTVShellSfx(offClip, 1f, 0f);

        float staticOffElapsed = 0f;
        while (staticOffElapsed < staticToBlackDuration)
        {
            staticOffElapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(staticOffElapsed / staticToBlackDuration);

            float staticAmount = Mathf.Clamp01(t * 2.0f);
            float powerBeam = 1f - Mathf.Clamp01((t - 0.30f) / 0.70f);

            if (_runtimeMaterial != null)
            {
                _runtimeMaterial.SetFloat(StaticBurstID, staticAmount);
                _runtimeMaterial.SetFloat(VerticalRollID, t * 0.45f);
                _runtimeMaterial.SetFloat(PowerOnBeamID, powerBeam);
            }

            SetStaticHumVolume(powerBeam);
            yield return null;
        }

        _blockWorldFeedDuringLoading = true;

        if (_runtimeMaterial != null)
        {
            _runtimeMaterial.SetFloat(PowerOnBeamID, 0f);
            _runtimeMaterial.SetFloat(StaticBurstID, 0f);
            _runtimeMaterial.SetFloat(VerticalRollID, 0f);
        }
        SetStaticHumVolume(0f);

        if (tvCamera != null)
        {
            tvCamera.cullingMask = savedCameraCullingMask;
            tvCamera.targetTexture = null;
        }
        ClearRenderTextureToBlack();

        for (int i = 0; i < capturedSceneCanvases.Count; i++)
        {
            if (capturedSceneCanvases[i] != null)
                capturedSceneCanvases[i].gameObject.SetActive(false);
        }

        yield return new WaitForSecondsRealtime(blackHoldDuration);

        SetLoadingScreenVisible(true, "CH --", "LOADING");

        PlayTVShellSfx(tvPowerOnClip, 1f, 0f);

        float relitElapsed = 0f;
        while (relitElapsed < relitDuration)
        {
            relitElapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(relitElapsed / relitDuration);

            if (_runtimeMaterial != null)
            {
                _runtimeMaterial.SetFloat(PowerOnBeamID, t);
                _runtimeMaterial.SetFloat(StaticBurstID, (1f - t) * 0.55f);
            }

            SetStaticHumVolume(t);
            yield return null;
        }

        if (_runtimeMaterial != null)
        {
            _runtimeMaterial.SetFloat(PowerOnBeamID, 1f);
            _runtimeMaterial.SetFloat(StaticBurstID, 0f);
        }
        SetStaticHumVolume(1f);

        float loadStartTime = Time.unscaledTime;
        onBeforeSceneLoad?.Invoke();

        if (useNetcodeSceneManager && NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
        {
            bool netcodeLoadCompleted = false;
            void HandleNetcodeLoadComplete(string sceneName, LoadSceneMode mode, List<ulong> clientsCompleted, List<ulong> clientsTimedOut)
            {
                if (sceneName == targetSceneName)
                    netcodeLoadCompleted = true;
            }

            NetworkManager.Singleton.SceneManager.OnLoadEventCompleted += HandleNetcodeLoadComplete;
            NetworkManager.Singleton.SceneManager.LoadScene(targetSceneName, LoadSceneMode.Single);

            while (!netcodeLoadCompleted)
                yield return null;

            NetworkManager.Singleton.SceneManager.OnLoadEventCompleted -= HandleNetcodeLoadComplete;

            float remainingWait = minimumLoadingDuration - (Time.unscaledTime - loadStartTime);
            if (remainingWait > 0f)
                yield return new WaitForSecondsRealtime(remainingWait);
        }
        else
        {
            AsyncOperation asyncOp = SceneManager.LoadSceneAsync(targetSceneName, LoadSceneMode.Single);
            if (asyncOp != null)
            {
                asyncOp.allowSceneActivation = false;

                while (asyncOp.progress < 0.9f || (Time.unscaledTime - loadStartTime) < minimumLoadingDuration)
                {
                    yield return null;
                }

                asyncOp.allowSceneActivation = true;
                while (!asyncOp.isDone)
                {
                    yield return null;
                }
            }
        }

        yield return null;

        _blockWorldFeedDuringLoading = false;
        BindSceneCamera();
        if (tvCamera != null && _crtRenderTexture != null)
            tvCamera.targetTexture = _crtRenderTexture;

        SetLoadingScreenVisible(false);

        PlayTVShellSfx(channelSwitchStaticClip, 1f, 0f);

        if (_pendingChannelData != null)
        {
            PopulateChannelMetadata(_pendingChannelData);
            TriggerCableBanner();
        }
        else
        {
            if (osdChannelText != null)
                osdChannelText.text = "AV-1";
            if (osdInputSourceText != null)
                osdInputSourceText.text = "LIVE FEED";
        }

        TriggerTopRightOSD();
        TriggerChannelFlipGlitch();

        if (diveToGameplayAfterLoad)
        {
            yield return new WaitForSecondsRealtime(postSwitchHoldBeforeDive);
            yield return StartCoroutine(DiveIntoGameplayRoutine(defaultDiveDuration));
        }

        _transitionRoutine = null;
    }

    private List<Canvas> CaptureSceneOverlayCanvasesForCRT()
    {
        var captured = new List<Canvas>();
        if (tvCamera == null) return captured;

        Canvas[] allCanvases = FindObjectsByType<Canvas>(FindObjectsSortMode.None);
        foreach (Canvas canvas in allCanvases)
        {
            if (canvas == null || !canvas.isActiveAndEnabled) continue;
            if (canvas.transform.IsChildOf(transform)) continue;

            var raycaster = canvas.GetComponent<GraphicRaycaster>();
            if (raycaster != null)
                raycaster.enabled = false;

            tvCamera.cullingMask |= (1 << canvas.gameObject.layer);

            if (canvas.renderMode == RenderMode.ScreenSpaceOverlay)
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = tvCamera;
                canvas.planeDistance = tvCamera.nearClipPlane + 0.05f;
                canvas.sortingOrder = Mathf.Max(canvas.sortingOrder, 50);
            }

            captured.Add(canvas);
        }

        return captured;
    }

    private void ClearRenderTextureToBlack()
    {
        if (_crtRenderTexture == null) return;
        RenderTexture prev = RenderTexture.active;
        RenderTexture.active = _crtRenderTexture;
        GL.Clear(true, true, Color.black);
        RenderTexture.active = prev;
    }

    public void SetLoadingScreenVisible(bool visible, string channelLabel = "CH --", string osdSourceLabel = "VCR // TAPE")
    {
        _isLoadingScreenActive = visible;

        if (loadingScreenRoot != null)
            loadingScreenRoot.SetActive(visible);

        if (cctvControlsRoot != null)
            cctvControlsRoot.SetActive(!visible && !_isDivingToGameplay);

        if (visible)
        {
            _loadingDotTimer = 0f;
            _loadingDotCount = 1;
            ApplyLoadingText();

            if (vhsPlayStateText != null)
                vhsPlayStateText.text = "LOAD ►";

            if (osdChannelText != null)
                osdChannelText.text = channelLabel;

            if (osdInputSourceText != null)
                osdInputSourceText.text = osdSourceLabel;

            TriggerTopRightOSD();
        }
        else
        {
            if (vhsPlayStateText != null)
                vhsPlayStateText.text = "PLAY ►";
        }
    }

    public void DiveIntoGameplay(float duration = 0.75f)
    {
        if (!_isTVActive || _isDivingToGameplay) return;
        StartCoroutine(DiveIntoGameplayRoutine(duration));
    }

    private IEnumerator DiveIntoGameplayRoutine(float duration)
    {
        _isDivingToGameplay = true;
        if (cctvControlsRoot != null)
            cctvControlsRoot.SetActive(false);

        BindSceneCamera();
        float baseFov = tvCamera != null ? tvCamera.fieldOfView : 60f;

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float linearT = Mathf.Clamp01(elapsed / duration);
            float easedT = EaseInOutQuintic(linearT);

            float crtIntensity = 1f - easedT;
            SetTransitionBlend(crtIntensity);

            if (tvCamera != null)
            {
                float visualFov = baseFov + (Mathf.Sin(easedT * Mathf.PI) * 10f);
                float halfRad = visualFov * 0.5f * Mathf.Deg2Rad;
                float compHalfRad = Mathf.Atan(Mathf.Tan(halfRad) * Mathf.Max(1f, _currentFrameScale));
                tvCamera.fieldOfView = compHalfRad * 2f * Mathf.Rad2Deg;
            }

            yield return null;
        }

        if (tvCamera != null)
            tvCamera.fieldOfView = baseFov;

        _isDivingToGameplay = false;
        DeactivateTVMode();
    }

    public float GetFullScreenOverscanScale()
    {
        if (!enforce4x3Aspect) return 1f;
        float screenAspect = Screen.height > 0 ? (float)Screen.width / Screen.height : (16f / 9f);
        float tvAspect = 4f / 3f;
        return Mathf.Max(screenAspect / tvAspect, tvAspect / screenAspect);
    }

    public void ActivateTVMode(CharacterData data, bool playChannelSwitchGlitch)
    {
        _blockWorldFeedDuringLoading = false;
        _isDivingToGameplay = false;
        BindSceneCamera();
        EnableTVRendering(data);
        SetLoadingScreenVisible(false);
        SetTransitionBlend(1f);

        if (_runtimeMaterial != null)
            _runtimeMaterial.SetFloat(PowerOnBeamID, 1f);

        StartStaticHum(1f);
        TriggerCableBanner();
        TriggerTopRightOSD();

        if (playChannelSwitchGlitch)
            TriggerChannelFlipGlitch();
    }

    public void BeginZoomOutToTV(CharacterData data)
    {
        _blockWorldFeedDuringLoading = false;
        _isDivingToGameplay = false;
        BindSceneCamera();
        EnableTVRendering(data);
        SetLoadingScreenVisible(false);
        SetTransitionBlend(0f);

        if (_runtimeMaterial != null)
            _runtimeMaterial.SetFloat(PowerOnBeamID, 1f);

        StartStaticHum(0f);

        if (cctvControlsRoot != null)
            cctvControlsRoot.SetActive(false);

        if (cableBannerGroup != null)
        {
            cableBannerGroup.alpha = 0f;
            cableBannerGroup.gameObject.SetActive(false);
        }

        if (topRightOsdGroup != null)
            topRightOsdGroup.alpha = 0f;
    }

    public void FinishZoomOutToTV()
    {
        SetTransitionBlend(1f);
        StartStaticHum(1f);
        if (cctvControlsRoot != null)
            cctvControlsRoot.SetActive(true);
        TriggerCableBanner();
        TriggerTopRightOSD();
    }

    private void EnableTVRendering(CharacterData data)
    {
        _isTVActive = true;

        if (_display1KeepAliveCamera != null)
            _display1KeepAliveCamera.enabled = true;

        if (tvCamera != null && !_blockWorldFeedDuringLoading)
            tvCamera.targetTexture = _crtRenderTexture;

        if (tvUiCamera != null)
            tvUiCamera.enabled = true;

        if (tvUiCanvas != null)
            tvUiCanvas.gameObject.SetActive(true);

        if (tvBlackCasingBackdrop != null)
            tvBlackCasingBackdrop.SetActive(true);

        if (tvScreenRawImage != null)
            tvScreenRawImage.gameObject.SetActive(true);

        if (vhsOverlayRoot != null)
            vhsOverlayRoot.SetActive(true);

        if (vhsPlayStateText != null)
            vhsPlayStateText.text = _isLoadingScreenActive ? "LOAD ►" : "PLAY ►";

        UpdateLiveDateAndTime(force: true);
        PopulateChannelMetadata(data);
    }

    public void SetTransitionBlend(float crtIntensity)
    {
        float clamped = Mathf.Clamp01(crtIntensity);

        if (clamped < 0.99f)
        {
            if (_bannerFadeRoutine != null) StopCoroutine(_bannerFadeRoutine);
            if (_osdFadeRoutine != null) StopCoroutine(_osdFadeRoutine);
        }

        if (_runtimeMaterial != null)
            _runtimeMaterial.SetFloat(BlendAmountID, clamped);

        float maxScale = GetFullScreenOverscanScale();
        _currentFrameScale = Mathf.Lerp(maxScale, 1f, clamped);

        if (tvScreenRawImage != null)
        {
            if (_aspectFitter != null && enforce4x3Aspect)
                _aspectFitter.aspectRatio = 4f / 3f;

            tvScreenRawImage.rectTransform.localScale = new Vector3(_currentFrameScale, _currentFrameScale, 1f);
        }

        if (_backdropImage != null)
        {
            Color c = _backdropImage.color;
            c.a = Mathf.Clamp01(clamped * 3.5f);
            _backdropImage.color = c;
        }

        SetStaticHumVolume(clamped);
        ApplyRetroAudioBlend(clamped);

        if (cableBannerGroup != null && cableBannerGroup.alpha > clamped)
            cableBannerGroup.alpha = clamped;

        if (topRightOsdGroup != null && topRightOsdGroup.alpha > clamped)
            topRightOsdGroup.alpha = clamped;

        if (vhsOverlayRoot != null)
            vhsOverlayRoot.SetActive(clamped > 0.25f);
    }

    public void DeactivateTVMode()
    {
        _isTVActive = false;
        _isLoadingScreenActive = false;
        _blockWorldFeedDuringLoading = false;
        _isDivingToGameplay = false;
        _currentFrameScale = 1f;

        if (_bannerFadeRoutine != null) StopCoroutine(_bannerFadeRoutine);
        if (_osdFadeRoutine != null) StopCoroutine(_osdFadeRoutine);

        StopStaticHum();
        ApplyRetroAudioBlend(0f);

        if (_display1KeepAliveCamera != null)
            _display1KeepAliveCamera.enabled = false;

        if (tvCamera != null)
            tvCamera.targetTexture = null;

        if (tvUiCamera != null)
            tvUiCamera.enabled = false;

        if (tvUiCanvas != null)
            tvUiCanvas.gameObject.SetActive(false);

        if (tvScreenRawImage != null)
        {
            tvScreenRawImage.rectTransform.localScale = Vector3.one;
            tvScreenRawImage.gameObject.SetActive(false);
        }

        if (tvBlackCasingBackdrop != null)
            tvBlackCasingBackdrop.SetActive(false);

        if (cctvControlsRoot != null)
            cctvControlsRoot.SetActive(false);

        if (loadingScreenRoot != null)
            loadingScreenRoot.SetActive(false);

        if (vhsOverlayRoot != null)
            vhsOverlayRoot.SetActive(false);

        if (cableBannerGroup != null)
        {
            cableBannerGroup.alpha = 0f;
            cableBannerGroup.gameObject.SetActive(false);
        }

        if (topRightOsdGroup != null)
            topRightOsdGroup.alpha = 0f;
    }

    public void StartStaticHum(float normalizedVolume)
{
    if (tvStaticHumSource == null) return;
    tvStaticHumSource.loop = true;
    float maxVol = Mathf.Clamp01(staticHumMaxVolume + _currentChannelInterference * interferenceStaticBoost);
    tvStaticHumSource.volume = maxVol * Mathf.Clamp01(normalizedVolume);
    if (!tvStaticHumSource.isPlaying)
        tvStaticHumSource.Play();
}

    public void SetStaticHumVolume(float normalizedVolume)
{
    if (tvStaticHumSource != null && tvStaticHumSource.isPlaying)
    {
        float maxVol = Mathf.Clamp01(staticHumMaxVolume + _currentChannelInterference * interferenceStaticBoost);
        tvStaticHumSource.volume = maxVol * Mathf.Clamp01(normalizedVolume);
    }
}

    public void StopStaticHum()
    {
        if (tvStaticHumSource != null && tvStaticHumSource.isPlaying)
            tvStaticHumSource.Stop();
    }

    public void ToggleInfoBanner()
    {
        if (cableBannerGroup == null) return;

        if (cableBannerGroup.gameObject.activeSelf && cableBannerGroup.alpha > 0.5f)
        {
            if (_bannerFadeRoutine != null) StopCoroutine(_bannerFadeRoutine);
            cableBannerGroup.alpha = 0f;
            cableBannerGroup.gameObject.SetActive(false);
        }
        else
        {
            TriggerCableBanner();
            TriggerTopRightOSD();
        }
    }

    private void TriggerCableBanner()
    {
        if (cableBannerGroup == null) return;
        if (_bannerFadeRoutine != null) StopCoroutine(_bannerFadeRoutine);
        _bannerFadeRoutine = StartCoroutine(CableBannerAutoHideRoutine());
    }

    private IEnumerator CableBannerAutoHideRoutine()
    {
        cableBannerGroup.gameObject.SetActive(true);
        cableBannerGroup.alpha = 1f;

        yield return new WaitForSecondsRealtime(bannerVisibleSeconds);

        float elapsed = 0f;
        while (elapsed < bannerFadeDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            cableBannerGroup.alpha = Mathf.Lerp(1f, 0f, elapsed / bannerFadeDuration);
            yield return null;
        }

        cableBannerGroup.alpha = 0f;
        cableBannerGroup.gameObject.SetActive(false);
    }

    private void PopulateChannelMetadata(CharacterData data)
    {
        if (data == null) return;

        _currentChannelInterference = Mathf.Clamp01(data.vhsInterferenceLevel);
        if (_runtimeMaterial != null)
            _runtimeMaterial.SetFloat(TrackingIntensityID, _currentChannelInterference);

        SetStaticHumVolume(_currentCrtBlend);
        if (osdChannelText != null)
            osdChannelText.text = data.channelCode;

        if (osdInputSourceText != null)
            osdInputSourceText.text = "AV-1 // MONO";

        if (bannerChannelBadgeText != null)
            bannerChannelBadgeText.text = data.channelCode;

        if (bannerFighterNameText != null)
            bannerFighterNameText.text = $"{data.characterName}  [{data.archetypeTitle}]";

        if (bannerArchetypeText != null)
            bannerArchetypeText.text = data.cellBlockLabel;

        if (bannerNowPlayingText != null)
            bannerNowPlayingText.text = $"NOW:  {data.characterName} - LIVE CELL FEED";

        if (bannerNextUpText != null)
            bannerNextUpText.text = $"NEXT: {data.nextProgramLabel}";

        UpdateLiveDateAndTime(force: true);
    }

    private void TriggerTopRightOSD()
    {
        if (topRightOsdGroup == null) return;
        if (_osdFadeRoutine != null) StopCoroutine(_osdFadeRoutine);
        _osdFadeRoutine = StartCoroutine(OSDFadeRoutine());
    }

    private IEnumerator OSDFadeRoutine()
    {
        topRightOsdGroup.alpha = 1f;
        yield return new WaitForSecondsRealtime(osdVisibleSeconds);

        float elapsed = 0f;
        while (elapsed < 0.35f)
        {
            elapsed += Time.unscaledDeltaTime;
            topRightOsdGroup.alpha = Mathf.Lerp(1f, 0f, elapsed / 0.35f);
            yield return null;
        }
        topRightOsdGroup.alpha = 0f;
    }

    public void TriggerChannelFlipGlitch()
    {
        if (_runtimeMaterial == null) return;
        if (_glitchRoutine != null) StopCoroutine(_glitchRoutine);
        _glitchRoutine = StartCoroutine(ChannelFlipGlitchRoutine());
    }

    private IEnumerator ChannelFlipGlitchRoutine()
    {
        _runtimeMaterial.SetFloat(StaticBurstID, 1f);
        float rollDir = UnityEngine.Random.value > 0.5f ? 1f : -1f;

        float elapsed = 0f;
        float maxTime = Mathf.Max(staticBurstDecayTime, rollDecayTime);

        while (elapsed < maxTime)
        {
            elapsed += Time.unscaledDeltaTime;

            float staticT = Mathf.Clamp01(elapsed / staticBurstDecayTime);
            _runtimeMaterial.SetFloat(StaticBurstID, 1f - staticT);

            float rollT = Mathf.Clamp01(elapsed / rollDecayTime);
            float rollOffset = Mathf.Lerp(0.35f * rollDir, 0f, rollT);
            _runtimeMaterial.SetFloat(VerticalRollID, rollOffset);

            yield return null;
        }

        _runtimeMaterial.SetFloat(StaticBurstID, 0f);
        _runtimeMaterial.SetFloat(VerticalRollID, 0f);
    }

    private void UpdateVHSTapeCounter()
    {
        if (vhsTapeCounterText == null) return;

        int totalSeconds = Mathf.FloorToInt(_vhsTapeSeconds);
        int hours = totalSeconds / 3600;
        int minutes = (totalSeconds % 3600) / 60;
        int seconds = totalSeconds % 60;
        int frames = Mathf.FloorToInt((_vhsTapeSeconds - totalSeconds) * 30f);

        vhsTapeCounterText.text = $"{hours}:{minutes:00}:{seconds:00}:{frames:00}";
    }

    private void UpdateLiveDateAndTime(bool force = false)
    {
        System.DateTime now = System.DateTime.Now;
        if (!force && now.Second == _lastDisplayedSecond) return;
        _lastDisplayedSecond = now.Second;

        string timeFormat = use24HourClock ? "HH:mm" : "hh:mm tt";
        string liveTime = now.ToString(timeFormat, System.Globalization.CultureInfo.InvariantCulture);

        if (vhsDateStampText != null)
        {
            if (useRealSystemDateTime)
            {
                string liveDate = now.ToString("MMM dd yyyy", System.Globalization.CultureInfo.InvariantCulture).ToUpperInvariant();
                vhsDateStampText.text = $"{liveDate}   {liveTime}   SP";
            }
            else
            {
                vhsDateStampText.text = $"{fallbackDateLabel}   SP";
            }
        }

        if (bannerClockText != null)
        {
            bannerClockText.text = liveTime;
        }
    }

    private static AudioClip CreateProceduralTVButtonClickClip()
    {
        int sampleRate = 44100;
        int sampleCount = Mathf.RoundToInt(sampleRate * 0.048f);
        float[] samples = new float[sampleCount];

        for (int i = 0; i < sampleCount; i++)
        {
            float t = i / (float)sampleRate;
            float env = Mathf.Exp(-t * 145f);
            float plasticTransient = Mathf.Sin(2f * Mathf.PI * 1650f * t) * 0.45f
                                   + Mathf.Sin(2f * Mathf.PI * 520f * t) * 0.55f;
            float relaySnap = Mathf.Sin(2f * Mathf.PI * 190f * t) * Mathf.Exp(-t * 85f) * 0.65f;
            samples[i] = Mathf.Clamp((plasticTransient * env + relaySnap) * 0.85f, -1f, 1f);
        }

        AudioClip clip = AudioClip.Create("TV_ProceduralButtonClick", sampleCount, 1, sampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private static AudioClip CreateProceduralEnterConfirmClip()
    {
        int sampleRate = 44100;
        int sampleCount = Mathf.RoundToInt(sampleRate * 0.19f);
        float[] samples = new float[sampleCount];

        for (int i = 0; i < sampleCount; i++)
        {
            float t = i / (float)sampleRate;
            // Mechanical latch + two-step 90s CRT confirm tone
            float latch = Mathf.Sin(2f * Mathf.PI * 240f * t) * Mathf.Exp(-t * 90f) * 0.55f;
            float freq = t < 0.065f ? 587.33f : 880f; // D5 -> A5
            float toneEnv = t < 0.065f
                ? Mathf.Exp(-t * 18f)
                : Mathf.Exp(-(t - 0.065f) * 20f);
            float tone = (Mathf.Sin(2f * Mathf.PI * freq * t) * 0.65f
                        + Mathf.Sin(2f * Mathf.PI * freq * 2f * t) * 0.18f) * toneEnv;

            samples[i] = Mathf.Clamp((latch + tone) * 0.75f, -1f, 1f);
        }

        AudioClip clip = AudioClip.Create("TV_ProceduralEnterConfirm", sampleCount, 1, sampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private static Sprite CreateKeycapSprite(string keyType)
    {
        int w = keyType == "ENTER" ? 48 : 32;
        int h = 32;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Point;
        tex.wrapMode = TextureWrapMode.Clamp;

        Color clear = new Color(0f, 0f, 0f, 0f);
        Color fill = new Color(0.06f, 0.08f, 0.06f, 0.72f);
        Color border = new Color(1f, 1f, 1f, 1f);
        Color bottomLip = new Color(0.65f, 0.72f, 0.65f, 1f);

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                bool inCornerCut = (x < 2 || x >= w - 2) && (y < 2 || y >= h - 2);
                if (inCornerCut)
                {
                    tex.SetPixel(x, y, clear);
                    continue;
                }

                bool isOuterBorder = x == 1 || x == w - 2 || y == 1 || y == h - 2 ||
                                     (x == 2 && (y == 2 || y == h - 3)) ||
                                     (x == w - 3 && (y == 2 || y == h - 3));
                bool isBottomDepth = (y == 2 || y == 3) && x >= 3 && x <= w - 4;

                if (isOuterBorder)
                    tex.SetPixel(x, y, border);
                else if (isBottomDepth)
                    tex.SetPixel(x, y, bottomLip);
                else
                    tex.SetPixel(x, y, fill);
            }
        }

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                bool drawPixel = false;

                if (keyType == "A")
                {
                    bool topBar = y >= 22 && y <= 23 && x >= 13 && x <= 18;
                    bool pillars = y >= 10 && y <= 21 && ((x >= 11 && x <= 12) || (x >= 19 && x <= 20));
                    bool midBar = y >= 15 && y <= 16 && x >= 13 && x <= 18;
                    drawPixel = topBar || pillars || midBar;
                }
                else if (keyType == "D")
                {
                    bool leftBar = y >= 10 && y <= 23 && x >= 11 && x <= 12;
                    bool topBot = (y >= 22 && y <= 23 || y >= 10 && y <= 11) && x >= 13 && x <= 17;
                    bool rightCurve = y >= 12 && y <= 21 && x >= 18 && x <= 19;
                    drawPixel = leftBar || topBot || rightCurve;
                }
                else if (keyType == "ENTER")
                {
                    bool stem = x >= 32 && x <= 33 && y >= 15 && y <= 22;
                    bool shaft = x >= 15 && x <= 33 && y >= 14 && y <= 15;
                    int dx = x - 14;
                    bool arrowHead = x >= 14 && x <= 18 && Mathf.Abs(y - 14.5f) <= (dx + 0.6f);
                    drawPixel = stem || shaft || arrowHead;
                }

                if (drawPixel)
                    tex.SetPixel(x, y, border);
            }
        }

        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
    }

    private static float EaseInOutQuintic(float t)
    {
        return t < 0.5f
            ? 4f * t * t * t
            : 1f - Mathf.Pow(-2f * t + 2f, 3f) / 2f;
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;

        StopStaticHum();
        ApplyRetroAudioBlend(0f);

        if (tvCamera != null && tvCamera.targetTexture == _crtRenderTexture)
            tvCamera.targetTexture = null;

        if (tvUiCamera != null && tvUiCamera.targetTexture == _uiRenderTexture)
            tvUiCamera.targetTexture = null;

        if (_crtRenderTexture != null)
        {
            _crtRenderTexture.Release();
            Destroy(_crtRenderTexture);
        }

        if (_uiRenderTexture != null)
        {
            _uiRenderTexture.Release();
            Destroy(_uiRenderTexture);
        }

        if (_runtimeMaterial != null)
            Destroy(_runtimeMaterial);

        if (_generatedButtonClickClip != null)
            Destroy(_generatedButtonClickClip);

        if (_generatedEnterConfirmClip != null)
            Destroy(_generatedEnterConfirmClip);
    }
}