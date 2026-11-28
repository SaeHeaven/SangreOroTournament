using System.Collections.Generic;
using UnityEngine;

public class HitboxLimb : MonoBehaviour
{
    public BodyPartType bodyPart;
    private PlayerCombat ownerCombat;
    private Collider hitboxCollider;
    private readonly HashSet<Health> hitVictimsThisSwing = new();

    private void Awake()
    {
        ownerCombat = GetComponentInParent<PlayerCombat>();
        hitboxCollider = GetComponent<Collider>();
        if (hitboxCollider != null)
        {
            hitboxCollider.isTrigger = true;
            hitboxCollider.enabled = false;
        }
    }

    public void ActivateHitbox(float thicknessMultiplier = 1.2f)
    {
        hitVictimsThisSwing.Clear();
        if (hitboxCollider != null)
        {
            hitboxCollider.enabled = true;
            CheckOverlapImmediate(thicknessMultiplier);
        }
    }

    public void DeactivateHitbox()
    {
    // DO NOT clear hitVictimsThisSwing here — it gets cleared mid-swing by
    // TriggerLocalHitstop → DisableAllLimbHitboxes → DeactivateHitbox, which
    // happens while CheckOverlapImmediate's foreach is still iterating.
        if (hitboxCollider != null)
        {
            hitboxCollider.enabled = false;
        }
    }

    private void CheckOverlapImmediate(float thicknessMultiplier)
    {
        if (hitboxCollider == null || ownerCombat == null || !ownerCombat.IsOwner) return;

        Collider[] overlappingColliders;

        if (hitboxCollider is BoxCollider box)
        {
            Vector3 center = transform.TransformPoint(box.center);
            Vector3 halfExtents = Vector3.Scale(box.size * 0.5f, transform.lossyScale) * thicknessMultiplier;
            overlappingColliders = Physics.OverlapBox(center, halfExtents, transform.rotation, ~0, QueryTriggerInteraction.Collide);
        }
        else if (hitboxCollider is SphereCollider sphere)
        {
            Vector3 center = transform.TransformPoint(sphere.center);
            float maxScale = Mathf.Max(transform.lossyScale.x, Mathf.Max(transform.lossyScale.y, transform.lossyScale.z));
            float radius = sphere.radius * maxScale * thicknessMultiplier;
            overlappingColliders = Physics.OverlapSphere(center, radius, ~0, QueryTriggerInteraction.Collide);
        }
        else
        {
            Vector3 center = transform.position;
            overlappingColliders = Physics.OverlapSphere(center, 1.5f * thicknessMultiplier, ~0, QueryTriggerInteraction.Collide);
        }

        foreach (Collider col in overlappingColliders)
        {
            ProcessHit(col);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        ProcessHit(other);
    }

    private void OnTriggerStay(Collider other)
    {
        ProcessHit(other);
    }

    private void ProcessHit(Collider other)
    {
        if (ownerCombat == null || !ownerCombat.IsOwner) return;

        // 1. Early-exit if the target is NOT a valid HurtboxLimb (ignores stage/terrain meshes)
        HurtboxLimb hurtbox = other.GetComponentInParent<HurtboxLimb>();
        if (hurtbox == null) hurtbox = other.GetComponent<HurtboxLimb>();
        if (hurtbox == null) return;

        Health victimHealth = hurtbox.OwnerHealth;
        if (victimHealth == null || victimHealth.gameObject == ownerCombat.gameObject) return;

        // 2. Ensure exact 1-hit per target per attack swing
        if (hitVictimsThisSwing.Contains(victimHealth)) return;
        hitVictimsThisSwing.Add(victimHealth);

        // 3. Compute impact point safely after target verification
        Vector3 impactPoint = GetSafeClosestPoint(other, transform.position);

        ownerCombat.RegisterLimbHit(hurtbox, bodyPart, impactPoint);
    }

    /// <summary>
    /// Safely calculates closest point without throwing exceptions on concave MeshColliders.
    /// </summary>
    private Vector3 GetSafeClosestPoint(Collider col, Vector3 referencePoint)
    {
        if (col is BoxCollider || col is SphereCollider || col is CapsuleCollider || (col is MeshCollider mc && mc.convex))
        {
            return col.ClosestPoint(referencePoint);
        }
        return col.bounds.ClosestPoint(referencePoint);
    }
}