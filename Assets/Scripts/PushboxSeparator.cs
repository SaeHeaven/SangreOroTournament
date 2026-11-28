using UnityEngine;
using Unity.Netcode;

/// <summary>
/// Fully customizable, frame-rate independent soft pushbox separator.
/// Supports both Box and Capsule check volumes with Inspector-driven Center Offset and 3D Scale adjustments.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class PushboxSeparator : NetworkBehaviour
{
    public enum PushboxShape
    {
        Box,
        Capsule
    }

    [Header("Shape & Volume Setup")]
    [Tooltip("Choose the shape that best fits your character model's silhouette.")]
    public PushboxShape shapeType = PushboxShape.Box;

    [Tooltip("3D offset relative to the character's root transform. Adjust Y to elevate off the ground.")]
    public Vector3 centerOffset = new Vector3(0f, 1.0f, 0f);

    [Header("Box Dimensions (When Shape = Box)")]
    [Tooltip("Width (X), Height (Y), and Depth (Z) of the pushbox check volume.")]
    public Vector3 boxSize = new Vector3(0.8f, 1.8f, 0.8f);

    [Header("Capsule Dimensions (When Shape = Capsule)")]
    [Tooltip("Body contact radius of the capsule.")]
    public float capsuleRadius = 0.45f;

    [Tooltip("Total vertical height of the capsule.")]
    public float capsuleHeight = 1.8f;

    [Header("Layer & Push Tuning")]
    [Tooltip("Select the PlayerPushbox physics layer.")]
    public LayerMask pushboxLayer;

    [Tooltip("How smoothly and firmly players push apart when overlapping (Recommended: 1.5 - 3.5).")]
    public float pushStrength = 2.5f;

    private Rigidbody rb;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
    }

    private void FixedUpdate()
    {
        // Only evaluate separation on the local owner or server AI instances
        if (NetworkManager.Singleton != null && !IsOwner && !IsServer) return;

        SeparatePushboxes();
    }

    /// <summary>
    /// Evaluates overlapping pushboxes using the selected shape and applies horizontal separation.
    /// </summary>
    private void SeparatePushboxes()
    {
        Vector3 worldCenter = transform.TransformPoint(centerOffset);
        Collider[] overlaps;

        if (shapeType == PushboxShape.Box)
        {
            Vector3 halfExtents = boxSize * 0.5f;
            overlaps = Physics.OverlapBox(
                worldCenter,
                halfExtents,
                transform.rotation,
                pushboxLayer,
                QueryTriggerInteraction.Collide
            );
        }
        else
        {
            float halfHeight = Mathf.Max(0f, (capsuleHeight * 0.5f) - capsuleRadius);
            Vector3 point1 = worldCenter + Vector3.up * halfHeight;
            Vector3 point2 = worldCenter - Vector3.up * halfHeight;

            overlaps = Physics.OverlapCapsule(
                point1,
                point2,
                capsuleRadius,
                pushboxLayer,
                QueryTriggerInteraction.Collide
            );
        }

        foreach (Collider otherCol in overlaps)
        {
            // Ignore self and child colliders belonging to this player
            if (otherCol.transform.root == transform.root) continue;

            // Calculate horizontal separation vector away from enemy root
            Vector3 awayDir = transform.position - otherCol.transform.root.position;
            awayDir.y = 0f; // Force strictly horizontal push

            float distance = awayDir.magnitude;

            // Determine effective body radius based on shape setup
            float maxOverlapRadius = shapeType == PushboxShape.Box ? Mathf.Max(boxSize.x, boxSize.z) * 0.5f : capsuleRadius;

            if (distance < (maxOverlapRadius * 2f) && distance > 0.001f)
            {
                awayDir.Normalize();

                float overlapDepth = (maxOverlapRadius * 2f) - distance;
                Vector3 separationOffset = awayDir * (overlapDepth * pushStrength * Time.fixedDeltaTime);

                rb.MovePosition(rb.position + separationOffset);
            }
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0f, 1f, 0.4f, 0.8f); // Bright Cyan/Green outline
        Vector3 worldCenter = transform.TransformPoint(centerOffset);

        if (shapeType == PushboxShape.Box)
        {
            Matrix4x4 originalMatrix = Gizmos.matrix;
            Gizmos.matrix = Matrix4x4.TRS(worldCenter, transform.rotation, Vector3.one);
            Gizmos.DrawWireCube(Vector3.zero, boxSize);
            Gizmos.matrix = originalMatrix;
        }
        else
        {
            float halfHeight = Mathf.Max(0f, (capsuleHeight * 0.5f) - capsuleRadius);
            Vector3 topSphere = worldCenter + Vector3.up * halfHeight;
            Vector3 bottomSphere = worldCenter - Vector3.up * halfHeight;

            Gizmos.DrawWireSphere(topSphere, capsuleRadius);
            Gizmos.DrawWireSphere(bottomSphere, capsuleRadius);
            Gizmos.DrawLine(topSphere + Vector3.forward * capsuleRadius, bottomSphere + Vector3.forward * capsuleRadius);
            Gizmos.DrawLine(topSphere - Vector3.forward * capsuleRadius, bottomSphere - Vector3.forward * capsuleRadius);
            Gizmos.DrawLine(topSphere + Vector3.right * capsuleRadius, bottomSphere + Vector3.right * capsuleRadius);
            Gizmos.DrawLine(topSphere - Vector3.right * capsuleRadius, bottomSphere - Vector3.right * capsuleRadius);
        }
    }
}