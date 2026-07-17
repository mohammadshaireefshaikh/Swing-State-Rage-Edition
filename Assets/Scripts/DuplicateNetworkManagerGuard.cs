using Unity.Netcode;
using UnityEngine;

// Attached to the NetworkManager object. If a NetworkManager singleton
// already lives in DontDestroyOnLoad (from a previous scene visit), this
// fresh scene copy destroys itself before NGO registers it — otherwise a
// new manager accumulates on every scene transition.
[DefaultExecutionOrder(-10000)]
public class DuplicateNetworkManagerGuard : MonoBehaviour
{
    void Awake()
    {
        var existing = NetworkManager.Singleton;
        if (existing != null && existing.gameObject != gameObject)
            Destroy(gameObject);
    }
}
