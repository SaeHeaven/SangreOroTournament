using UnityEngine;

public enum AttackTier
{
    Light,
    Medium,
    Heavy,
    Special
}

[System.Serializable]
public struct TierStats
{
    public int baseDamage;
    public float baseKnockbackForce;
    public float knockbackScaling;
}

[CreateAssetMenu(fileName = "MoveTierConfig", menuName = "Brawler/Move Tier Config")]
public class MoveTierConfig : ScriptableObject
{
    [Header("Tier Defaults")]
    public TierStats lightTier = new TierStats { baseDamage = 8,  baseKnockbackForce = 2.5f, knockbackScaling = 0.05f };
    public TierStats mediumTier = new TierStats { baseDamage = 16, baseKnockbackForce = 6.0f, knockbackScaling = 0.12f };
    public TierStats heavyTier  = new TierStats { baseDamage = 26, baseKnockbackForce = 12.0f, knockbackScaling = 0.22f };
    public TierStats specialTier = new TierStats { baseDamage = 32, baseKnockbackForce = 16.0f, knockbackScaling = 0.28f };

    public TierStats GetStats(AttackTier tier)
    {
        return tier switch
        {
            AttackTier.Light   => lightTier,
            AttackTier.Medium  => mediumTier,
            AttackTier.Heavy   => heavyTier,
            AttackTier.Special => specialTier,
            _                  => lightTier
        };
    }
}