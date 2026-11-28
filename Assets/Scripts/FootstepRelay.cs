using UnityEngine;

[RequireComponent(typeof(Animator))]
public class FootstepRelay : MonoBehaviour
{
    private PlayerAudio playerAudio;

    private void Awake()
    {
        playerAudio = GetComponentInParent<PlayerAudio>();
    }

    // Must be public, and take a single string param to match the event
    public void OnFootstepEvent(string type)
    {
        if (playerAudio != null) playerAudio.OnFootstepEvent(type);
    }
}