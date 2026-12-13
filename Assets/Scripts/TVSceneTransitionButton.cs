using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

public class TVSceneTransitionButton : MonoBehaviour
{
    [Header("Destination Scene")]
    public string targetSceneName = "Lobby";

    [Header("Network & Gameplay Behavior")]
    [Tooltip("Check this on your MainMenu Play button so NetworkManager starts as Host before loading Lobby.")]
    public bool startNetcodeHostFirst = true;
    [Tooltip("Check this when transitioning into a live match scene (e.g. BattleScene) so it switches channels onto the arena and dives in.")]
    public bool diveToGameplayAfterLoad = false;

    public void TriggerTransition()
    {
        if (RetroTVController.Instance == null)
        {
            if (startNetcodeHostFirst && NetworkManager.Singleton != null && !NetworkManager.Singleton.IsListening)
                NetworkManager.Singleton.StartHost();

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                NetworkManager.Singleton.SceneManager.LoadScene(targetSceneName, LoadSceneMode.Single);
            else
                SceneManager.LoadScene(targetSceneName);
            return;
        }

        bool useNetcode = startNetcodeHostFirst || (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer);

        RetroTVController.Instance.TransitionToSceneViaTV(
            targetSceneName,
            useNetcodeSceneManager: useNetcode,
            diveToGameplayAfterLoad: diveToGameplayAfterLoad,
            onBeforeSceneLoad: () =>
            {
                if (startNetcodeHostFirst && NetworkManager.Singleton != null && !NetworkManager.Singleton.IsListening)
                {
                    NetworkManager.Singleton.StartHost();
                }
            }
        );
    }
}