using UnityEngine;

[DefaultExecutionOrder(100)] // Runs right after TargetingCamera sets CameraRig's desired position
public class CameraWallCollision : MonoBehaviour
{
    [Header("Target Reference")]
    [Tooltip("Leave empty to automatically read playerTarget from TargetingCamera on this GameObject.")]
    public Transform target;
    [Tooltip("Height offset from the character's feet to their chest/head (prevents the spherecast from hitting the floor).")]
    public float pivotHeightOffset = 1.35f;

    [Header("Wall Collision Geometry")]
    [Tooltip("Layers treated as solid walls/obstacles (uncheck Player, Enemy, Hurtbox, and Ignore Raycast).")]
    public LayerMask wallLayers = ~0;
    [Tooltip("Thickness of the camera collision sphere (keep slightly larger than Camera Near Clip Plane).")]
    public float collisionRadius = 0.25f;
    [Tooltip("Closest the camera can get to the character when backed into a corner.")]
    public float minDistanceFromPivot = 0.45f;
    [Tooltip("Small buffer kept between the camera lens and the wall surface.")]
    public float wallPadding = 0.08f;

    [Header("Smoothing")]
    [Tooltip("How fast the camera pulls inward when a wall gets behind you (high = zero clipping).")]
    public float snapInSpeed = 50f;
    [Tooltip("How smoothly the camera glides back out once the wall is no longer behind you.")]
    public float pullOutSpeed = 8f;

    private TargetingCamera _targetingCamera;
    private readonly RaycastHit[] _hitBuffer = new RaycastHit[16];
    private float _currentDistance = -1f;

    private void Awake()
    {
        _targetingCamera = GetComponent<TargetingCamera>();
    }

    private void LateUpdate()
    {
        // Yield while browsing CCTV cameras or diving into the TV screen
        if (_targetingCamera != null && !_targetingCamera.enabled)
        {
            _currentDistance = -1f;
            return;
        }

        Transform activeTarget = target != null
            ? target
            : (_targetingCamera != null ? _targetingCamera.playerTarget : null);

        if (activeTarget == null)
        {
            _currentDistance = -1f;
            return;
        }

        Vector3 pivot = activeTarget.position + Vector3.up * pivotHeightOffset;
        Vector3 desiredCameraPos = transform.position;
        Vector3 toCamera = desiredCameraPos - pivot;
        float desiredDistance = toCamera.magnitude;

        if (desiredDistance <= 0.001f)
            return;

        Vector3 direction = toCamera / desiredDistance;

        if (_currentDistance < 0f)
            _currentDistance = desiredDistance;

        // Cast a sphere from the fighter's chest/head out toward the desired camera position
        int hitCount = Physics.SphereCastNonAlloc(
            pivot,
            collisionRadius,
            direction,
            _hitBuffer,
            desiredDistance,
            wallLayers,
            QueryTriggerInteraction.Ignore
        );

        float closestSafeDistance = desiredDistance;
        Transform targetRoot = activeTarget.root;

        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = _hitBuffer[i];
            if (hit.collider == null) continue;

            // Ignore the fighter's own CharacterController and body colliders
            if (hit.collider.transform.root == targetRoot) continue;

            float safeDist = Mathf.Max(minDistanceFromPivot, hit.distance - wallPadding);
            if (safeDist < closestSafeDistance)
            {
                closestSafeDistance = safeDist;
            }
        }

        // Snap inward fast so the camera never clips into a wall; glide back out smoothly when clear
        float blendSpeed = closestSafeDistance < _currentDistance ? snapInSpeed : pullOutSpeed;
        _currentDistance = Mathf.Lerp(_currentDistance, closestSafeDistance, 1f - Mathf.Exp(-blendSpeed * Time.deltaTime));

        transform.position = pivot + direction * _currentDistance;
    }

    private void OnDrawGizmosSelected()
    {
        Transform activeTarget = target != null
            ? target
            : (_targetingCamera != null ? _targetingCamera.playerTarget : null);

        if (activeTarget == null) return;

        Vector3 pivot = activeTarget.position + Vector3.up * pivotHeightOffset;
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(pivot, 0.1f);
        Gizmos.DrawLine(pivot, transform.position);
        Gizmos.DrawWireSphere(transform.position, collisionRadius);
    }
}