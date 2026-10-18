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

    [Header("Lock-On Settings")]
    public Vector3 lockOnOffset = new Vector3(0f, 1.6f, -3.2f);
    public float cameraSmoothSpeed = 8f;
    [Tooltip("Maximum angle (in degrees) the camera can orbit to the left or right of the enemy line.")]
    public float maxOrbitAngle = 85f;

    // Internal State
    private Transform lockTarget;
    private bool isLockedOn = false;
    private float pitch = 0f;
    private float yaw = 0f;

    // Lock-On Manual Mouse Control
    private float lockOnOrbitAngle = 0f; // Horizontal orbit angle (-85 to +85 degrees)
    private float lockOnPitch = 15f;      // Vertical angle / height

    public bool IsLockedOn => isLockedOn && lockTarget != null;
    public Transform LockTarget => lockTarget;

    private void Awake()
    {
        Instance = this;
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

            // Reset lock-on orbit to start centered behind the player looking at enemy
            lockOnOrbitAngle = 0f;
            lockOnPitch = Mathf.Clamp(pitch, minPitch, maxPitch);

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
        // 1. READ MOUSE INPUT FOR MANUAL LOCK-ON ORBIT AND HEIGHT
        if (Mouse.current != null)
        {
            Vector2 mouseDelta = Mouse.current.delta.ReadValue();

            // Horizontal mouse moves camera left or right around the line connecting player & enemy
            lockOnOrbitAngle += mouseDelta.x * mouseSensitivity * 0.001f;
            lockOnOrbitAngle = Mathf.Clamp(lockOnOrbitAngle, -maxOrbitAngle, maxOrbitAngle);

            // Vertical mouse moves camera height up or down
            lockOnPitch -= mouseDelta.y * mouseSensitivity * 0.001f;
            lockOnPitch = Mathf.Clamp(lockOnPitch, minPitch, maxPitch);
        }

        Vector3 playerPos = playerTarget.position;
        Vector3 enemyPos = lockTarget.position;

        Vector3 dirToEnemy = (enemyPos - playerPos);
        dirToEnemy.y = 0f;
        if (dirToEnemy.sqrMagnitude < 0.001f) dirToEnemy = transform.forward;
        dirToEnemy.Normalize();

        // 2. COMPUTE ORBIT POSITION RELATIVE TO PLAYER-ENEMY LINE
        // Angle = 0: Directly behind player looking at enemy
        // Positive angle: Orbits right towards side-view
        // Negative angle: Orbits left towards side-view
        Quaternion orbitRotation = Quaternion.AngleAxis(lockOnOrbitAngle, Vector3.up);
        Vector3 camBackDir = orbitRotation * (-dirToEnemy);

        float camDistance = Mathf.Abs(lockOnOffset.z);
        float heightOffset = lockOnOffset.y + (Mathf.Sin(lockOnPitch * Mathf.Deg2Rad) * 1.5f);

        Vector3 desiredPosition = playerPos + (camBackDir * camDistance) + (Vector3.up * heightOffset);

        // 3. APPLY SMOOTH POSITION AND LOOK-AT FOCUS
        transform.position = Vector3.Lerp(transform.position, desiredPosition, Time.deltaTime * cameraSmoothSpeed);

        Vector3 lookAtPoint = (playerPos + enemyPos) * 0.5f + Vector3.up * 1.2f;
        Quaternion targetLookRotation = Quaternion.LookRotation(lookAtPoint - transform.position);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetLookRotation, Time.deltaTime * cameraSmoothSpeed);

        // Keep free camera rotation values synced so unlocking feels seamless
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