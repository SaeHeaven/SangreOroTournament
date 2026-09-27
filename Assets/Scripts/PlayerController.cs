using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using System.Collections;

public class PlayerController : NetworkBehaviour
{
    public NetworkVariable<int> playerClass = new NetworkVariable<int>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private float currentMoveSpeed;
    private float currentRotationSpeed = 10f;
    private Vector2 moveInput;
    private Transform camTransform;
    private Rigidbody rb;
    public CharacterData[] allClassData;

    private void Start()
    {
        ResetControllerState();
    }

    public void ResetForNewMatch()
    {
        if (!IsOwner) return;

        this.enabled = true;
        moveInput = Vector2.zero;

        if (TryGetComponent<PlayerInput>(out PlayerInput input))
        {
            input.enabled = true;
            if (input.actions != null)
            {
                input.actions.Enable();
            }
        }

        if (rb != null)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
    }

    private void ResetControllerState()
    {
        if (IsOwner)
        {
            this.enabled = true;
            moveInput = Vector2.zero;

            if (TryGetComponent<PlayerInput>(out PlayerInput input))
            {
                input.enabled = true;
            }
        }
    }

    void UpdateStats()
    {
        if (allClassData == null || playerClass.Value >= allClassData.Length) return;
        CharacterData data = allClassData[playerClass.Value];
        currentMoveSpeed = data.moveSpeed;
        rb.mass = data.bodyMass;
        if (TryGetComponent<Renderer>(out Renderer rend))
        {
            rend.material.color = data.characterColor;
        }
    }
public override void OnNetworkSpawn()
    {
        rb = GetComponent<Rigidbody>();

        // Check if this specific instance is an AI Dummy
        bool isDummy = TryGetComponent<DummyAI>(out var ai) && ai.enabled;

        if (IsOwner && !isDummy)
        {
            TargetingCamera rig = GameObject.FindFirstObjectByType<TargetingCamera>();
            if (rig != null)
            {
                rig.playerTarget = this.transform;
                Debug.Log($"[PlayerController] Camera assigned to Human Player ({gameObject.name})");
            }

            if (TryGetComponent<PlayerInput>(out PlayerInput input))
            {
                input.enabled = true;
            }
            this.enabled = true;
        }
        else
        {
            if (TryGetComponent<PlayerInput>(out PlayerInput input))
                input.enabled = false;
        }

        StartCoroutine(InitializePlayer());
    }

  void MovePlayer()
    {
        if (TryGetComponent<PlayerCombat>(out PlayerCombat combat))
        {
            // 1. IF IN HITSTUN: Allow natural physics knockback to push the player back!
            if (combat.CurrentState == PlayerCombat.CombatState.Hitstun)
            {
                return;
            }

            // 2. IF ATTACKING: Freeze horizontal WASD movement
            if (!combat.CanMove)
            {
                rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
                return;
            }
        }

        if (camTransform == null)
        {
            GameObject rig = GameObject.Find("CameraRig");
            if (rig != null) camTransform = rig.transform;
            else return;
        }

        Vector3 forward = camTransform.forward;
        Vector3 right = camTransform.right;
        forward.y = 0;
        right.y = 0;
        forward.Normalize();
        right.Normalize();

        Vector3 moveDirection = (forward * moveInput.y + right * moveInput.x).normalized;
        Vector3 newVelocity = new Vector3(moveDirection.x * currentMoveSpeed, rb.linearVelocity.y, moveDirection.z * currentMoveSpeed);
        rb.linearVelocity = newVelocity;

        // ROTATION LOGIC: Face Lock-On Target if active, otherwise face Camera Forward
        TargetingCamera targetCam = TargetingCamera.Instance;
        if (targetCam != null && targetCam.IsLockedOn && targetCam.LockTarget != null)
        {
            Vector3 dirToTarget = (targetCam.LockTarget.position - transform.position);
            dirToTarget.y = 0f;
            if (dirToTarget.sqrMagnitude > 0.001f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(dirToTarget);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, currentRotationSpeed * Time.deltaTime);
            }
        }
        else
        {
            if (forward.sqrMagnitude > 0.001f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(forward);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, currentRotationSpeed * Time.deltaTime);
            }
        }

        // Animator Blend Parameters
        Animator anim = GetComponentInChildren<Animator>();
        if (anim != null)
        {
            anim.SetFloat("MoveX", moveInput.x, 0.1f, Time.deltaTime);
            anim.SetFloat("MoveZ", moveInput.y, 0.1f, Time.deltaTime);
        }
    }
    private IEnumerator InitializePlayer()
    {
        while (LobbyDataStore.Instance == null || !LobbyDataStore.Instance.IsSpawned)
        {
            yield return null;
        }

        yield return new WaitForSeconds(0.1f);

        if (IsServer)
        {
            if (SpawnManager.Instance != null)
            {
                Vector3 spawnPos = SpawnManager.Instance.GetNextSpawnPoint();
                transform.position = spawnPos;
            }

            int chosenIndex = 0;
            if (LobbyDataStore.Instance != null)
            {
                chosenIndex = LobbyDataStore.Instance.GetPlayerClass(OwnerClientId);
                int backupClass = ClassSelectionManager.GetClass(OwnerClientId);
                if (backupClass != 0 && chosenIndex == 0)
                    chosenIndex = backupClass;
            }
            else
            {
                chosenIndex = ClassSelectionManager.GetClass(OwnerClientId);
            }

            playerClass.Value = chosenIndex;
            if (TryGetComponent<Health>(out Health hpScript))
            {
                CharacterData data = allClassData[chosenIndex];
                hpScript.InitializeHealth(data.maxHealth);
            }
        }
        else
        {
            yield return new WaitForSeconds(0.5f);
            if (Vector3.Distance(transform.position, Vector3.zero) < 1f)
            {
                if (SpawnManager.Instance != null)
                {
                    Vector3 spawnPos = SpawnManager.Instance.GetNextSpawnPoint();
                    transform.position = spawnPos;
                }
            }
        }

        playerClass.OnValueChanged += (oldVal, newVal) => UpdateStats();
        UpdateStats();
    }

    void Update()
    {
        if (!IsOwner || !this.enabled) return;

        // Skip human camera look-up if this object is an AI Dummy
        if (TryGetComponent<DummyAI>(out var ai) && ai.enabled) return;

        if (camTransform == null)
        {
            GameObject rig = GameObject.Find("CameraRig");
            if (rig != null) camTransform = rig.transform;
            else return;
        }
    }

    void FixedUpdate()
    {
        if (!IsOwner || !this.enabled) return;

        // Skip human WASD movement if this object is an AI Dummy
        if (TryGetComponent<DummyAI>(out var ai) && ai.enabled) return;

        MovePlayer();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void SetEnabledServerRpc(bool enabled)
    {
        SetEnabledClientRpc(enabled);
    }

    [ClientRpc]
    public void SetEnabledClientRpc(bool enabled)
    {
        if (IsOwner)
        {
            this.enabled = enabled;
            moveInput = Vector2.zero;

            if (TryGetComponent<PlayerInput>(out PlayerInput input))
            {
                input.enabled = enabled;
            }
        }

        if (!enabled && rb != null)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
    }

    public void OnMove(InputAction.CallbackContext context)
    {
        if (!IsOwner || !this.enabled) return;
        moveInput = context.ReadValue<Vector2>();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void RequestRespawnServerRpc(Vector3 spawnPosition)
    {
        if (!IsServer) return;
        transform.position = spawnPosition;
        ConfirmRespawnClientRpc(spawnPosition, OwnerClientId);
    }

    [ClientRpc]
    private void ConfirmRespawnClientRpc(Vector3 spawnPosition, ulong clientId)
    {
        if (OwnerClientId != clientId) return;
        transform.position = spawnPosition;
    }

    public void SetAIMoveInput(Vector2 input)
    {
        moveInput = input;
    }
}