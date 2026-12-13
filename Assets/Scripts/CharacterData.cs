using UnityEngine;

[CreateAssetMenu(fileName = "NewCharacterData", menuName = "Brawler/Character Data")]
public class CharacterData : ScriptableObject
{
    [Header("SkyTV / Cablevision Channel Info")]
    public string channelCode = "CH 101";
    public string characterName = "SÒ";
    public string archetypeTitle = "SHOTO // MUAY THAI";
    public string cellBlockLabel = "CELL BLOCK A - SOLITARY";
    public string nextProgramLabel = "SOULKNOCKED ARENA BOUT";
    [Range(0f, 1f)]
    [Tooltip("Higher values make the VHS tracking static heavier on this character's channel.")]
    public float vhsInterferenceLevel = 0.28f;

    [Header("Fighter Prefab & Cell Animations")]
    [Tooltip("Networked fighter prefab spawned both in the prison cell and in BattleScene.")]
    public GameObject fighterPrefab;
    [Tooltip("Animator state played while browsing channels (sitting on bed, leaning at desk, etc.).")]
    public string cellIdleStateName = "Cell_Idle";
    [Tooltip("Animator Trigger fired when the player selects this character.")]
    public string wakeUpTriggerName = "WakeUp";
    [Tooltip("Seconds to let the stand-up animation play before the camera swoops behind the fighter.")]
    public float wakeUpDuration = 0.65f;

    [Header("Health Settings")]
    public int maxHealth = 100;

    [Header("Movement Settings")]
    public float moveSpeed = 7f;
    public float bodyMass = 1f;
    public Color characterColor = Color.white;

    [Header("Combat Settings")]
    public int punchDamage = 10;
    public float punchRadius = 1.5f;
    public float knockbackForce = 5f;
    public float attackCooldown = 0.5f;
}