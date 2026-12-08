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
//   - A failed push is NOT dropped: the profile stays marked "unsynced" for the
//     account that saved it and is retried with backoff, and right away when
//     the connection comes back.
public class CloudSaveManager : MonoBehaviour
{
    public static CloudSaveManager Instance { get; private set; }
    const string Key = "profile";
    const float FirstRetry = 2f, MaxRetry = 60f;

    // PlayerId whose newest local save has not reached the cloud yet, or null.
    // Tied to one account so a retry can never upload one player's profile
    // into the next account that signs in on this machine. Kept in PlayerPrefs
    // too: if the game closes before the upload lands, the next login pushes
    // the newer local copy instead of pulling the stale cloud one over it.
    const string PendingKey = "ss_cloud_unsynced_for";
    string pendingFor;
    string unsyncedFor
    {
        get => pendingFor;
        set
        {
            if (pendingFor == value) return;
            pendingFor = value;
            if (value == null) PlayerPrefs.DeleteKey(PendingKey);
            else PlayerPrefs.SetString(PendingKey, value);
            PlayerPrefs.Save();
        }
    }
    int saveVersion;          // bumped on every local save
    bool pushing;
    float retryAt, retryDelay = FirstRetry;

    // True while the newest progress is only on this device. The menu can show
    // this to the player.
    public bool HasUnsyncedChanges => unsyncedFor != null;

    // Manual logout wipes the local profile, so whatever was not uploaded can
    // no longer be: forget it rather than later pushing a blank profile.
    public void ForgetUnsynced() { unsyncedFor = null; }

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        string saved = PlayerPrefs.GetString(PendingKey, "");
        pendingFor = string.IsNullOrEmpty(saved) ? null : saved;
        ProfileManager.CloudPush = MarkDirty;
        ConnectivityManager.OnlineChanged += OnOnlineChanged;
    }

    // Every local save lands here: remember it needs uploading, try now.
    void MarkDirty()
    {
        if (!CanSync()) return;
        unsyncedFor = AuthManager.Instance.PlayerId;
        saveVersion++;
        retryAt = 0f;
        retryDelay = FirstRetry;
    }

    void OnOnlineChanged(bool online) { if (online) retryAt = 0f; }

    void Update()
    {
        if (unsyncedFor == null || pushing || Time.unscaledTime < retryAt) return;
        if (!CanSync()) return; // not signed in yet (e.g. at boot): keep waiting
        if (AuthManager.Instance.PlayerId != unsyncedFor)
        {
            // Another account signed in: that save must never go into it.
            unsyncedFor = null;
            return;
        }
        if (!ConnectivityManager.IsOnline) return; // OnOnlineChanged wakes us up
        _ = PushPending();
    }

    async Task PushPending()
    {
        int version = saveVersion;
        bool ok = await Push();
        if (ok)
        {
            // A save that arrived mid-upload still needs its own push.
            if (version == saveVersion) unsyncedFor = null;
            retryDelay = FirstRetry;
            retryAt = 0f;
        }
        else
        {
            retryAt = Time.unscaledTime + retryDelay;
            retryDelay = Mathf.Min(retryDelay * 2f, MaxRetry);
        }
    }

    // Last chance on mobile/desktop before the app is suspended or closed.
    void OnApplicationPause(bool paused) { if (paused && unsyncedFor != null && !pushing) _ = PushPending(); }

    void OnDestroy()
    {
        if (Instance != this) return;
        ProfileManager.CloudPush = null;
        ConnectivityManager.OnlineChanged -= OnOnlineChanged;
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
        // Progress from a previous session never reached the cloud (the game
        // closed first). The local copy is newer: upload it, don't overwrite it.
        if (unsyncedFor != null && unsyncedFor == AuthManager.Instance.PlayerId)
        {
            await PushPending();
            return;
        }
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
        unsyncedFor = null; // never re-upload a profile we are deleting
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

    // Push the local profile up to the cloud. Returns false on failure so the
    // caller (or the retry loop) knows it did not land.
    public async Task<bool> Push()
    {
        if (!CanSync()) return false;
        pushing = true;
        try
        {
            var data = new Dictionary<string, object> { { Key, ProfileManager.ToJson() } };
            await CloudSaveService.Instance.Data.Player.SaveAsync(data);
            return true;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("Cloud push failed, will retry: " + e.Message);
            return false;
        }
        finally { pushing = false; }
    }
}
