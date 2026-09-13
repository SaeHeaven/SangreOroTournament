using Unity.Netcode;
using UnityEngine;

public class LobbyPlayer : NetworkBehaviour
{
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void RequestClassChangeServerRpc(int newClassIndex, RpcParams rpcParams = default)
    {
        ulong clientId = rpcParams.Receive.SenderClientId;
        if (LobbyDataStore.Instance != null)
        {
            LobbyDataStore.Instance.playerSelections[clientId] = newClassIndex;
            LobbyDataStore.Instance.SetPlayerClass(clientId, newClassIndex);
        }

        ClassSelectionManager.SetClass(clientId, newClassIndex);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void RequestStartGameServerRpc()
    {
        if (!IsServer) return;
        NetworkManager.Singleton.SceneManager.LoadScene("BattleScene", UnityEngine.SceneManagement.LoadSceneMode.Single);
    }
}