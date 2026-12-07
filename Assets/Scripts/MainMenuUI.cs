using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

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
    public GameObject friendsPanel;
    public TMP_InputField addressInput;

    TMP_Text startLabel;
    string startText;
    bool wasPartner;

    // Co-op lobby: once a friend is in, both land on the home screen and the
    // START button becomes the READY toggle (with the countdown on it).
    void Update()
    {
        var nm = NetworkManager.Singleton;
        bool partner = nm != null && nm.IsListening && ReadyUpController.PartnerPresent;
        if (partner && !wasPartner) ShowHome();
        wasPartner = partner;

        if (startLabel == null) return;
        if (!partner) startLabel.text = startText;
        else if (!ReadyUpController.LocalReady) startLabel.text = "R E A D Y";
        else if (ReadyUpController.CountdownActive)
            startLabel.text = "STARTING " + Mathf.CeilToInt(ReadyUpController.CountdownRemaining);
        else startLabel.text = "WAITING";
    }

    void Start()
    {
        if (homePanel != null)
        {
            var sb = homePanel.transform.Find("StartButton");
            if (sb != null) startLabel = sb.GetComponentInChildren<TMP_Text>(true);
            if (startLabel != null) startText = startLabel.text;
        }
        ShowHome();
        // Apply the saved color to the lobby character on boot.
        GameObject menuChar = GameObject.Find("MenuCharacter");
        if (menuChar != null) CharacterColors.Apply(menuChar, ProfileManager.Profile.colorIndex);

        // Application.Quit() is a no-op in a browser tab, so an EXIT button
        // there is a button that visibly does nothing. Hide it rather than ship
        // dead UI.
#if UNITY_WEBGL && !UNITY_EDITOR
        if (homePanel != null)
        {
            var exit = homePanel.transform.Find("ExitButton");
            if (exit != null) exit.gameObject.SetActive(false);
        }
#endif

        // A run that ended because somebody disconnected owes the player an
        // explanation: the in-game overlay is gone by the time we land here.
        if (!string.IsNullOrEmpty(CoopRunGuard.LastAbortReason))
        {
            ShowToast(CoopRunGuard.LastAbortReason);
            CoopRunGuard.ClearAbortReason();
        }
    }

    void SetPanels(GameObject active)
    {
        GameObject[] all = { homePanel, settingsPanel, multiplayerPanel, inventoryPanel,
                             characterPanel, friendsPanel };
        foreach (GameObject p in all)
            if (p != null) p.SetActive(p == active);
    }

    public void ShowHome() { SetPanels(homePanel); }
    public void ShowSettings() { SetPanels(settingsPanel); }
    public void ShowMultiplayer() { SetPanels(multiplayerPanel); }
    public void ShowInventory() { SetPanels(inventoryPanel); }
    public void ShowCharacter() { SetPanels(characterPanel); }
    public void ShowFriends() { SetPanels(friendsPanel); }

    // Transient banner, built on demand so it needs no scene wiring.
    public void ShowToast(string message, float seconds = 4.5f)
    {
        var canvas = GetComponentInParent<Canvas>();
        if (canvas == null) canvas = GetComponentInChildren<Canvas>();
        if (canvas == null) { Debug.Log("Toast: " + message); return; }

        var go = new GameObject("Toast", typeof(RectTransform));
        go.transform.SetParent(canvas.transform, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -40f);
        rt.sizeDelta = new Vector2(1000f, 60f);

        var bg = go.AddComponent<UnityEngine.UI.Image>();
        bg.color = new Color(0.55f, 0.16f, 0.16f, 0.94f);

        var txtGO = new GameObject("Text", typeof(RectTransform));
        txtGO.transform.SetParent(go.transform, false);
        var trt = txtGO.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
        trt.offsetMin = Vector2.zero; trt.offsetMax = Vector2.zero;
        var t = txtGO.AddComponent<TextMeshProUGUI>();
        t.text = message;
        t.fontSize = 24f;
        t.alignment = TextAlignmentOptions.Center;
        t.color = Color.white;
        t.raycastTarget = false;
        if (TMP_Settings.defaultFontAsset != null) t.font = TMP_Settings.defaultFontAsset;

        Destroy(go, seconds);
    }

    public void StartSinglePlayer()
    {
        // If an online lobby is running, START means "begin the networked
        // match": the host loads via NGO so every player comes along; a
        // plain scene load here would orphan the networked players.
        var nm = NetworkManager.Singleton;
        if (nm != null && nm.IsListening)
        {
            // In a lobby this button is the READY toggle; the run itself is
            // started by ReadyUpController once the countdown ends.
            if (ReadyUpController.PartnerPresent && ReadyUpController.Instance != null)
                ReadyUpController.Instance.SetLocalReady(!ReadyUpController.LocalReady);
            else
                ShowToast("Waiting for your friend to join.");
            return;
        }

        MultiplayerConfig.Reset();
        // Solo: the run starts right here in the menu scene (camera eases out).
        if (GameFlow.Instance != null) { GameFlow.Instance.StartRun(); return; }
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
