using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

// Lives in the level scene. Three cases:
// 1. Session multiplayer (Relay lobby): network already running when the
//    scene loads — just remove the offline player.
// 2. LAN direct-IP (menu choice in MultiplayerConfig): start host/client here.
// 3. Single player: keep the offline player, do nothing else.
public class NetworkBootstrap : MonoBehaviour
{
    public GameObject offlinePlayer;

    void Start()
    {
        var nm = NetworkManager.Singleton;

        // Case 1: session already listening (lobby flow started it in the menu).
        if (nm != null && nm.IsListening)
        {
            if (offlinePlayer != null) Destroy(offlinePlayer);
            return;
        }

        // Case 3: single player.
        if (MultiplayerConfig.mode == MultiplayerConfig.Mode.SinglePlayer)
        {
            // Offline player also wears the profile color.
            if (offlinePlayer != null)
                Paint.Apply(offlinePlayer, ProfileManager.Profile.colorIndex, ProfileManager.Profile.paint);
            return;
        }

        // Case 2: LAN direct connect.
        if (offlinePlayer != null) Destroy(offlinePlayer);
        if (nm == null)
        {
            Debug.LogError("NetworkBootstrap: no NetworkManager available.");
            return;
        }

        var transport = nm.GetComponent<UnityTransport>();
        transport.SetConnectionData(
            MultiplayerConfig.mode == MultiplayerConfig.Mode.Host ? "0.0.0.0" : MultiplayerConfig.address,
            MultiplayerConfig.Port);

        if (MultiplayerConfig.mode == MultiplayerConfig.Mode.Host)
        {
            nm.StartHost();
            Debug.Log("LAN room created. Friend joins via your IP (same PC: 127.0.0.1).");
        }
        else
        {
            nm.StartClient();
            Debug.Log("Joining " + MultiplayerConfig.address + ":" + MultiplayerConfig.Port + " ...");
        }
    }
}
