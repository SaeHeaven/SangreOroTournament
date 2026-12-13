using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public class PrisonCellChannel : MonoBehaviour
{
    [Header("Character Data")]
    public CharacterData characterData;

    [Header("Cell Camera & Spawn Points")]
    [Tooltip("Wall-mounted CCTV camera position & rotation inside this prison cell.")]
    public Transform cctvCameraMount;
    [Tooltip("Exact spot where the fighter sits/stands when idle in the cell.")]
    public Transform fighterSpawnPoint;
    [Tooltip("Exact spot where the cell's training dummy stands.")]
    public Transform dummySpawnPoint;
    [Tooltip("Optional prefab for the training dummy (defaults to characterData.fighterPrefab if empty).")]
    public GameObject customDummyPrefab;

    private GameObject _activeFighter;
    private GameObject _activeDummy;

    public GameObject ActiveFighter => _activeFighter;
    public GameObject ActiveDummy => _activeDummy;

    public void EnterCCTVPreview()
    {
        ClearCellActors();

        if (characterData == null || characterData.fighterPrefab == null || fighterSpawnPoint == null)
            return;

        _activeFighter = Instantiate(
            characterData.fighterPrefab,
            fighterSpawnPoint.position,
            fighterSpawnPoint.rotation
        );

        SetActorGameplayEnabled(_activeFighter, enabledState: false, isDummy: false);

        Animator anim = _activeFighter.GetComponentInChildren<Animator>();
        if (anim != null)
        {
            anim.applyRootMotion = false;
            if (!string.IsNullOrEmpty(characterData.cellIdleStateName))
            {
                anim.Play(characterData.cellIdleStateName, 0, 0f);
            }
        }

        GameObject dummyPrefab = customDummyPrefab != null ? customDummyPrefab : characterData.fighterPrefab;
        if (dummyPrefab != null && dummySpawnPoint != null)
        {
            _activeDummy = Instantiate(dummyPrefab, dummySpawnPoint.position, dummySpawnPoint.rotation);
            SetActorGameplayEnabled(_activeDummy, enabledState: false, isDummy: true);
        }
    }

    public void BeginWakeUpSequence(ulong localClientId)
    {
        ClearCellActors();

        if (characterData == null || characterData.fighterPrefab == null || fighterSpawnPoint == null)
            return;

        _activeFighter = Instantiate(
            characterData.fighterPrefab,
            fighterSpawnPoint.position,
            fighterSpawnPoint.rotation
        );

        if (_activeFighter.TryGetComponent<DummyAI>(out var playerAi))
            playerAi.enabled = false;

        NetworkObject fighterNetObj = _activeFighter.GetComponent<NetworkObject>();
        if (fighterNetObj != null && NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
        {
            fighterNetObj.SpawnAsPlayerObject(localClientId, destroyWithScene: true);
        }

        SetActorGameplayEnabled(_activeFighter, enabledState: false, isDummy: false);

        Animator anim = _activeFighter.GetComponentInChildren<Animator>();
        if (anim != null)
        {
            // Allows animations like getting off a bed/chair to move the character cleanly
            anim.applyRootMotion = true;

            // Put the newly spawned fighter into Cell_Idle first so the WakeUp transition fires
            if (!string.IsNullOrEmpty(characterData.cellIdleStateName))
            {
                anim.Play(characterData.cellIdleStateName, 0, 0f);
                anim.Update(0f);
            }

            if (!string.IsNullOrEmpty(characterData.wakeUpTriggerName))
            {
                anim.ResetTrigger(characterData.wakeUpTriggerName);
                anim.SetTrigger(characterData.wakeUpTriggerName);
            }
        }

        GameObject dummyPrefab = customDummyPrefab != null ? customDummyPrefab : characterData.fighterPrefab;
        if (dummyPrefab != null && dummySpawnPoint != null)
        {
            _activeDummy = Instantiate(dummyPrefab, dummySpawnPoint.position, dummySpawnPoint.rotation);

            if (_activeDummy.TryGetComponent<PlayerInput>(out var dummyInput))
                dummyInput.enabled = false;

            if (_activeDummy.TryGetComponent<DummyAI>(out var dummyAi))
            {
                dummyAi.enabled = true;
                dummyAi.mode = DummyAI.DummyState.Stand;
            }

            NetworkObject dummyNetObj = _activeDummy.GetComponent<NetworkObject>();
            if (dummyNetObj != null && NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
            {
                dummyNetObj.Spawn(destroyWithScene: true);
            }
        }
    }

    public void EnableTrainingControls()
    {
        if (_activeFighter == null) return;

        // Turn root motion back off so Rigidbody physics controls movement & dashes
        Animator anim = _activeFighter.GetComponentInChildren<Animator>();
        if (anim != null)
            anim.applyRootMotion = false;

        SetActorGameplayEnabled(_activeFighter, enabledState: true, isDummy: false);
    }

    public void ResetTrainingPositions()
    {
        if (_activeFighter != null && fighterSpawnPoint != null)
        {
            if (_activeFighter.TryGetComponent<Rigidbody>(out var rb))
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.position = fighterSpawnPoint.position;
            }
            _activeFighter.transform.SetPositionAndRotation(fighterSpawnPoint.position, fighterSpawnPoint.rotation);

            if (_activeFighter.TryGetComponent<Health>(out var hp))
                hp.ResetForNewRound();
        }

        if (_activeDummy != null && dummySpawnPoint != null)
        {
            if (_activeDummy.TryGetComponent<Rigidbody>(out var rb))
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.position = dummySpawnPoint.position;
            }
            _activeDummy.transform.SetPositionAndRotation(dummySpawnPoint.position, dummySpawnPoint.rotation);

            if (_activeDummy.TryGetComponent<Health>(out var hp))
                hp.ResetForNewRound();
        }
    }

    public void CycleDummyMode()
    {
        if (_activeDummy == null || !_activeDummy.TryGetComponent<DummyAI>(out var ai)) return;

        ai.mode = ai.mode switch
        {
            DummyAI.DummyState.Stand => DummyAI.DummyState.Training,
            DummyAI.DummyState.Training => DummyAI.DummyState.AlwaysBlock,
            DummyAI.DummyState.AlwaysBlock => DummyAI.DummyState.AlwaysParry,
            DummyAI.DummyState.AlwaysParry => DummyAI.DummyState.Balanced,
            _ => DummyAI.DummyState.Stand
        };
    }

    public DummyAI.DummyState GetCurrentDummyMode()
    {
        if (_activeDummy != null && _activeDummy.TryGetComponent<DummyAI>(out var ai))
            return ai.mode;
        return DummyAI.DummyState.Stand;
    }

    public void ClearCellActors()
    {
        DespawnOrDestroy(_activeFighter);
        DespawnOrDestroy(_activeDummy);
        _activeFighter = null;
        _activeDummy = null;
    }

    private void DespawnOrDestroy(GameObject obj)
    {
        if (obj == null) return;

        if (obj.TryGetComponent<NetworkObject>(out var netObj) && netObj.IsSpawned)
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                netObj.Despawn(destroy: true);
        }
        else
        {
            Destroy(obj);
        }
    }

    private void SetActorGameplayEnabled(GameObject actor, bool enabledState, bool isDummy)
    {
        if (actor == null) return;

        if (actor.TryGetComponent<PlayerController>(out var pc))
            pc.enabled = enabledState;

        if (actor.TryGetComponent<PlayerCombat>(out var combat))
            combat.enabled = enabledState;

        if (actor.TryGetComponent<PushboxSeparator>(out var pushbox))
            pushbox.enabled = enabledState;

        if (actor.TryGetComponent<PlayerInput>(out var input))
        {
            if (!isDummy && enabledState)
            {
                input.enabled = true;
                input.ActivateInput();
                input.SwitchCurrentActionMap("Player");
            }
            else
            {
                input.enabled = false;
            }
        }
    }
}