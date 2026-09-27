using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public class TargetingCamera : MonoBehaviour
{
    public static TargetingCamera Instance;

    [Header("Target & Tracking Settings")]
    public Transform playerTarget;
    public float maxLockDistance = 30f;

    [Header("Free Orbit Settings (Unlocked)")]
    public float mouseSensitivity = 120f;
    public float minPitch = -20f;
    public float maxPitch = 60f;
    public Vector3 freeOffset = new Vector3(0f, 1.8f, -3.2f);

    [Header("Lock-On Shoulder Settings")]
    public Vector3 shoulderOffset = new Vector3(0.8f, 1.6f, -2.8f);
    public float shoulderSwapSpeed = 4f;
    public float cameraSmoothSpeed = 8f;
    [Tooltip("Distance threshold before shoulder swaps side. Prevents rapid flipping when facing directly ahead.")]
    public float shoulderDeadzone = 0.4f;

    [Header("Fighting Game Side-View Transition")]
    [Tooltip("Max angle camera orbits toward a side-view fighting perspective when close to enemy.")]
    [Range(0f, 80f)]
    public float maxSideAngle = 45f;
    [Tooltip("Distance at which side-view angle is maximized (close combat).")]
    public float minDistance = 2.5f;
    [Tooltip("Distance at which side-view angle starts blending in.")]
    public float maxDistance = 12f;

    // Internal State
    private Transform lockTarget;
    private bool isLockedOn = false;
    private float pitch = 0f;
    private float yaw = 0f;
    private float currentShoulderX;
    private float targetShoulderX;

    public bool IsLockedOn => isLockedOn && lockTarget != null;
    public Transform LockTarget => lockTarget;

    private void Awake()
    {
        Instance = this;
        currentShoulderX = shoulderOffset.x;
        targetShoulderX = shoulderOffset.x;
    }

    private void Start()
    {
        Vector3 angles = transform.eulerAngles;
        pitch = angles.x;
        yaw = angles.y;
    }

    private void LateUpdate()
    {
        // Reject target if missing or if it's an AI Dummy
        if (playerTarget == null || (playerTarget.TryGetComponent<DummyAI>(out var targetAI) && targetAI.enabled))
        {
            playerTarget = null;
            FindLocalPlayer();
            if (playerTarget == null) return;
        }

        HandleInput();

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
    }

    private void HandleInput()
    {
        if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
        {
            if (isLockedOn)
            {
                UnlockTarget();
            }
            else
            {
                TryLockOn();
            }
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
            Debug.Log($"[TargetingCamera] Locked onto enemy: {lockTarget.name}");
        }
    }

    public void UnlockTarget()
    {
        isLockedOn = false;
        lockTarget = null;
        Debug.Log("[TargetingCamera] Lock-On Released");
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
        Vector3 playerPos = playerTarget.position;
        Vector3 enemyPos = lockTarget.position;

        Vector3 dirToEnemy = (enemyPos - playerPos);
        dirToEnemy.y = 0f;
        float distance = dirToEnemy.magnitude;
        if (distance < 0.001f) distance = 0.001f;
        dirToEnemy.Normalize();

        // 1. Calculate side-view transition angle based on distance
        float distanceFactor = 1f - Mathf.Clamp01((distance - minDistance) / Mathf.Max(0.1f, maxDistance - minDistance));
        float currentSideAngle = distanceFactor * maxSideAngle;

        // 2. SHOULDER SWAP HYSTERESIS DEADZONE
        Vector3 localEnemyPos = playerTarget.InverseTransformPoint(enemyPos);
        if (localEnemyPos.x > shoulderDeadzone)
        {
            targetShoulderX = -shoulderOffset.x; // Enemy to right -> Cam over left shoulder
        }
        else if (localEnemyPos.x < -shoulderDeadzone)
        {
            targetShoulderX = shoulderOffset.x;  // Enemy to left -> Cam over right shoulder
        }
        // If within deadzone, targetShoulderX stays unchanged to avoid flipping!

        currentShoulderX = Mathf.Lerp(currentShoulderX, targetShoulderX, Time.deltaTime * shoulderSwapSpeed);

        // 3. Dynamic orbit calculation
        float sideSign = (currentShoulderX < 0f) ? 1f : -1f;
        Quaternion sideRotation = Quaternion.AngleAxis(currentSideAngle * sideSign, Vector3.up);
        Vector3 camDir = sideRotation * (-dirToEnemy);

        Vector3 dynamicShoulderOffset = new Vector3(currentShoulderX, shoulderOffset.y, 0f);
        Quaternion camBaseRot = Quaternion.LookRotation(dirToEnemy);

        Vector3 desiredPosition = playerPos + (camBaseRot * dynamicShoulderOffset) + (camDir * Mathf.Abs(shoulderOffset.z));

        // Smooth position and look-at rotation
        transform.position = Vector3.Lerp(transform.position, desiredPosition, Time.deltaTime * cameraSmoothSpeed);

        Vector3 lookAtPoint = (playerPos + enemyPos) * 0.5f + Vector3.up * 1.2f;
        Quaternion targetLookRotation = Quaternion.LookRotation(lookAtPoint - transform.position);

        transform.rotation = Quaternion.Slerp(transform.rotation, targetLookRotation, Time.deltaTime * cameraSmoothSpeed);

        // Keep internal pitch/yaw synced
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
                Debug.Log($"[TargetingCamera] Attached to Human Player: {p.gameObject.name}");
                break;
            }
        }
    }
}