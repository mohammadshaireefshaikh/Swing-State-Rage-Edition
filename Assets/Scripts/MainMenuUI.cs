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

    TMP_Text startLabel, coinLabel, modeLabel;
    string startText;
    bool wasPartner;
    int shownCoins = -1, shownLevel = -1;
    GameObject leaveButton, invitePopup;
    string shownStatus = "";
    float unsyncedSince = -1f;
    bool syncWarned;

    // Co-op lobby: once a friend is in, both land on the home screen and the
    // START button becomes the READY toggle (with the countdown on it).
    void Update()
    {
        var nm = NetworkManager.Singleton;
        bool partner = nm != null && nm.IsListening && ReadyUpController.PartnerPresent;
        if (partner && !wasPartner) ShowHome();
        wasPartner = partner;

        // Real coin balance and level (these labels used to be fixed text).
        var p = ProfileManager.Profile;
        if (coinLabel != null && p.coins != shownCoins) { shownCoins = p.coins; coinLabel.text = p.coins.ToString("N0"); }
        if (modeLabel != null && p.level != shownLevel) { shownLevel = p.level; modeLabel.text = "TOWER  -  LEVEL " + p.level; }
        if (leaveButton != null)
        {
            bool inLobby = (nm != null && nm.IsListening) || (SessionManager.Instance != null && SessionManager.Instance.InLobby);
            if (leaveButton.activeSelf != inLobby) leaveButton.SetActive(inLobby);
        }

        // Lobby progress ("Searching...", "Joined!") as a toast on the home screen.
        var sm = SessionManager.Instance;
        if (sm != null && sm.Status != shownStatus)
        {
            shownStatus = sm.Status;
            if (!string.IsNullOrEmpty(shownStatus) && homePanel != null && homePanel.activeSelf) ShowToast(shownStatus, 3f);
        }

        // Progress that has not reached the cloud for a while: say so once, so
        // a player switching devices knows why their coins aren't there yet.
        var cs = CloudSaveManager.Instance;
        bool unsynced = cs != null && cs.HasUnsyncedChanges;
        if (!unsynced) { unsyncedSince = -1f; syncWarned = false; }
        else if (unsyncedSince < 0f) unsyncedSince = Time.unscaledTime;
        else if (!syncWarned && Time.unscaledTime - unsyncedSince > 20f
                 && homePanel != null && homePanel.activeSelf && !(GameFlow.Instance != null && GameFlow.Instance.Playing))
        {
            syncWarned = true;
            ShowToast("Progress saved on this device. It will sync to your account when the connection is back.", 6f);
        }

        // A friend's invite: pop-up with ACCEPT and DECLINE.
        if (FriendsManager.PendingInvite != null && invitePopup == null && !(GameFlow.Instance != null && GameFlow.Instance.Playing))
            ShowInvite(FriendsManager.PendingInvite);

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
            var coin = homePanel.transform.Find("CoinPill/Amount");
            if (coin != null) coinLabel = coin.GetComponent<TMP_Text>();
            var mode = homePanel.transform.Find("ModePill/Mode");
            if (mode != null) modeLabel = mode.GetComponent<TMP_Text>();

            // LEAVE: the only thing that splits a pair (or closes an empty
            // lobby so START plays solo again). Sits above the mode pill.
            if (sb != null)
            {
                var btn = LobbyUI.MakeButton(homePanel.transform, "LeaveLobbyButton", "LEAVE LOBBY",
                    Vector2.zero, new Vector2(320f, 40f), UiStyle.Danger, 18f,
                    () => { if (CoopRunGuard.Instance != null) CoopRunGuard.Instance.LeaveRun(); }, out _);
                var rt = (RectTransform)btn.transform; var src = (RectTransform)sb;
                rt.anchorMin = src.anchorMin; rt.anchorMax = src.anchorMax; rt.pivot = src.pivot;
                rt.anchoredPosition = src.anchoredPosition + new Vector2(0f, 160f);
                leaveButton = btn.gameObject;
                leaveButton.SetActive(false);
            }

            // RANDOM MATCH: pairs you with any player who is also searching.
            var mp = homePanel.transform.Find("MULTIPLAYERButton") as RectTransform;
            if (mp != null)
            {
                var btn = LobbyUI.MakeButton(homePanel.transform, "RandomMatchButton", "RANDOM MATCH",
                    Vector2.zero, new Vector2(330f, 52f), UiStyle.Go, 15f,
                    () => { if (SessionManager.Instance != null) SessionManager.Instance.QuickMatch(); }, out _);
                var rt = (RectTransform)btn.transform;
                rt.anchorMin = mp.anchorMin; rt.anchorMax = mp.anchorMax; rt.pivot = mp.pivot;
                rt.sizeDelta = mp.sizeDelta;   // same footprint: never covers the party slots
                rt.anchoredPosition = mp.anchoredPosition + new Vector2(0f, mp.sizeDelta.y + 12f);
            }

            // PAINT: body-part colours, bought with coins.
            var ws = homePanel.transform.Find("WORKSHOPButton") as RectTransform;
            if (ws != null)
            {
                var btn = LobbyUI.MakeButton(homePanel.transform, "PaintButton", "PAINT",
                    Vector2.zero, ws.sizeDelta, UiStyle.Fun, 15f, OpenPaint, out _);
                var rt = (RectTransform)btn.transform;
                rt.anchorMin = ws.anchorMin; rt.anchorMax = ws.anchorMax; rt.pivot = ws.pivot;
                rt.anchoredPosition = ws.anchoredPosition + new Vector2(0f, ws.sizeDelta.y + 12f);
            }
        }
        // Scene-authored buttons (START, MULTIPLAYER, SETTINGS...) get the same
        // hover / press / focus states and shadow as the code-built ones.
        foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (c.isRootCanvas) UiStyle.ApplyAll(c);
        // Came back from a run by pressing RETRY: ready up straight away.
        if (ReadyUpController.ReadyOnReturn)
        {
            ReadyUpController.ReadyOnReturn = false;
            if (Net.Listening && ReadyUpController.Instance != null) ReadyUpController.Instance.SetLocalReady(true);
        }
        ShowHome();
        // Apply the saved color to the lobby character on boot.
        GameObject menuChar = GameObject.Find("MenuCharacter");
        if (menuChar != null) Paint.Apply(menuChar, ProfileManager.Profile.colorIndex, ProfileManager.Profile.paint);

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

    void OpenPaint()
    {
        var canvas = GetComponentInParent<Canvas>();
        if (canvas == null) canvas = GetComponentInChildren<Canvas>();
        if (canvas == null) return;
        SetPanels(null);
        PaintUI.Open(canvas, ShowHome);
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
        Juice.Sfx("toast", 1f, 0.4f);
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

    void ShowInvite(LobbyInvite invite)
    {
        var canvas = GetComponentInParent<Canvas>();
        if (canvas == null) canvas = GetComponentInChildren<Canvas>();
        if (canvas == null) return;

        invitePopup = new GameObject("InvitePopup", typeof(RectTransform));
        invitePopup.transform.SetParent(canvas.transform, false);
        var rt = invitePopup.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(0f, 120f);
        rt.sizeDelta = new Vector2(560f, 210f);
        invitePopup.AddComponent<UnityEngine.UI.Image>().color = new Color(0.04f, 0.06f, 0.09f, 0.97f);

        var text = LobbyUI.MakeText(invitePopup.transform, "Text", 26f, new Vector2(0f, 45f), new Vector2(520f, 80f), Color.white);
        text.text = "<b>" + (string.IsNullOrEmpty(invite.from) ? "A friend" : invite.from) + "</b>\ninvited you to play";

        LobbyUI.MakeButton(invitePopup.transform, "Accept", "ACCEPT", new Vector2(-125f, -55f), new Vector2(220f, 60f),
            UiStyle.Go, 24f, () =>
            {
                CloseInvite();
                ShowHome();
                if (SessionManager.Instance != null) SessionManager.Instance.JoinByCode(invite.code);
            }, out _);
        LobbyUI.MakeButton(invitePopup.transform, "Decline", "DECLINE", new Vector2(125f, -55f), new Vector2(220f, 60f),
            UiStyle.Neutral, 24f, CloseInvite, out _);
    }

    void CloseInvite()
    {
        FriendsManager.PendingInvite = null;
        if (invitePopup != null) Destroy(invitePopup);
        invitePopup = null;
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
                ShowToast("Waiting for your friend to join. LEAVE LOBBY to play solo.");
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
