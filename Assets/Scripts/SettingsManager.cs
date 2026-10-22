using System.Collections;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Game settings. Values live in the player profile (PlayerProfile), so Cloud
// Save carries them with the account rather than leaving them on one machine.
// Writes are debounced: dragging the volume slider changes the sound instantly
// but only saves (and pushes to the cloud) once the player settles.
public class SettingsManager : MonoBehaviour
{
    public Slider volumeSlider;
    public Toggle swingKeysToggle;
    public Toggle touchControlsToggle;
    // Optional: shows "Logged in as X - 6 days left". Handy for confirming the
    // remembered-login window without digging through PlayerPrefs.
    public TMP_Text sessionInfoText;

    const string LoginSceneName = "Login";
    const float SaveDelay = 0.6f;
    static Coroutine pendingSave;
    static SettingsManager runner;

    public static float MasterVolume
    {
        get { return ProfileManager.Profile.masterVolume; }
        set
        {
            ProfileManager.Profile.masterVolume = Mathf.Clamp01(value);
            AudioListener.volume = ProfileManager.Profile.masterVolume;
            RequestSave();
        }
    }

    // A / D swing assist. Read by WebShooterController each physics step.
    public static bool SwingKeysEnabled
    {
        get { return ProfileManager.Profile.swingKeys; }
        set { ProfileManager.Profile.swingKeys = value; RequestSave(); }
    }

    void Awake()
    {
        runner = this;
    }

    void Start()
    {
        AudioListener.volume = ProfileManager.Profile.masterVolume;

        if (volumeSlider != null)
        {
            volumeSlider.SetValueWithoutNotify(ProfileManager.Profile.masterVolume);
            volumeSlider.onValueChanged.AddListener(SetVolume);
        }

        if (swingKeysToggle != null)
        {
            swingKeysToggle.SetIsOnWithoutNotify(ProfileManager.Profile.swingKeys);
            swingKeysToggle.onValueChanged.AddListener(SetSwingKeys);
        }

        RefreshSessionInfo();
    }

    public void SetVolume(float value) { MasterVolume = value; }

    public void SetSwingKeys(bool on) { SwingKeysEnabled = on; }

    // Re-reads the profile into the widgets — call after a cloud pull so the
    // menu shows the account's settings, not the local defaults.
    public void Refresh()
    {
        AudioListener.volume = ProfileManager.Profile.masterVolume;
        if (volumeSlider != null) volumeSlider.SetValueWithoutNotify(ProfileManager.Profile.masterVolume);
        if (swingKeysToggle != null) swingKeysToggle.SetIsOnWithoutNotify(ProfileManager.Profile.swingKeys);
        RefreshSessionInfo();
    }

    void RefreshSessionInfo()
    {
        if (sessionInfoText == null) return;
        sessionInfoText.text = SessionCache.IsValid
            ? "Logged in as " + SessionCache.Username +
              " - stays signed in " + SessionCache.DaysLeft + " more day(s)"
            : "Not signed in";
    }

    // Hook this to the settings LOGOUT button.
    //
    // Manual logout is the ONLY thing that forgets the machine: it drops our
    // PlayerPrefs record and Unity's session token, so the next launch shows
    // the login card instead of signing in silently.
    public async void Logout()
    {
        // Flush any debounced settings write, then AWAIT the cloud push. Signing
        // out first would make CloudSaveManager.CanSync() false and silently
        // drop the player's last volume/toggle change.
        if (pendingSave != null)
        {
            if (runner != null) runner.StopCoroutine(pendingSave);
            pendingSave = null;
            ProfileManager.Save();
        }
        if (CloudSaveManager.Instance != null) await CloudSaveManager.Instance.Push();

        // A live lobby must not survive into the login screen — NetworkManager
        // is DontDestroyOnLoad, so without this the next player inherits it.
        var nm = NetworkManager.Singleton;
        if (nm != null && nm.IsListening) nm.Shutdown();

        if (AuthManager.Instance != null) AuthManager.Instance.Logout();
        else SessionCache.Clear();

        // Wipe the local profile too. Cloud Save seeds an empty account from
        // whatever profile.json holds, so leaving it would hand the next player
        // to log in on this machine the previous player's high score and name.
        ProfileManager.ResetLocal();

        RefreshSessionInfo();
        SceneManager.LoadScene(LoginSceneName);
    }

    static void RequestSave()
    {
        if (runner == null) { ProfileManager.Save(); return; }
        if (pendingSave != null) runner.StopCoroutine(pendingSave);
        pendingSave = runner.StartCoroutine(SaveSoon());
    }

    static IEnumerator SaveSoon()
    {
        yield return new WaitForSecondsRealtime(SaveDelay);
        ProfileManager.Save();
        pendingSave = null;
    }

    // Applies the saved volume at boot even if the settings screen is never opened.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void ApplySavedVolume()
    {
        AudioListener.volume = ProfileManager.Profile.masterVolume;
    }
}
