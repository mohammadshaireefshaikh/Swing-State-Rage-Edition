using System.Collections;
using UnityEngine;
using UnityEngine.UI;

// Game settings. Values live in the player profile (PlayerProfile), so Cloud
// Save carries them with the account rather than leaving them on one machine.
// Writes are debounced: dragging the volume slider changes the sound instantly
// but only saves (and pushes to the cloud) once the player settles.
public class SettingsManager : MonoBehaviour
{
    public Slider volumeSlider;
    public Toggle swingKeysToggle;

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
