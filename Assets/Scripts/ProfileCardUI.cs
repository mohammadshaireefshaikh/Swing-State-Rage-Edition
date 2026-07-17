using UnityEngine;
using UnityEngine.UI;

// Keeps the top-left profile card in sync with the JSON profile.
public class ProfileCardUI : MonoBehaviour
{
    public Text nameText;
    public Text levelText;
    public Text avatarInitial;

    void OnEnable()
    {
        Refresh();
    }

    public void Refresh()
    {
        var p = ProfileManager.Profile;
        if (nameText != null) nameText.text = p.playerName;
        if (levelText != null) levelText.text = "LV " + p.level;
        if (avatarInitial != null && p.playerName.Length > 0)
            avatarInitial.text = p.playerName.Substring(0, 1);
    }
}
