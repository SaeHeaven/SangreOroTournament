using UnityEngine;
using UnityEngine.InputSystem;

public class SunEyeTracker : MonoBehaviour
{
    public enum TrackingMode
    {
        MostDamagedPlayer,
        MouseCursor
    }

    [Header("Mode")]
    public TrackingMode trackingMode = TrackingMode.MostDamagedPlayer;

    [Header("Cursor Tracking Settings")]
    [Tooltip("Camera used to project the cursor into 3D space. Defaults to Camera.main if empty.")]
    public Camera menuCamera;
    [Tooltip("Distance in front of the Sun (along camera forward) where the cursor target sits.")]
    public float cursorPlaneDistance = 6f;

    [Header("Eye Bone References")]
    public Transform leftEyeBone;
    public Transform rightEyeBone;

    [Header("Targeting Settings")]
    public Vector3 targetAimOffset = new Vector3(0f, 1.2f, 0f);
    public float targetScanInterval = 0.25f;
    public float eyeTurnSpeed = 10f;

    [Header("Axis & Limits")]
    [Tooltip("Which local axis of your eye bone points out of the pupil in Rest Pose? Usually +Y or -Z for Blender exports.")]
    public Vector3 localPupilAxis = Vector3.up;
    [Range(5f, 85f)]
    public float maxEyeAngle = 45f;
    public bool ignoreDummyBots = false;

    private Transform currentTarget;
    private Quaternion leftNeutralLocalRot;
    private Quaternion rightNeutralLocalRot;
    private float scanTimer;

    private void Start()
    {
        if (leftEyeBone != null) leftNeutralLocalRot = leftEyeBone.localRotation;
        if (rightEyeBone != null) rightNeutralLocalRot = rightEyeBone.localRotation;
        if (menuCamera == null) menuCamera = Camera.main;
    }

    private void Update()
    {
        if (trackingMode == TrackingMode.MostDamagedPlayer)
        {
            scanTimer -= Time.deltaTime;
            if (scanTimer <= 0f)
            {
                scanTimer = targetScanInterval;
                FindMostDamagedPlayer();
            }
        }
    }

    private void LateUpdate()
    {
        if (trackingMode == TrackingMode.MouseCursor)
        {
            if (TryGetCursorWorldPoint(out Vector3 cursorWorldPos))
            {
                AimEyeAtPoint(leftEyeBone, leftNeutralLocalRot, cursorWorldPos);
                AimEyeAtPoint(rightEyeBone, rightNeutralLocalRot, cursorWorldPos);
            }
            else
            {
                ReturnEyeToNeutral(leftEyeBone, leftNeutralLocalRot);
                ReturnEyeToNeutral(rightEyeBone, rightNeutralLocalRot);
            }
            return;
        }

        // Default BattleScene behavior
        if (currentTarget == null)
        {
            ReturnEyeToNeutral(leftEyeBone, leftNeutralLocalRot);
            ReturnEyeToNeutral(rightEyeBone, rightNeutralLocalRot);
            return;
        }

        Vector3 aimPoint = currentTarget.position + targetAimOffset;
        AimEyeAtPoint(leftEyeBone, leftNeutralLocalRot, aimPoint);
        AimEyeAtPoint(rightEyeBone, rightNeutralLocalRot, aimPoint);
    }

    private bool TryGetCursorWorldPoint(out Vector3 worldPoint)
    {
        worldPoint = Vector3.zero;
        if (menuCamera == null) menuCamera = Camera.main;
        if (menuCamera == null || Mouse.current == null) return false;

        Vector2 screenPos = Mouse.current.position.ReadValue();
        // Project screen coordinates onto a virtual plane in front of the Sun
        float depth = Vector3.Distance(menuCamera.transform.position, transform.position) - cursorPlaneDistance;
        depth = Mathf.Max(1.5f, depth);

        Ray ray = menuCamera.ScreenPointToRay(screenPos);
        worldPoint = ray.GetPoint(depth);
        return true;
    }

    private void FindMostDamagedPlayer()
    {
        Health[] allPlayers = FindObjectsByType<Health>(FindObjectsSortMode.None);
        Transform bestTarget = null;
        int highestDamage = -1;
        float closestDistSqr = float.MaxValue;

        foreach (Health hp in allPlayers)
        {
            if (hp == null || hp.isDead.Value) continue;
            if (hp.transform.root == transform.root) continue;
            if (ignoreDummyBots && hp.TryGetComponent<DummyAI>(out var ai) && ai.enabled)
                continue;

            int dmg = hp.AccumulatedDamage;
            float distSqr = (hp.transform.position - transform.position).sqrMagnitude;

            if (dmg > highestDamage || (dmg == highestDamage && distSqr < closestDistSqr))
            {
                highestDamage = dmg;
                closestDistSqr = distSqr;
                bestTarget = hp.transform;
            }
        }

        currentTarget = bestTarget;
    }

    private void AimEyeAtPoint(Transform eyeBone, Quaternion neutralLocalRot, Vector3 worldTargetPos)
    {
        if (eyeBone == null) return;

        Vector3 dirToTargetWorld = (worldTargetPos - eyeBone.position).normalized;
        if (dirToTargetWorld.sqrMagnitude < 0.001f) return;

        Transform parent = eyeBone.parent;
        Quaternion neutralWorldRot = parent != null ? parent.rotation * neutralLocalRot : neutralLocalRot;
        Vector3 neutralPupilWorldDir = neutralWorldRot * localPupilAxis.normalized;

        Quaternion swingWorld = Quaternion.FromToRotation(neutralPupilWorldDir, dirToTargetWorld);
        Quaternion targetWorldRot = swingWorld * neutralWorldRot;

        Quaternion desiredLocalRot = parent != null
            ? Quaternion.Inverse(parent.rotation) * targetWorldRot
            : targetWorldRot;

        float angleFromNeutral = Quaternion.Angle(neutralLocalRot, desiredLocalRot);
        if (angleFromNeutral > maxEyeAngle)
        {
            desiredLocalRot = Quaternion.Slerp(neutralLocalRot, desiredLocalRot, maxEyeAngle / angleFromNeutral);
        }

        eyeBone.localRotation = Quaternion.Slerp(eyeBone.localRotation, desiredLocalRot, Time.deltaTime * eyeTurnSpeed);
    }

    private void ReturnEyeToNeutral(Transform eyeBone, Quaternion neutralLocalRot)
    {
        if (eyeBone == null) return;
        eyeBone.localRotation = Quaternion.Slerp(eyeBone.localRotation, neutralLocalRot, Time.deltaTime * eyeTurnSpeed);
    }

    private void OnDrawGizmos()
    {
        DrawEyeRay(leftEyeBone, Color.cyan);
        DrawEyeRay(rightEyeBone, Color.magenta);
    }

    private void DrawEyeRay(Transform eyeBone, Color col)
    {
        if (eyeBone == null) return;
        Gizmos.color = col;
        Vector3 worldPupilDir = eyeBone.rotation * localPupilAxis.normalized;
        Gizmos.DrawRay(eyeBone.position, worldPupilDir * 3f);
    }
}