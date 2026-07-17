using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Home screen controller: panel switching and button actions.
// Panels are plain GameObjects toggled active/inactive.
public class MainMenuUI : MonoBehaviour
{
    public const string LevelSceneName = "GameScene";

    public GameObject homePanel;
    public GameObject settingsPanel;
    public GameObject multiplayerPanel;
    public GameObject inventoryPanel;
    public GameObject characterPanel;
    public InputField addressInput;

    void Start()
    {
        ShowHome();
        // Apply the saved color to the lobby character on boot.
        GameObject menuChar = GameObject.Find("MenuCharacter");
        if (menuChar != null) CharacterColors.Apply(menuChar, ProfileManager.Profile.colorIndex);
    }

    void SetPanels(GameObject active)
    {
        GameObject[] all = { homePanel, settingsPanel, multiplayerPanel, inventoryPanel, characterPanel };
        foreach (GameObject p in all)
            if (p != null) p.SetActive(p == active);
    }

    public void ShowHome() { SetPanels(homePanel); }
    public void ShowSettings() { SetPanels(settingsPanel); }
    public void ShowMultiplayer() { SetPanels(multiplayerPanel); }
    public void ShowInventory() { SetPanels(inventoryPanel); }
    public void ShowCharacter() { SetPanels(characterPanel); }

    public void StartSinglePlayer()
    {
        // If an online lobby is running, START means "begin the networked
        // match": the host loads via NGO so every player comes along; a
        // plain scene load here would orphan the networked players.
        var nm = NetworkManager.Singleton;
        if (nm != null && nm.IsListening)
        {
            if (nm.IsHost)
                nm.SceneManager.LoadScene(LevelSceneName, LoadSceneMode.Single);
            else
                Debug.Log("Waiting for the host to start the game.");
            return;
        }

        MultiplayerConfig.Reset();
        SceneManager.LoadScene(LevelSceneName);
    }

    // LAN fallback: direct-IP host.
    public void CreateRoom()
    {
        MultiplayerConfig.mode = MultiplayerConfig.Mode.Host;
        SceneManager.LoadScene(LevelSceneName);
    }

    // LAN fallback: direct-IP join.
    public void JoinRoom()
    {
        MultiplayerConfig.mode = MultiplayerConfig.Mode.Client;
        MultiplayerConfig.address = addressInput != null && !string.IsNullOrWhiteSpace(addressInput.text)
            ? addressInput.text.Trim()
            : "127.0.0.1";
        SceneManager.LoadScene(LevelSceneName);
    }

    public void ExitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
