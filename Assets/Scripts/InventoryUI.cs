using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Inventory panel logic: 10 color swatches recolor the lobby character,
// persist the choice in the profile, and highlight the current pick.
public class InventoryUI : MonoBehaviour
{
    public TMP_Text selectedLabel;
    // Swatch buttons assigned in order; their outline child is toggled as the
    // selection highlight.
    public Button[] swatches;

    void OnEnable()
    {
        Refresh();
    }

    public void SelectColor(int index)
    {
        ProfileManager.Profile.colorIndex = index;
        ProfileManager.Save();
        ProfileManager.AddAchievement("Fashionista - changed character color");
        Refresh();
    }

    void Refresh()
    {
        int current = ProfileManager.Profile.colorIndex;
        if (selectedLabel != null)
            selectedLabel.text = "SELECTED:  " + CharacterColors.Names[current].ToUpper();

        GameObject menuChar = GameObject.Find("MenuCharacter");
        if (menuChar != null) Paint.Apply(menuChar, current, ProfileManager.Profile.paint);

        // If we're in an online lobby the visible body is a networked player;
        // push the new color through its synced variable so the friend sees it.
        foreach (var p in FindObjectsByType<NetworkPlayerSetup>())
            p.RefreshColorFromProfile();

        for (int i = 0; i < swatches.Length; i++)
        {
            Transform frame = swatches[i] != null ? swatches[i].transform.Find("SelectedFrame") : null;
            if (frame != null) frame.gameObject.SetActive(i == current);
        }
    }
}
