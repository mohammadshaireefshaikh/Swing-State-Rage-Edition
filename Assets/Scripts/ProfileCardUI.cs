using TMPro;
using UnityEngine;

// Keeps the top-left profile card in sync with the JSON profile.
public class ProfileCardUI : MonoBehaviour
{
    public TMP_Text nameText;
    public TMP_Text levelText;
    public TMP_Text avatarInitial;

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
