using Unity.Netcode;
using UnityEngine;

public class Health : NetworkBehaviour
{
    [Header("Smash-Style Damage Network State")]
    public NetworkVariable<int> accumulatedDamagePercent = new NetworkVariable<int>(0);
    public NetworkVariable<ulong> lastHitterId = new NetworkVariable<ulong>(999);
    public NetworkVariable<bool> isDead = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private float lastHitTime;
    private const float KILL_CREDIT_TIME = 7f;

    public int AccumulatedDamage => accumulatedDamagePercent.Value;

    public void InitializeHealth(int startingPercent = 0)
    {
        if (!IsServer) return;
        accumulatedDamagePercent.Value = startingPercent;
        lastHitterId.Value = 999;
        isDead.Value = false;
    }

public void TakeDamage(
    int amount, 
    Vector3 knockbackDir, 
    float force, 
    ulong attackerNetObjId, 
    int hitstopFrames = 4, 
    int hitstunFrames = 21, 
    BodyPartType struckBodyPart = BodyPartType.Torso,
    BodyPartType attackingLimb = BodyPartType.RightHand,
    Vector3 attackerPosition = default,
    bool isUnblockable = false)
{
    if (!IsServer || isDead.Value) return;

    PlayerCombat combat = GetComponent<PlayerCombat>();

    // 1. Invulnerability Check
    if (combat != null && combat.IsInvulnerable) return;

    // Track last hitter client ID for scoring
    if (NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(attackerNetObjId, out var attackerObj))
    {
        ulong attackerClientId = attackerObj.OwnerClientId;
        if (attackerClientId != OwnerClientId)
        {
            lastHitterId.Value = attackerClientId;
            lastHitTime = Time.time;
        }
    }

    // 2. Diamond Stance Armor Check
    if (combat != null && combat.CheckIsArmored() && !isUnblockable)
    {
        int reducedDamage = Mathf.RoundToInt(amount * 0.5f);
        accumulatedDamagePercent.Value += reducedDamage;
        combat.TriggerMaskShatter(attackerNetObjId);
        return;
    }

    // 3. Fallback position resolution
    if (attackerPosition == default)
    {
        attackerPosition = transform.position - knockbackDir;
    }

    PlayerController controller = GetComponent<PlayerController>();
    bool wasCrouching = controller != null && controller.IsCrouching;

    // Block & Parry Checking Pipeline
    bool isParry = false;
    bool isBlocked = !isUnblockable && combat != null && combat.CheckIsBlocking(attackingLimb, attackerPosition, out isParry);

    if (isBlocked && combat != null)
    {
        if (isParry)
        {
            // PERFECT PARRY: Dizzy & hitstop the ATTACKER directly via NetworkObjectId
            if (NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(attackerNetObjId, out var attackerNetObj))
            {
                if (attackerNetObj.TryGetComponent<PlayerCombat>(out var attackerCombat))
                {
                    attackerCombat.TriggerGuardBreakClientRpc(120); // 120 frames dizzy on attacker
                    attackerCombat.TriggerLocalHitstopClientRpc(14);
                }
            }

            // Trigger Defender Visuals (Local hitstop, JJBA palette flip, Camera zoom, SFX)
            combat.TriggerParrySuccessClientRpc();
            return;
        }

        // STANDARD BLOCKING
        float guardDamage = (amount * 0.8f) + (force * 1.5f);
        bool isShattered = combat.ReduceGuardHealth(guardDamage);

        if (isShattered)
        {
            accumulatedDamagePercent.Value += amount;
            combat.TriggerGuardBreakClientRpc(90);
        }
        else
        {
            int finalDamage = Mathf.RoundToInt(amount * combat.blockDamageMultiplier);
            float finalForce = force * combat.blockKnockbackMultiplier;
            int finalHitstun = Mathf.RoundToInt(hitstunFrames * combat.blockHitstunMultiplier);
            accumulatedDamagePercent.Value += finalDamage;

            Vector3 horizontalDir = new Vector3(knockbackDir.x, 0f, knockbackDir.z);
            if (horizontalDir.sqrMagnitude < 0.001f)
            {
                horizontalDir = (transform.position - attackerPosition);
                horizontalDir.y = 0f;
                if (horizontalDir.sqrMagnitude < 0.001f) horizontalDir = -transform.forward;
            }
            horizontalDir.Normalize();
            Vector3 pureHorizontalPushback = horizontalDir * finalForce;

            combat.ApplyHitstopAndKnockbackClientRpc(
                hitstopFrames, 
                pureHorizontalPushback, 
                finalHitstun, 
                (int)struckBodyPart, 
                isDowned: false, 
                isBlocked: true
            );
        }
    }
    else
    {
        // Unblocked Hit
        accumulatedDamagePercent.Value += amount;
        bool isUpwardLaunch = knockbackDir.y > 0.5f;

        if (wasCrouching && combat != null && !isUpwardLaunch)
        {
            combat.ApplyHitstopAndKnockbackClientRpc(hitstopFrames, knockbackDir * force, hitstunFrames, (int)struckBodyPart, isDowned: true);
        }
        else if (combat != null)
        {
            combat.ApplyHitstopAndKnockbackClientRpc(hitstopFrames, knockbackDir * force, hitstunFrames, (int)struckBodyPart, isDowned: false);
        }
    }
}
    private void Update()
    {
        if (IsServer && lastHitterId.Value != 999)
        {
            if (Time.time - lastHitTime > KILL_CREDIT_TIME)
            {
                lastHitterId.Value = 999;
            }
        }
    }

    public void Die()
    {
        if (!IsServer || isDead.Value) return;

        if (lastHitterId.Value != 999 && LobbyDataStore.Instance != null)
        {
            LobbyDataStore.Instance.AddScore(lastHitterId.Value);
            TriggerScoreboardUpdateClientRpc();
        }

        isDead.Value = true;
        SetPlayerVisibleClientRpc(false);

        if (MatchManager.Instance != null)
        {
            MatchManager.Instance.CheckRoundEnd();
        }
    }

    public void ResetForNewRound()
    {
        if (!IsServer) return;

        accumulatedDamagePercent.Value = 0;
        lastHitterId.Value = 999;
        isDead.Value = false;
        SetPlayerVisibleClientRpc(true);
    }

    [ClientRpc]
    private void SetPlayerVisibleClientRpc(bool visible)
    {
        foreach (var renderer in GetComponentsInChildren<Renderer>())
        {
            if (renderer.transform != transform)
            {
                renderer.enabled = visible;
            }
        }

        Collider col = GetComponent<Collider>();
        if (col != null)
            col.enabled = visible;

        if (TryGetComponent<Rigidbody>(out Rigidbody rb))
        {
            rb.isKinematic = !visible;
            if (visible)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
        }
    }

    [ClientRpc]
    private void TriggerScoreboardUpdateClientRpc()
    {
        ScoreboardUI[] scoreboards = GameObject.FindObjectsByType<ScoreboardUI>(FindObjectsSortMode.None);
        foreach (var scoreboard in scoreboards)
        {
            scoreboard.ForceUpdateScoreboard();
        }
    }
}