using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public class TargetingCamera : MonoBehaviour
{
    public static TargetingCamera Instance;
    // Add this inside TargetingCamera.cs
private Transform activeSocketTarget;
private float socketLockDuration = 0f;
    [Header("Target & Tracking Settings")]
    public Transform playerTarget;
    public float maxLockDistance = 30f;

    [Header("Free Orbit Settings (Unlocked)")]
    public float mouseSensitivity = 120f;
    public float minPitch = -20f;
    public float maxPitch = 60f;
    public Vector3 freeOffset = new Vector3(0f, 1.8f, -3.2f);

    [Header("Lock-On Settings")]
    public Vector3 lockOnOffset = new Vector3(0f, 1.6f, -3.2f);
    public float cameraSmoothSpeed = 8f;
    public float maxOrbitAngle = 85f;

    [Header("Juice - Force Scaling Curve")]
    public float maxReferenceForce = 22.0f;
    public float minimumForceThreshold = 1.0f;

    [Header("Juice - High-Frequency Shake Tuning")]
    public float shakeFrequency = 50.0f;
    public float traumaDecayRate = 4.2f;
    public float maxPositionalOffset = 0.10f;
    public Vector3 maxRotationalOffset = new Vector3(2.0f, 2.0f, 4.0f);

    [Header("Juice - Directional Recoil")]
    [Range(0f, 0.2f)]
    public float directionalKickWeight = 0.05f;

    [Header("Juice - Impact FOV Kick")]
    public Camera targetCamera;
    public float maxFovKick = 8.0f;
    public float fovRecoverySpeed = 18.0f;

    [Header("Juice - Guard Stress Camera Effects")]
    [Tooltip("Maximum FOV zoom-in angle (in degrees) when guard health is near 0%.")]
    public float maxGuardFovZoom = 10.0f;
    [Tooltip("Maximum trembling translation intensity when guard is about to break.")]
    public float maxGuardTrembleIntensity = 0.06f;
    [Tooltip("Frequency of guard stress tremble jitter (Hz).")]
    public float guardTrembleFrequency = 38.0f;

    // Shake & Guard Stress Runtime State
    private float shakeTrauma = 0f;
    private float currentScaledIntensity = 0f;
    private Vector3 shakeDirection = Vector3.forward;
    private Vector3 currentPosOffset;
    private Vector3 currentRotOffset;
    private float currentFOVOffset = 0f;
    private float baseFOV = 60f;

    // Target Camera Reference
    private PlayerCombat localPlayerCombat;

    // Camera Rotation & Tracking State
    private Transform lockTarget;
    private bool isLockedOn = false;
    private float pitch = 0f;
    private float yaw = 0f;
    private float lockOnOrbitAngle = 0f;
    private float lockOnPitch = 15f;

    public bool IsLockedOn => isLockedOn && lockTarget != null;
    public Transform LockTarget => lockTarget;

    private void Awake()
    {
        Instance = this;
        if (targetCamera == null) targetCamera = GetComponent<Camera>();
        if (targetCamera == null) targetCamera = Camera.main;
        if (targetCamera != null) baseFOV = targetCamera.fieldOfView;
    }

    private void Start()
    {
        Vector3 angles = transform.eulerAngles;
        pitch = angles.x;
        yaw = angles.y;
        lockOnPitch = pitch;
    }

    private void LateUpdate()
    {
        if (playerTarget == null) return;

        // --- Dynamic Grab Socket Override ---
        if (socketLockDuration > 0f && activeSocketTarget != null)
        {
            transform.position = Vector3.Lerp(transform.position, activeSocketTarget.position, Time.deltaTime * 20f);
            transform.rotation = Quaternion.Slerp(transform.rotation, activeSocketTarget.rotation, Time.deltaTime * 20f);

            socketLockDuration -= Time.deltaTime;
            return; // Bypasses normal orbit camera while grab is active
        }
        if (playerTarget == null || (playerTarget.TryGetComponent<DummyAI>(out var targetAI) && targetAI.enabled))
        {
            playerTarget = null;
            FindLocalPlayer();
            if (playerTarget == null) return;
        }

        if (localPlayerCombat == null && playerTarget != null)
        {
            localPlayerCombat = playerTarget.GetComponent<PlayerCombat>();
        }

        HandleInput();
        UpdateCameraJuice();

        if (IsLockedOn)
        {
            if (!IsTargetValid(lockTarget))
            {
                UnlockTarget();
                UpdateFreeCamera();
                return;
            }
            UpdateLockOnCamera();
        }
        else
        {
            UpdateFreeCamera();
        }

        // Apply offsets directly to calculated camera pose
        transform.position += currentPosOffset;
        transform.rotation *= Quaternion.Euler(currentRotOffset);
    }
    public void FollowGrabSocket(Transform socketTransform, float durationSeconds)
    {
        activeSocketTarget = socketTransform;
        socketLockDuration = durationSeconds;
    }
    public void TriggerHitShake(Vector3 knockbackVector, float knockbackForce)
    {
        if (knockbackForce < minimumForceThreshold) return;
        float forceRatio = Mathf.Clamp01(knockbackForce / maxReferenceForce);
        currentScaledIntensity = Mathf.Pow(forceRatio, 1.5f);
        shakeTrauma = Mathf.Clamp01(shakeTrauma + currentScaledIntensity);
        shakeDirection = knockbackVector.sqrMagnitude > 0.001f ? knockbackVector.normalized : transform.forward;
        float fovKick = currentScaledIntensity * maxFovKick;
        currentFOVOffset = -fovKick;
    }

    private void UpdateCameraJuice()
    {
        // 1. Evaluate Guard Stress (0.0 = Full Guard, 1.0 = Guard Broken)
        float guardStress = 0f;
        if (localPlayerCombat != null && localPlayerCombat.maxGuardHealth > 0f)
        {
            float guardRatio = Mathf.Clamp01(localPlayerCombat.CurrentGuardHealth / localPlayerCombat.maxGuardHealth);
            guardStress = 1.0f - guardRatio; // Increases as guard health depletes
        }

        // 2. Continuous Tremble rumble driven by Guard Stress
        Vector3 guardTrembleOffset = Vector3.zero;
        if (guardStress > 0.05f)
        {
            float seed = Time.time * guardTrembleFrequency;
            float stressIntensity = Mathf.Pow(guardStress, 1.8f); // Exponential curve so rumble peaks near break
            float trembleX = (Mathf.PerlinNoise(seed, 10f) - 0.5f) * 2f * maxGuardTrembleIntensity * stressIntensity;
            float trembleY = (Mathf.PerlinNoise(20f, seed) - 0.5f) * 2f * maxGuardTrembleIntensity * stressIntensity;
            guardTrembleOffset = new Vector3(trembleX, trembleY, 0f);
        }

        // 3. Hit Impact Shake Decay
        if (shakeTrauma > 0f)
        {
            float p = shakeTrauma * shakeTrauma;
            float seed = Time.time * shakeFrequency;

            float posX = (Mathf.PerlinNoise(seed, 0f) - 0.5f) * 2f;
            float posY = (Mathf.PerlinNoise(0f, seed) - 0.5f) * 2f;
            Vector3 localKick = transform.InverseTransformDirection(shakeDirection) * directionalKickWeight;
            Vector3 rawPosOffset = (new Vector3(posX, posY, 0f) * maxPositionalOffset * p * currentScaledIntensity)
                                 + (localKick * p * currentScaledIntensity);
            
            currentPosOffset = Vector3.ClampMagnitude(rawPosOffset, maxPositionalOffset) + guardTrembleOffset;

            float rotPitch = (Mathf.PerlinNoise(seed + 10f, 0f) - 0.5f) * 2f * maxRotationalOffset.x * p * currentScaledIntensity;
            float rotYaw   = (Mathf.PerlinNoise(0f, seed + 20f) - 0.5f) * 2f * maxRotationalOffset.y * p * currentScaledIntensity;
            float rotRoll  = (Mathf.PerlinNoise(seed + 30f, seed + 40f) - 0.5f) * 2f * maxRotationalOffset.z * p * currentScaledIntensity;
            currentRotOffset = new Vector3(rotPitch, rotYaw, rotRoll);

            shakeTrauma = Mathf.Max(0f, shakeTrauma - Time.deltaTime * traumaDecayRate);
        }
        else
        {
            currentPosOffset = Vector3.Lerp(currentPosOffset, guardTrembleOffset, Time.deltaTime * 25f);
            currentRotOffset = Vector3.Lerp(currentRotOffset, Vector3.zero, Time.deltaTime * 25f);
        }

        // 4. FOV Calculation (Combines Base FOV + Hit Kick + Guard Stress Zoom)
        if (targetCamera != null)
        {
            currentFOVOffset = Mathf.Lerp(currentFOVOffset, 0f, Time.deltaTime * fovRecoverySpeed);
            float guardFovZoom = guardStress * maxGuardFovZoom; // Zooms camera in as guard depletes
            targetCamera.fieldOfView = baseFOV + currentFOVOffset - guardFovZoom;
        }
    }

    private void HandleInput()
    {
        if (Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame)
        {
            if (isLockedOn) UnlockTarget();
            else TryLockOn();
        }
    }

    private void TryLockOn()
    {
        Camera mainCam = Camera.main;
        if (mainCam == null) return;

        Health[] potentialTargets = GameObject.FindObjectsByType<Health>(FindObjectsSortMode.None);
        Transform bestTarget = null;
        float closestToCenterScore = float.MaxValue;

        foreach (var health in potentialTargets)
        {
            if (health.isDead.Value) continue;
            if (health.transform == playerTarget || health.transform.IsChildOf(playerTarget)) continue;

            float dist = Vector3.Distance(playerTarget.position, health.transform.position);
            if (dist > maxLockDistance) continue;

            Vector3 viewportPos = mainCam.WorldToViewportPoint(health.transform.position);
            if (viewportPos.z > 0)
            {
                float screenDist = Vector2.Distance(new Vector2(viewportPos.x, viewportPos.y), new Vector2(0.5f, 0.5f));
                if (screenDist < closestToCenterScore)
                {
                    closestToCenterScore = screenDist;
                    bestTarget = health.transform;
                }
            }
        }

        if (bestTarget != null)
        {
            lockTarget = bestTarget;
            isLockedOn = true;
            lockOnOrbitAngle = 0f;
            lockOnPitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        }
    }

    public void UnlockTarget()
    {
        isLockedOn = false;
        lockTarget = null;
    }

    private bool IsTargetValid(Transform target)
    {
        if (target == null || !target.gameObject.activeInHierarchy) return false;
        if (target.TryGetComponent<Health>(out var hp) && hp.isDead.Value) return false;
        if (Vector3.Distance(playerTarget.position, target.position) > maxLockDistance + 5f) return false;
        return true;
    }

    private void UpdateFreeCamera()
    {
        if (Mouse.current != null)
        {
            Vector2 mouseDelta = Mouse.current.delta.ReadValue();
            yaw += mouseDelta.x * mouseSensitivity * 0.001f;
            pitch -= mouseDelta.y * mouseSensitivity * 0.001f;
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        }

        Quaternion targetRotation = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 targetPosition = playerTarget.position + targetRotation * freeOffset;

        transform.position = Vector3.Lerp(transform.position, targetPosition, Time.deltaTime * cameraSmoothSpeed);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, Time.deltaTime * cameraSmoothSpeed);
    }

    private void UpdateLockOnCamera()
    {
        if (Mouse.current != null)
        {
            Vector2 mouseDelta = Mouse.current.delta.ReadValue();
            lockOnOrbitAngle += mouseDelta.x * mouseSensitivity * 0.001f;
            lockOnOrbitAngle = Mathf.Clamp(lockOnOrbitAngle, -maxOrbitAngle, maxOrbitAngle);
            lockOnPitch -= mouseDelta.y * mouseSensitivity * 0.001f;
            lockOnPitch = Mathf.Clamp(lockOnPitch, minPitch, maxPitch);
        }

        Vector3 playerPos = playerTarget.position;
        Vector3 enemyPos = lockTarget.position;

        Vector3 dirToEnemy = (enemyPos - playerPos);
        dirToEnemy.y = 0f;
        if (dirToEnemy.sqrMagnitude < 0.001f) dirToEnemy = transform.forward;
        dirToEnemy.Normalize();

        Quaternion orbitRotation = Quaternion.AngleAxis(lockOnOrbitAngle, Vector3.up);
        Vector3 camBackDir = orbitRotation * (-dirToEnemy);

        float camDistance = Mathf.Abs(lockOnOffset.z);
        float heightOffset = lockOnOffset.y + (Mathf.Sin(lockOnPitch * Mathf.Deg2Rad) * 1.5f);

        Vector3 desiredPosition = playerPos + (camBackDir * camDistance) + (Vector3.up * heightOffset);
        transform.position = Vector3.Lerp(transform.position, desiredPosition, Time.deltaTime * cameraSmoothSpeed);

        Vector3 lookAtPoint = (playerPos + enemyPos) * 0.5f + Vector3.up * 1.2f;
        Quaternion targetLookRotation = Quaternion.LookRotation(lookAtPoint - transform.position);

        transform.rotation = Quaternion.Slerp(transform.rotation, targetLookRotation, Time.deltaTime * cameraSmoothSpeed);

        Vector3 euler = transform.eulerAngles;
        yaw = euler.y;
        pitch = euler.x;
    }

    private void FindLocalPlayer()
    {
        PlayerController[] players = GameObject.FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        foreach (var p in players)
        {
            if (p.IsOwner)
            {
                if (p.TryGetComponent<DummyAI>(out var ai) && ai.enabled) continue;
                playerTarget = p.transform;
                break;
            }
        }
    }
    /// <summary>
    /// Snaps camera FOV inward sharply for parry impact, recovering rapidly.
    /// </summary>
    public void TriggerParryZoom(float zoomAmountDegrees = 14f, float shakeIntensity = 12f)
    {
        currentFOVOffset = -zoomAmountDegrees;
        currentScaledIntensity = 1.0f;
        shakeTrauma = 1.0f;
        shakeDirection = transform.forward * 2f;
    }
    /// <summary>
    /// Aligns internal pitch and yaw with the camera's current orientation after a scripted transition.
    /// </summary>
    public void SyncAnglesFromTransform(float targetPitch, float targetYaw)
    {
        pitch = Mathf.Clamp(targetPitch, minPitch, maxPitch);
        yaw = targetYaw;
        lockOnPitch = pitch;
        lockOnOrbitAngle = 0f;
        localPlayerCombat = playerTarget != null ? playerTarget.GetComponent<PlayerCombat>() : null;
    }
}