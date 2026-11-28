using UnityEngine;
using Unity.Netcode;   // <-- ADD

[RequireComponent(typeof(PlayerController), typeof(PlayerCombat))]
public class PlayerAudio : NetworkBehaviour
{
    public enum PlayerSFX
    {
        WhiffLight, WhiffMedium, WhiffHeavy, GrabWhiff,
        ImpactLight, ImpactMedium, ImpactHeavy,
        GroundSpike, GroundBounce, GrabConnect,
        BlockLight, BlockMedium, BlockHeavy,
        GuardBreak, DiamondActivate, DiamondHit,
        Dash, TechRoll, JumpLaunch, AirJump
    }
     [Header("Tiered Whiffs")]
    public AudioClip whiffLightSFX;
    public AudioClip whiffMediumSFX;
    public AudioClip whiffHeavySFX;
    public AudioClip grabWhiffSFX;

    [Header("Tiered Impacts")]
    public AudioClip impactLightSFX;
    public AudioClip impactMediumSFX;
    public AudioClip impactHeavySFX;
    public AudioClip groundSpikeSFX;
    public AudioClip groundBounceSFX;
    public AudioClip grabConnectSFX;

    [Header("Tiered Block Impacts")]
    public AudioClip blockImpactLightSFX;
    public AudioClip blockImpactMediumSFX;
    public AudioClip blockImpactHeavySFX;

    [Header("Specials")]
    public AudioClip guardBreakSFX;
    public AudioClip diamondStanceActivateSFX;
    public AudioClip diamondStanceHitSFX;
    public AudioClip dashSFX;
    public AudioClip techRollSFX;
    public AudioClip jumpLaunchSFX;
    public AudioClip airJumpSFX;

    [Header("Footsteps (local-only, no networking)")]
    public AudioClip[] footstepForward;
    public AudioClip[] footstepSide;
    public AudioClip[] footstepBackward;
    public AudioClip[] footstepSprint;
    [Header("Audio Sources")]
    public AudioSource sfxSource;
    public AudioSource fallingLoopSource;
    public AudioSource altitudeAmbienceSource;
    public AudioSource guardStressSource;

    [Header("Dynamic Loop Settings")]
    public float maxFallSpeed = 30f;
    public float stageCeilingY = 25f;
    public float ambienceStartHeight = 10f;
    [Header("Footsteps")]
public AudioSource footstepSource;
public float footstepFadeOutTime = 0.08f;
[Header("Footstep Tuning")]
public float minInputHoldForFootstep = 0.08f;   // ~5 frames at 60fps
private float footstepInputHoldTime = 0f;

private float footstepFadeVel;

    private PlayerController controller;
    private PlayerCombat combat;
    private Rigidbody rb;

    private void Awake()
    {
        controller = GetComponent<PlayerController>();
        combat = GetComponent<PlayerCombat>();
        rb = GetComponent<Rigidbody>();
    }

    private void Update()
    {
        if (controller == null || !controller.IsOwner) return;

        UpdateFootstepInputTimer();   // ✅ NEW — must run before any event fires this frame
        UpdateFallingLoop();
        UpdateAmbienceLoop();
        UpdateGuardStressLoop();
        UpdateFootstepTail();
    }

    private void UpdateFootstepInputTimer()
    {
        bool activelyMoving = controller.GetMoveInput().sqrMagnitude >= 0.01f
                        && controller.IsGrounded;

        footstepInputHoldTime = activelyMoving
            ? footstepInputHoldTime + Time.deltaTime
            : 0f;
    }

    private void UpdateFootstepTail()
    {
        if (footstepSource == null || !footstepSource.isPlaying) return;

        bool stopped = controller.GetMoveInput().sqrMagnitude < 0.01f;
        if (!stopped) return;

        footstepSource.volume = Mathf.SmoothDamp(
            footstepSource.volume, 0f, ref footstepFadeVel, footstepFadeOutTime);

        if (footstepSource.volume < 0.02f)
        {
            footstepSource.Stop();
            footstepSource.volume = 1f;
            footstepFadeVel = 0f;
        }
    }
        public void PlayWhiff(AttackTier tier)
    {
        PlayNetworkedSFX(tier switch {
            AttackTier.Heavy   => PlayerSFX.WhiffHeavy,
            AttackTier.Medium  => PlayerSFX.WhiffMedium,
            _                  => PlayerSFX.WhiffLight
        });
    }
    public void PlayGrabWhiff()          => PlayNetworkedSFX(PlayerSFX.GrabWhiff);
    public void PlayImpact(AttackTier t)
    {
        PlayNetworkedSFX(t switch {
            AttackTier.Heavy   => PlayerSFX.ImpactHeavy,
            AttackTier.Medium  => PlayerSFX.ImpactMedium,
            _                  => PlayerSFX.ImpactLight
        });
    }
    public void PlayGroundSpike()        => PlayNetworkedSFX(PlayerSFX.GroundSpike);
    public void PlayGroundBounce()       => PlayNetworkedSFX(PlayerSFX.GroundBounce);
    public void PlayGrabConnect()        => PlayNetworkedSFX(PlayerSFX.GrabConnect);
    public void PlayGuardBreak()         => PlayNetworkedSFX(PlayerSFX.GuardBreak);
    public void PlayDiamondStanceActivate() => PlayNetworkedSFX(PlayerSFX.DiamondActivate);
    public void PlayDiamondStanceHit()   => PlayNetworkedSFX(PlayerSFX.DiamondHit);
    public void PlayDash()               => PlayNetworkedSFX(PlayerSFX.Dash);
    public void PlayTechRoll()           => PlayNetworkedSFX(PlayerSFX.TechRoll);
    public void PlayJumpLaunch()         => PlayNetworkedSFX(PlayerSFX.JumpLaunch);
    public void PlayAirJump()            => PlayNetworkedSFX(PlayerSFX.AirJump);

    // Replaces old PlayBlockImpact(AudioClip, bool) — pitch-drops for crouch
    public void PlayBlockImpact(AttackTier tier, bool isCrouching)
    {
        PlayerSFX id = tier switch {
            AttackTier.Heavy   => PlayerSFX.BlockHeavy,
            AttackTier.Medium  => PlayerSFX.BlockMedium,
            _                  => PlayerSFX.BlockLight
        };
        PlayNetworkedSFX(id,
            isCrouching ? 0.78f : 0.95f,
            isCrouching ? 0.84f : 1.05f);
    }

    // ---- Footsteps (called from animation events) ----
    public void OnFootstepEvent(string type)
{
    if (!IsOwner) return;
    if (footstepSource == null) return;

    // ✅ Gate 1: Player must have been genuinely holding move input
    // This kills blend-out events and tap-glitches.
    if (footstepInputHoldTime < minInputHoldForFootstep) return;

    // ✅ Gate 2: Must actually be grounded
    if (controller != null && !controller.IsGrounded) return;

    AudioClip[] pool = type.ToLowerInvariant() switch
    {
        "side" or "strafe"   => footstepSide,
        "backward" or "back" => footstepBackward,
        "sprint"             => footstepSprint,
        _                    => footstepForward
    };
    if (pool == null || pool.Length == 0) return;

    footstepSource.Stop();
    footstepSource.clip = pool[Random.Range(0, pool.Length)];
    footstepSource.pitch = Random.Range(0.9f, 1.1f);
    footstepSource.volume = 1f;
    footstepSource.Play();
}

    // ---- Networked one-shot (owner initiates; others receive RPC) ----
    private void PlayNetworkedSFX(PlayerSFX id,
        float pMin = 0.95f, float pMax = 1.05f, float volScale = 1f)
    {
        if (!IsOwner) return;               // owner (or server-for-AI) initiates
        AudioClip clip = GetClip(id);
        if (clip == null) return;

        PlaySFX(clip, pMin, pMax, volScale);
        if (IsSpawned) PlaySFXClientRpc((int)id, pMin, pMax, volScale);
    }

    [Rpc(SendTo.NotOwner, InvokePermission = RpcInvokePermission.Everyone)]
    private void PlaySFXClientRpc(int id, float pMin, float pMax, float volScale)
    {
        if (IsOwner) return;                // don't double play
        PlaySFX(GetClip((PlayerSFX)id), pMin, pMax, volScale);
    }

    private AudioClip GetClip(PlayerSFX id) => id switch {
        PlayerSFX.WhiffLight     => whiffLightSFX,
        PlayerSFX.WhiffMedium    => whiffMediumSFX,
        PlayerSFX.WhiffHeavy     => whiffHeavySFX,
        PlayerSFX.GrabWhiff      => grabWhiffSFX,
        PlayerSFX.ImpactLight    => impactLightSFX,
        PlayerSFX.ImpactMedium   => impactMediumSFX,
        PlayerSFX.ImpactHeavy    => impactHeavySFX,
        PlayerSFX.GroundSpike    => groundSpikeSFX,
        PlayerSFX.GroundBounce   => groundBounceSFX,
        PlayerSFX.GrabConnect    => grabConnectSFX,
        PlayerSFX.BlockLight     => blockImpactLightSFX,
        PlayerSFX.BlockMedium    => blockImpactMediumSFX,
        PlayerSFX.BlockHeavy     => blockImpactHeavySFX,
        PlayerSFX.GuardBreak     => guardBreakSFX,
        PlayerSFX.DiamondActivate=> diamondStanceActivateSFX,
        PlayerSFX.DiamondHit     => diamondStanceHitSFX,
        PlayerSFX.Dash           => dashSFX,
        PlayerSFX.TechRoll       => techRollSFX,
        PlayerSFX.JumpLaunch     => jumpLaunchSFX,
        PlayerSFX.AirJump        => airJumpSFX,
        _                        => null
    };

    public void PlaySFX(AudioClip clip, float pitchMin = 0.95f, float pitchMax = 1.05f, float volScale = 1f)
{
    if (clip == null || sfxSource == null) return;
    sfxSource.pitch = Random.Range(pitchMin, pitchMax);
    sfxSource.PlayOneShot(clip, volScale);
    // no reset — next call randomizes again before playing
}


    // --- SELF-CONTAINED LOOP MANAGERS ---
    private void UpdateFallingLoop()
    {
        if (fallingLoopSource == null || rb == null) return;
        float fallSpeed = -rb.linearVelocity.y;

        if (fallSpeed > 2f)
        {
            if (!fallingLoopSource.isPlaying) fallingLoopSource.Play();
            float t = Mathf.Clamp01(fallSpeed / maxFallSpeed);
            fallingLoopSource.volume = t;
            fallingLoopSource.pitch = Mathf.Lerp(0.85f, 1.3f, t);
        }
        else if (fallingLoopSource.isPlaying)
        {
            fallingLoopSource.volume = Mathf.Lerp(fallingLoopSource.volume, 0f, Time.deltaTime * 10f);
            if (fallingLoopSource.volume < 0.01f) fallingLoopSource.Stop();
        }
    }

    private void UpdateAmbienceLoop()
    {
        if (altitudeAmbienceSource == null) return;
        float yHeight = transform.position.y;

        if (yHeight > ambienceStartHeight)
        {
            if (!altitudeAmbienceSource.isPlaying) altitudeAmbienceSource.Play();
            float hRatio = Mathf.InverseLerp(ambienceStartHeight, stageCeilingY, yHeight);
            altitudeAmbienceSource.volume = Mathf.Pow(hRatio, 1.5f);
        }
        else if (altitudeAmbienceSource.isPlaying)
        {
            altitudeAmbienceSource.volume = Mathf.Lerp(altitudeAmbienceSource.volume, 0f, Time.deltaTime * 8f);
            if (altitudeAmbienceSource.volume < 0.01f) altitudeAmbienceSource.Stop();
        }
    }

    private void UpdateGuardStressLoop()
    {
        if (guardStressSource == null || combat == null) return;
        float guardRatio = Mathf.Clamp01(combat.CurrentGuardHealth / combat.maxGuardHealth);
        float stressRatio = 1.0f - guardRatio;

        if (stressRatio > 0.3f && combat.CurrentState != PlayerCombat.CombatState.GuardBroken)
        {
            if (!guardStressSource.isPlaying) guardStressSource.Play();
            guardStressSource.volume = Mathf.Pow((stressRatio - 0.3f) / 0.7f, 2f);
            guardStressSource.pitch = Mathf.Lerp(0.9f, 1.25f, stressRatio);
        }
        else if (guardStressSource.isPlaying)
        {
            guardStressSource.volume = Mathf.Lerp(guardStressSource.volume, 0f, Time.deltaTime * 12f);
            if (guardStressSource.volume < 0.01f) guardStressSource.Stop();
        }
    }
}