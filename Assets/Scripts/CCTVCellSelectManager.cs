using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using TMPro;

public class CCTVCellSelectManager : MonoBehaviour
{
    public enum SelectState
    {
        BrowsingChannels,
        TransitioningToCell,
        TrainingInCell
    }

    [Header("Prison Cell Channels")]
    public List<PrisonCellChannel> channels = new List<PrisonCellChannel>();

    [Header("Camera & Retro TV Controller")]
    [Tooltip("Must be named 'CameraRig' in the Hierarchy so PlayerController resolves movement relative to it.")]
    public TargetingCamera targetingCamera;
    public RetroTVController retroTV;

    [Header("Cinematic Dive-Into-TV Feel")]
    public float matchCameraPitch = 15f;
    public float cameraSwoopDuration = 0.85f;
    public float cameraZoomOutDuration = 0.75f;
    public float diveLeadTime = 0.25f;
    public float cctvFov = 52f;
    public float gameplayFov = 60f;
    public float diveFovPunch = 14f;
    public float diveBankAngle = 5.5f;
    public float diveArcHeightOffset = -0.65f;

    [Header("HUD Panels & Training Text")]
    public GameObject cctvHudRoot;
    public GameObject trainingHudRoot;
    public TextMeshProUGUI dummyModeText;

    [Header("Audio")]
    public AudioSource sfxSource;
    public AudioClip channelSwitchStaticClip;
    public AudioClip characterLockInClip;
    public AudioClip zoomOutToTvClip;
    public AudioSource tvAmbientHumSource;

    [Header("Scene Transition")]
    public string battleSceneName = "BattleScene";

    private SelectState _state = SelectState.BrowsingChannels;
    private int _currentIndex;
    private Coroutine _activeRoutine;
    private float _ambientHumMaxVolume = 0.45f;
    private Camera _rigCamera;

    private void Awake()
    {
        if (tvAmbientHumSource != null && tvAmbientHumSource.volume > 0.01f)
            _ambientHumMaxVolume = tvAmbientHumSource.volume;
    }

    private void Start()
    {
        if (targetingCamera == null)
            targetingCamera = FindFirstObjectByType<TargetingCamera>();

        if (targetingCamera != null)
            _rigCamera = targetingCamera.GetComponent<Camera>();

        if (_rigCamera == null)
            _rigCamera = Camera.main;

        if (RetroTVController.Instance != null)
            retroTV = RetroTVController.Instance;
        else if (retroTV == null)
            retroTV = FindFirstObjectByType<RetroTVController>();

        if (retroTV != null)
        {
            if (_rigCamera != null)
                retroTV.BindSceneCamera(_rigCamera);

            if (cctvHudRoot == null && retroTV.cctvControlsRoot != null)
                cctvHudRoot = retroTV.cctvControlsRoot;

            BindPersistentTVButtons();
        }

        if (NetworkManager.Singleton != null && !NetworkManager.Singleton.IsListening)
        {
            NetworkManager.Singleton.StartHost();
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (channels.Count > 0)
        {
            bool arrivingFromLoadingScreen = retroTV != null && retroTV.IsTransitioningScene;
            EnterChannelImmediate(0, keepLoadingScreenUntilChannelSwitch: arrivingFromLoadingScreen);
        }
    }

    private void OnDestroy()
    {
        UnbindPersistentTVButtons();
    }

    private void BindPersistentTVButtons()
    {
        if (retroTV == null) return;

        if (retroTV.prevChannelButton != null)
        {
            retroTV.prevChannelButton.onClick.RemoveListener(PreviousChannel);
            retroTV.prevChannelButton.onClick.AddListener(PreviousChannel);
        }

        if (retroTV.nextChannelButton != null)
        {
            retroTV.nextChannelButton.onClick.RemoveListener(NextChannel);
            retroTV.nextChannelButton.onClick.AddListener(NextChannel);
        }

        if (retroTV.selectFighterButton != null)
        {
            retroTV.selectFighterButton.onClick.RemoveListener(ConfirmSelection);
            retroTV.selectFighterButton.onClick.AddListener(ConfirmSelection);
        }
    }

    private void UnbindPersistentTVButtons()
    {
        if (retroTV == null) return;

        if (retroTV.prevChannelButton != null)
            retroTV.prevChannelButton.onClick.RemoveListener(PreviousChannel);

        if (retroTV.nextChannelButton != null)
            retroTV.nextChannelButton.onClick.RemoveListener(NextChannel);

        if (retroTV.selectFighterButton != null)
            retroTV.selectFighterButton.onClick.RemoveListener(ConfirmSelection);
    }

    private void Update()
    {
        if (Keyboard.current == null) return;
        if (retroTV != null && retroTV.IsTransitioningScene) return;

        if (_state == SelectState.BrowsingChannels)
        {
            if (Keyboard.current.dKey.wasPressedThisFrame || Keyboard.current.rightArrowKey.wasPressedThisFrame)
                NextChannel();
            else if (Keyboard.current.aKey.wasPressedThisFrame || Keyboard.current.leftArrowKey.wasPressedThisFrame)
                PreviousChannel();
            else if (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.spaceKey.wasPressedThisFrame)
                ConfirmSelection();
        }
        else if (_state == SelectState.TrainingInCell)
        {
            if (Keyboard.current.escapeKey.wasPressedThisFrame)
                ReturnToCCTV();
            else if (Keyboard.current.rKey.wasPressedThisFrame)
                ResetCellTraining();
            else if (Keyboard.current.tKey.wasPressedThisFrame)
                CycleDummyTrainingMode();
            else if (Keyboard.current.enterKey.wasPressedThisFrame)
                StartMatch();
        }
    }

    public void NextChannel()
    {
        if (_state != SelectState.BrowsingChannels || channels.Count == 0) return;
        int next = (_currentIndex + 1) % channels.Count;
        SwitchToChannel(next);
    }

    public void PreviousChannel()
    {
        if (_state != SelectState.BrowsingChannels || channels.Count == 0) return;
        int prev = (_currentIndex - 1 + channels.Count) % channels.Count;
        SwitchToChannel(prev);
    }

    public void SwitchToChannel(int newIndex)
    {
        if (newIndex < 0 || newIndex >= channels.Count) return;
        if (_activeRoutine != null) StopCoroutine(_activeRoutine);
        _activeRoutine = StartCoroutine(SwitchChannelRoutine(newIndex));
    }

    public void ConfirmSelection()
    {
        if (_state != SelectState.BrowsingChannels || channels.Count == 0) return;
        if (_activeRoutine != null) StopCoroutine(_activeRoutine);
        _activeRoutine = StartCoroutine(LockInAndSwoopRoutine());
    }

    public void ReturnToCCTV()
    {
        if (_state != SelectState.TrainingInCell || channels.Count == 0) return;
        if (_activeRoutine != null) StopCoroutine(_activeRoutine);
        _activeRoutine = StartCoroutine(ZoomOutToCCTVRoutine());
    }

    public void ResetCellTraining()
    {
        if (_state != SelectState.TrainingInCell) return;
        channels[_currentIndex].ResetTrainingPositions();
    }

    public void CycleDummyTrainingMode()
    {
        if (_state != SelectState.TrainingInCell) return;
        PrisonCellChannel cell = channels[_currentIndex];
        cell.CycleDummyMode();
        UpdateDummyModeHUD(cell);
    }

    public void StartMatch()
    {
        if (channels.Count == 0) return;

        SaveSelectedCharacter(_currentIndex);
        channels[_currentIndex].ClearCellActors();
        StopAmbientHum();

        if (trainingHudRoot != null)
            trainingHudRoot.SetActive(false);

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        bool useNetcode = NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;

        if (retroTV != null)
        {
            retroTV.TransitionToSceneViaTV(
                battleSceneName,
                useNetcodeSceneManager: useNetcode,
                diveToGameplayAfterLoad: true
            );
        }
        else if (useNetcode)
        {
            NetworkManager.Singleton.SceneManager.LoadScene(battleSceneName, LoadSceneMode.Single);
        }
        else
        {
            SceneManager.LoadScene(battleSceneName);
        }
    }

    private void SaveSelectedCharacter(int index)
    {
        ulong localId = NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : 0;
        ClassSelectionManager.SetClass(localId, index);

        if (LobbyDataStore.Instance != null)
        {
            LobbyDataStore.Instance.playerSelections[localId] = index;
            if (LobbyDataStore.Instance.IsSpawned)
                LobbyDataStore.Instance.SetPlayerClass(localId, index);
        }
    }

    private void EnterChannelImmediate(int index, bool keepLoadingScreenUntilChannelSwitch = false)
    {
        if (targetingCamera != null)
        {
            targetingCamera.playerTarget = null;
            targetingCamera.enabled = false;
        }

        for (int i = 0; i < channels.Count; i++)
        {
            if (i != index && channels[i] != null)
                channels[i].ClearCellActors();
        }

        _currentIndex = index;
        _state = SelectState.BrowsingChannels;

        PrisonCellChannel cell = channels[_currentIndex];
        cell.EnterCCTVPreview();

        if (targetingCamera != null && cell.cctvCameraMount != null)
        {
            targetingCamera.transform.SetPositionAndRotation(
                cell.cctvCameraMount.position,
                cell.cctvCameraMount.rotation
            );
        }

        if (_rigCamera != null)
            _rigCamera.fieldOfView = cctvFov;

        if (trainingHudRoot != null) trainingHudRoot.SetActive(false);

        if (keepLoadingScreenUntilChannelSwitch && retroTV != null)
        {
            retroTV.PrepareChannelMetadataForReveal(cell.characterData);
        }
        else
        {
            if (cctvHudRoot != null) cctvHudRoot.SetActive(true);
            StartAmbientHum(1f);

            if (retroTV != null)
                retroTV.ActivateTVMode(cell.characterData, playChannelSwitchGlitch: true);
        }
    }

    private IEnumerator SwitchChannelRoutine(int newIndex)
    {
        _state = SelectState.BrowsingChannels;

        if (_currentIndex >= 0 && _currentIndex < channels.Count && channels[_currentIndex] != null)
            channels[_currentIndex].ClearCellActors();

        _currentIndex = newIndex;
        PrisonCellChannel targetCell = channels[_currentIndex];

        if (sfxSource != null && channelSwitchStaticClip != null)
            sfxSource.PlayOneShot(channelSwitchStaticClip);

        if (cctvHudRoot != null) cctvHudRoot.SetActive(true);
        if (trainingHudRoot != null) trainingHudRoot.SetActive(false);

        StartAmbientHum(1f);

        targetCell.EnterCCTVPreview();

        if (targetingCamera != null && targetCell.cctvCameraMount != null)
        {
            targetingCamera.transform.SetPositionAndRotation(
                targetCell.cctvCameraMount.position,
                targetCell.cctvCameraMount.rotation
            );
        }

        if (_rigCamera != null)
            _rigCamera.fieldOfView = cctvFov;

        if (retroTV != null)
            retroTV.ActivateTVMode(targetCell.characterData, playChannelSwitchGlitch: true);

        yield return null;
    }

    private IEnumerator LockInAndSwoopRoutine()
    {
        _state = SelectState.TransitioningToCell;
        PrisonCellChannel chosenCell = channels[_currentIndex];
        SaveSelectedCharacter(_currentIndex);

        if (sfxSource != null && characterLockInClip != null)
            sfxSource.PlayOneShot(characterLockInClip);

        if (cctvHudRoot != null) cctvHudRoot.SetActive(false);

        ulong localClientId = NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : 0;

        chosenCell.BeginWakeUpSequence(localClientId);

        float rawWakeDelay = chosenCell.characterData != null ? chosenCell.characterData.wakeUpDuration : 0.65f;
        float waitBeforeDive = Mathf.Max(0f, rawWakeDelay - diveLeadTime);
        if (waitBeforeDive > 0f)
            yield return new WaitForSeconds(waitBeforeDive);

        Transform fighterTransform = chosenCell.ActiveFighter.transform;
        Vector3 freeOffset = targetingCamera != null ? targetingCamera.freeOffset : new Vector3(0f, 1.8f, -3.2f);
        float targetYaw = fighterTransform.eulerAngles.y;

        Quaternion endRot = Quaternion.Euler(matchCameraPitch, targetYaw, 0f);
        Vector3 endPos = fighterTransform.position + (endRot * freeOffset);

        Vector3 startPos = targetingCamera.transform.position;
        Quaternion startRot = targetingCamera.transform.rotation;

        Vector3 midPoint = Vector3.Lerp(startPos, endPos, 0.5f);
        Vector3 controlPoint = midPoint + Vector3.up * diveArcHeightOffset;

        Vector3 crossDir = Vector3.Cross((endPos - startPos).normalized, Vector3.up);
        float bankSign = Mathf.Sign(Vector3.Dot(crossDir, targetingCamera.transform.right));
        if (Mathf.Approximately(bankSign, 0f)) bankSign = 1f;

        float elapsed = 0f;
        while (elapsed < cameraSwoopDuration)
        {
            elapsed += Time.deltaTime;
            float linearT = Mathf.Clamp01(elapsed / cameraSwoopDuration);

            float easedT = EaseInOutQuintic(linearT);
            float crtIntensity = 1f - easedT;

            Vector3 curvedPos = EvaluateQuadraticBezier(startPos, controlPoint, endPos, easedT);

            Quaternion baseRot = Quaternion.Slerp(startRot, endRot, easedT);
            float bankAmount = Mathf.Sin(easedT * Mathf.PI) * diveBankAngle * bankSign;
            Quaternion bankedRot = baseRot * Quaternion.Euler(0f, 0f, bankAmount);

            targetingCamera.transform.SetPositionAndRotation(curvedPos, bankedRot);

            if (retroTV != null)
                retroTV.SetTransitionBlend(crtIntensity);

            if (_rigCamera != null)
            {
                float baseFov = Mathf.Lerp(cctvFov, gameplayFov, easedT) + (Mathf.Sin(easedT * Mathf.PI) * diveFovPunch);
                float frameScale = retroTV != null ? retroTV.CurrentFrameScale : 1f;
                _rigCamera.fieldOfView = CompensateFovForFrameScale(baseFov, frameScale);
            }

            SetAmbientHumVolume(crtIntensity);

            yield return null;
        }

        targetingCamera.transform.SetPositionAndRotation(endPos, endRot);

        StopAmbientHum();
        if (retroTV != null)
            retroTV.DeactivateTVMode();

        if (_rigCamera != null)
            _rigCamera.fieldOfView = gameplayFov;

        _state = SelectState.TrainingInCell;

        if (targetingCamera != null)
        {
            targetingCamera.playerTarget = fighterTransform;
            targetingCamera.SyncAnglesFromTransform(matchCameraPitch, targetYaw);
            targetingCamera.enabled = true;
        }

        chosenCell.EnableTrainingControls();

        if (trainingHudRoot != null) trainingHudRoot.SetActive(true);
        UpdateDummyModeHUD(chosenCell);

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private IEnumerator ZoomOutToCCTVRoutine()
    {
        _state = SelectState.TransitioningToCell;
        PrisonCellChannel currentCell = channels[_currentIndex];

        if (sfxSource != null && zoomOutToTvClip != null)
            sfxSource.PlayOneShot(zoomOutToTvClip);

        if (trainingHudRoot != null) trainingHudRoot.SetActive(false);

        if (targetingCamera != null)
        {
            targetingCamera.UnlockTarget();
            targetingCamera.playerTarget = null;
            targetingCamera.enabled = false;
        }

        if (retroTV != null)
            retroTV.BeginZoomOutToTV(currentCell.characterData);

        StartAmbientHum(0f);

        Vector3 startPos = targetingCamera.transform.position;
        Quaternion startRot = targetingCamera.transform.rotation;
        float startFov = _rigCamera != null ? _rigCamera.fieldOfView : gameplayFov;

        Vector3 endPos = currentCell.cctvCameraMount != null ? currentCell.cctvCameraMount.position : startPos;
        Quaternion endRot = currentCell.cctvCameraMount != null ? currentCell.cctvCameraMount.rotation : startRot;

        Vector3 controlPoint = Vector3.Lerp(startPos, endPos, 0.5f) + Vector3.up * diveArcHeightOffset;

        float elapsed = 0f;
        while (elapsed < cameraZoomOutDuration)
        {
            elapsed += Time.deltaTime;
            float linearT = Mathf.Clamp01(elapsed / cameraZoomOutDuration);
            float easedT = EaseInOutQuintic(linearT);

            Vector3 curvedPos = EvaluateQuadraticBezier(startPos, controlPoint, endPos, easedT);
            Quaternion baseRot = Quaternion.Slerp(startRot, endRot, easedT);
            float bankAmount = Mathf.Sin(easedT * Mathf.PI) * (-diveBankAngle * 0.7f);

            targetingCamera.transform.SetPositionAndRotation(curvedPos, baseRot * Quaternion.Euler(0f, 0f, bankAmount));

            if (retroTV != null)
                retroTV.SetTransitionBlend(easedT);

            if (_rigCamera != null)
            {
                float baseFov = Mathf.Lerp(startFov, cctvFov, easedT) + (Mathf.Sin(easedT * Mathf.PI) * (diveFovPunch * 0.75f));
                float frameScale = retroTV != null ? retroTV.CurrentFrameScale : 1f;
                _rigCamera.fieldOfView = CompensateFovForFrameScale(baseFov, frameScale);
            }

            SetAmbientHumVolume(easedT);

            yield return null;
        }

        targetingCamera.transform.SetPositionAndRotation(endPos, endRot);
        if (_rigCamera != null)
            _rigCamera.fieldOfView = cctvFov;

        currentCell.EnterCCTVPreview();

        if (cctvHudRoot != null) cctvHudRoot.SetActive(true);

        StartAmbientHum(1f);
        if (retroTV != null)
            retroTV.FinishZoomOutToTV();

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        _state = SelectState.BrowsingChannels;
    }

    private static Vector3 EvaluateQuadraticBezier(Vector3 p0, Vector3 p1, Vector3 p2, float t)
    {
        float u = 1f - t;
        return (u * u * p0) + (2f * u * t * p1) + (t * t * p2);
    }

    private static float EaseInOutQuintic(float t)
    {
        return t < 0.5f
            ? 4f * t * t * t
            : 1f - Mathf.Pow(-2f * t + 2f, 3f) / 2f;
    }

    private static float CompensateFovForFrameScale(float desiredVisualFovDeg, float frameScale)
    {
        float halfRad = desiredVisualFovDeg * 0.5f * Mathf.Deg2Rad;
        float compensatedHalfRad = Mathf.Atan(Mathf.Tan(halfRad) * Mathf.Max(1f, frameScale));
        return compensatedHalfRad * 2f * Mathf.Rad2Deg;
    }

    private void StartAmbientHum(float normalizedVolume)
    {
        if (tvAmbientHumSource == null) return;
        tvAmbientHumSource.loop = true;
        tvAmbientHumSource.volume = _ambientHumMaxVolume * Mathf.Clamp01(normalizedVolume);
        if (!tvAmbientHumSource.isPlaying)
            tvAmbientHumSource.Play();
    }

    private void SetAmbientHumVolume(float normalizedVolume)
    {
        if (tvAmbientHumSource != null && tvAmbientHumSource.isPlaying)
            tvAmbientHumSource.volume = _ambientHumMaxVolume * Mathf.Clamp01(normalizedVolume);
    }

    private void StopAmbientHum()
    {
        if (tvAmbientHumSource != null && tvAmbientHumSource.isPlaying)
            tvAmbientHumSource.Stop();
    }

    private void UpdateDummyModeHUD(PrisonCellChannel cell)
    {
        if (dummyModeText != null && cell != null)
            dummyModeText.text = $"DUMMY [T]: {cell.GetCurrentDummyMode().ToString().ToUpper()}";
    }
}