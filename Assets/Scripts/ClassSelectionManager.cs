using System.Collections.Generic;

public static class ClassSelectionManager
{
    private static Dictionary<ulong, int> playerClasses = new Dictionary<ulong, int>();
    
    public static void SetClass(ulong clientId, int classId)
    {
        playerClasses[clientId] = classId;
    }
    
    public static int GetClass(ulong clientId)
    {
        if (playerClasses.ContainsKey(clientId))
            return playerClasses[clientId];
        
        return 0;
    }
    
    public static void Clear()
    {
        playerClasses.Clear();
    }
    
    public static void TransferToLobbyDataStore(LobbyDataStore store)
    {
        if (store == null) return;
        
        foreach (var kvp in playerClasses)
        {
            store.SetPlayerClass(kvp.Key, kvp.Value);
        }
    }
}