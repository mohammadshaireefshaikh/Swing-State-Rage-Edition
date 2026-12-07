using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

// Server-side player spawner. Lives on the NetworkManager object.
// The NetworkManager's auto-spawn is disabled (PlayerPrefab = null) so no
// player body appears in the menu lobby — MenuCharacter stays untouched.
// Player bodies are spawned only once GameScene is active:
//   - Relay session flow: host loads GameScene over the network; when the
//     load completes for all clients we spawn everyone.
//   - LAN flow: host starts inside GameScene, clients connect there.
[DefaultExecutionOrder(-9000)]
public class PlayerSpawner : MonoBehaviour
{
    public GameObject playerPrefab;

    const string GameSceneName = "GameScene";
    bool hooked;

    void Start()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null) return;
        nm.OnServerStarted += OnServerStarted;
    }

    void OnDestroy()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null) return;
        nm.OnServerStarted -= OnServerStarted;
        if (hooked)
        {
            nm.OnClientConnectedCallback -= TrySpawn;
            if (nm.SceneManager != null)
                nm.SceneManager.OnLoadEventCompleted -= OnLoadComplete;
        }
    }

    void OnServerStarted()
    {
        var nm = NetworkManager.Singleton;
        if (!nm.IsServer) return;

        hooked = true;
        nm.SceneManager.OnLoadEventCompleted += OnLoadComplete;
        nm.OnClientConnectedCallback += TrySpawn;

        // LAN host that starts already inside GameScene: spawn immediately.
        if (SceneManager.GetActiveScene().name == GameSceneName)
            foreach (ulong id in nm.ConnectedClientsIds)
                TrySpawn(id);
    }

    void OnLoadComplete(string sceneName, LoadSceneMode mode, List<ulong> completed, List<ulong> timedOut)
    {
        if (sceneName != GameSceneName) return;
        foreach (ulong id in completed)
            TrySpawn(id);
    }

    // Spawns one player body for a client, but only while GameScene is active
    // and only if that client doesn't already own one.
    void TrySpawn(ulong clientId)
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsServer) return;
        if (SceneManager.GetActiveScene().name != GameSceneName) return;
        Spawn(clientId);
    }

    // Join-code co-op runs inside the menu scene: ReadyUpController calls this
    // when the countdown ends, so bodies appear only once the run starts.
    public void SpawnAll()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsServer) return;
        foreach (ulong id in nm.ConnectedClientsIds) Spawn(id);
    }

    void Spawn(ulong clientId)
    {
        var nm = NetworkManager.Singleton;
        if (playerPrefab == null) { Debug.LogError("PlayerSpawner: playerPrefab not set."); return; }

        if (nm.ConnectedClients.TryGetValue(clientId, out var client) && client.PlayerObject != null)
            return;

        GameObject go = Instantiate(playerPrefab);
        // Menu-scene run: start on the right stage on every machine, so the
        // friend's body never sits on the host while its first position is in flight.
        if (GameFlow.Instance != null)
            go.transform.position = GameFlow.Instance.StagePos(clientId == NetworkManager.ServerClientId);
        go.GetComponent<NetworkObject>().SpawnAsPlayerObject(clientId);
    }
}
