using UnityEngine;

[CreateAssetMenu(fileName = "NewCharacterData", menuName = "Brawler/Character Data")]
public class CharacterData : ScriptableObject
{
    [Header("Health Settings")]
    public int maxHealth = 100; // Add this
    [Header("Movement Settings")]
    public float moveSpeed = 7f;
    public float bodyMass = 1f;
    public Color characterColor = Color.white;

    [Header("Combat Settings")]
    public int punchDamage = 10;
    public float punchRadius = 1.5f;     // Small for normal, Large for Heavy
    public float knockbackForce = 5f;
    public float attackCooldown = 0.5f; // Fast for normal, Slow for Heavy
}