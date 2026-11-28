using UnityEngine;

[RequireComponent(typeof(Collider))]
public class HurtboxLimb : MonoBehaviour
{
    [Header("Limb Identity")]
    public BodyPartType bodyPart;

    [Header("Damage Multipliers")]
    [Tooltip("Damage multiplier when this specific body part is struck (e.g. Head = 1.5x, Torso = 1.0x, Leg = 0.8x)")]
    public float damageMultiplier = 1.0f;

    public Health OwnerHealth { get; private set; }
    public ulong OwnerClientId => OwnerHealth != null ? OwnerHealth.OwnerClientId : 999;
// Inside HurtboxLimb.cs
private void Awake()
{
    OwnerHealth = GetComponentInParent<Health>();
    
    // Force trigger mode to prevent floor clipping and violent depenetration forces
    if (TryGetComponent<Collider>(out var col))
    {
        col.isTrigger = true;
    }
}

private void OnValidate()
{
    if (TryGetComponent<Collider>(out var col))
    {
        col.isTrigger = true;
    }
}
}