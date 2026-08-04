using UnityEngine;
using UnityEngine.UI;

// First-launch name prompt. Saves to the JSON profile AND PlayerPrefs
// ("PlayerName"). Shown once; skipped on later launches.
public class NameEntryUI : MonoBehaviour
{
    const string SetKey = "PlayerNameSet";
    public const string NameKey = "PlayerName";

    public GameObject panel;
    public InputField nameInput;

    void Start()
    {
        // When the player is signed in, their account username is the character
        // name, so this prompt is skipped entirely.
        bool signedIn = AuthManager.Instance != null && AuthManager.Instance.IsSignedIn;
        bool needsName = !signedIn && PlayerPrefs.GetInt(SetKey, 0) == 0;
        if (panel != null) panel.SetActive(needsName);
    }

    public void Confirm()
    {
        string entered = nameInput != null ? nameInput.text.Trim() : "";
        if (string.IsNullOrEmpty(entered)) entered = "STICK-MAN";
        if (entered.Length > 16) entered = entered.Substring(0, 16);

        ProfileManager.Profile.playerName = entered.ToUpperInvariant();
        ProfileManager.Save();
        PlayerPrefs.SetString(NameKey, ProfileManager.Profile.playerName);
        PlayerPrefs.SetInt(SetKey, 1);
        PlayerPrefs.Save();

        panel.SetActive(false);

        // Refresh the profile card immediately.
        var card = Object.FindFirstObjectByType<ProfileCardUI>();
        if (card != null) card.Refresh();
    }
}
