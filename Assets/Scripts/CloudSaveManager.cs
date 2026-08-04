using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Services.CloudSave;
using Unity.Services.Core;
using UnityEngine;

// Syncs the player profile to Unity Cloud Save (per-player cloud storage,
// keyed automatically by the signed-in PlayerId).
//
// PREREQUISITE (one-time, Unity dashboard):
//   Project > Cloud Save > enable it.
//
// Flow:
//   - Pull() on login: cloud profile -> local (so progress follows the account).
//   - Push() after every ProfileManager.Save() (auto, via CloudPush hook).
public class CloudSaveManager : MonoBehaviour
{
    public static CloudSaveManager Instance { get; private set; }
    const string Key = "profile";

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        // Auto-push whenever the profile is saved locally (fire-and-forget).
        ProfileManager.CloudPush = () => _ = Push();
    }

    void OnDestroy()
    {
        if (ProfileManager.CloudPush != null && Instance == this) ProfileManager.CloudPush = null;
    }

    static bool CanSync()
    {
        return UnityServices.State == ServicesInitializationState.Initialized
               && AuthManager.Instance != null && AuthManager.Instance.IsSignedIn;
    }

    // Load the cloud profile into the local profile. Call right after login.
    public async Task Pull()
    {
        if (!CanSync()) return;
        try
        {
            var keys = new HashSet<string> { Key };
            var data = await CloudSaveService.Instance.Data.Player.LoadAsync(keys);
            if (data.TryGetValue(Key, out var item))
            {
                string json = item.Value.GetAs<string>();
                ProfileManager.ReplaceFromJson(json);
            }
            else
            {
                // First login on this account: seed the cloud with the local profile.
                await Push();
            }
        }
        catch (System.Exception e) { Debug.LogWarning("Cloud pull failed: " + e.Message); }
    }

    // Wipes this account's cloud profile. Irreversible, and only affects the
    // account that is currently signed in.
    //
    // Note: any later ProfileManager.Save() will push the local profile back up.
    // For a true reset, delete the local save too (or delete cloud last).
    public async Task<bool> DeleteCloud()
    {
        if (!CanSync())
        {
            Debug.LogWarning("Cloud delete skipped: not signed in.");
            return false;
        }
        try
        {
            await CloudSaveService.Instance.Data.Player.DeleteAsync(Key);
            Debug.Log("Cloud profile deleted for player " +
                      (AuthManager.Instance != null ? AuthManager.Instance.PlayerId : "?"));
            return true;
        }
        catch (System.Exception e)
        {
            Debug.LogError("Cloud delete failed: " + e.Message);
            return false;
        }
    }

    // Push the local profile up to the cloud.
    public async Task Push()
    {
        if (!CanSync()) return;
        try
        {
            var data = new Dictionary<string, object> { { Key, ProfileManager.ToJson() } };
            await CloudSaveService.Instance.Data.Player.SaveAsync(data);
        }
        catch (System.Exception e) { Debug.LogWarning("Cloud push failed: " + e.Message); }
    }
}
