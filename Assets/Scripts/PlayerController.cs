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
        if (IsOwner)
        {
            ManualCameraLook rig = GameObject.FindFirstObjectByType<ManualCameraLook>();
            if (rig != null) rig.playerTarget = this.transform;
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
        MovePlayer();
    }

   void MovePlayer()
    {
        // Stop movement if currently in hitstun or attacking startup
        if (TryGetComponent<PlayerCombat>(out PlayerCombat combat) && !combat.CanMove)
        {
            return;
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
        if (moveDirection.magnitude > 0.1f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(moveDirection);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, currentRotationSpeed * Time.deltaTime);
        }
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
}