using UnityEngine;
using UnityEngine.UI;

// Audio settings backed by PlayerPrefs. Volume is applied globally via
// AudioListener.volume so it affects every scene without an AudioMixer.
public class SettingsManager : MonoBehaviour
{
    const string VolumeKey = "MasterVolume";

    public Slider volumeSlider;

    void Start()
    {
        float saved = PlayerPrefs.GetFloat(VolumeKey, 1f);
        AudioListener.volume = saved;
        if (volumeSlider != null)
        {
            volumeSlider.SetValueWithoutNotify(saved);
            volumeSlider.onValueChanged.AddListener(SetVolume);
        }
    }

    public void SetVolume(float value)
    {
        AudioListener.volume = value;
        PlayerPrefs.SetFloat(VolumeKey, value);
        PlayerPrefs.Save();
    }

    // Called once at game boot so saved volume applies even if the player
    // never opens the settings page.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void ApplySavedVolume()
    {
        AudioListener.volume = PlayerPrefs.GetFloat(VolumeKey, 1f);
    }
}
