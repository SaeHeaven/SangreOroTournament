using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(Collider))]
public class CellExitWhitePlaneTrigger : MonoBehaviour
{
    [Tooltip("Optional reference; automatically finds CellExitGateController in the scene if left empty.")]
    public CellExitGateController gateController;
    [Tooltip("Automatically sets the attached Collider to Is Trigger on startup.")]
    public bool forceColliderAsTrigger = true;
    [Tooltip("Only trigger when the object has the 'Player' tag or a Player NetworkObject.")]
    public bool requirePlayerTagOrNetworkPlayer = true;

    private bool _triggered;

    private void Awake()
    {
        if (forceColliderAsTrigger)
        {
            Collider col = GetComponent<Collider>();
            if (col != null)
                col.isTrigger = true;
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        TryTriggerExit(other.gameObject);
    }

    private void OnCollisionEnter(Collision collision)
    {
        TryTriggerExit(collision.gameObject);
    }

    private void TryTriggerExit(GameObject toucher)
    {
        if (_triggered || toucher == null) return;

        Transform root = toucher.transform.root;
        bool isPlayer = toucher.CompareTag("Player") || root.CompareTag("Player");

        if (!isPlayer && root.TryGetComponent<NetworkObject>(out NetworkObject netObj))
        {
            isPlayer = netObj.IsPlayerObject;
        }

        if (requirePlayerTagOrNetworkPlayer && !isPlayer)
            return;

        _triggered = true;

        CellExitGateController controller = gateController != null
            ? gateController
            : CellExitGateController.Instance;

        if (controller != null)
        {
            controller.TriggerWhiteOutAndLoadBattleScene();
        }
        else
        {
            Debug.LogWarning("CellExitWhitePlaneTrigger: No CellExitGateController found in the scene.");
        }
    }
}