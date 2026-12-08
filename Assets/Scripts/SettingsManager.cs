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
        BuildControlRows();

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

    // PRD v2 control settings, built in code like the lobby's ready row. Each
    // is one button that flips its value; all live in the profile, so they
    // follow the account. The card grows to make room: rows above the middle
    // move up, rows below move down, and the new ones fill the gap.
    void BuildControlRows()
    {
        Transform anchor = swingKeysToggle != null ? swingKeysToggle.transform : volumeSlider != null ? volumeSlider.transform : null;
        while (anchor != null && anchor.name != "Card") anchor = anchor.parent;
        var card = anchor as RectTransform;
        if (card == null) return;

        const float Grow = 250f;
        card.sizeDelta += new Vector2(0f, Grow);
        foreach (RectTransform child in card)
            child.anchoredPosition += new Vector2(0f, child.anchoredPosition.y >= 0f ? Grow * 0.5f : -Grow * 0.5f);

        Row(card, 75f, () => "WEB HAND:  " + (P.rightHand ? "RIGHT" : "LEFT"), () => P.rightHand = !P.rightHand);
        Row(card, 17f, () => "REEL WITH W / S:  " + OnOff(P.reelKeys) + (P.reelKeys ? "" : "   (harder)"), () => P.reelKeys = !P.reelKeys);
        Row(card, -41f, () => "SWING WITH Q / E:  " + OnOff(P.qeKeys) + (P.qeKeys ? "   (easier)" : ""), () => P.qeKeys = !P.qeKeys);
        Row(card, -99f, () => "REDUCED MOTION:  " + OnOff(P.reducedMotion), () => P.reducedMotion = !P.reducedMotion);

        // Policy links and DELETE ACCOUNT in a new strip along the bottom: the
        // card grows down only, and everything already on it stays put.
        const float Strip = 120f;
        card.sizeDelta += new Vector2(0f, Strip);
        card.anchoredPosition -= new Vector2(0f, Strip * 0.5f);
        foreach (RectTransform child in card) child.anchoredPosition += new Vector2(0f, Strip * 0.5f);
        var canvas = card.GetComponentInParent<Canvas>();
        if (canvas == null) return;
        Transform screen = canvas.rootCanvas.transform;
        float bottom = -card.sizeDelta.y * 0.5f;
        Legal.AddLinks(card, screen, new Vector2(0f, bottom + 92f));
        LobbyUI.MakeButton(card, "DeleteAccount", "DELETE ACCOUNT", new Vector2(0f, bottom + 36f), new Vector2(500f, 44f),
            new Color(0.45f, 0.08f, 0.08f), 18f, () => ConfirmDelete(screen), out _);
    }

    // ---------------------------------------------------------- delete account

    // Step one: a full-screen warning. Nothing is deleted until DELETE FOREVER.
    void ConfirmDelete(Transform screen)
    {
        var root = new GameObject("DeleteConfirm", typeof(RectTransform));
        root.transform.SetParent(screen, false);
        var rt = (RectTransform)root.transform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        root.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.85f);

        var box = new GameObject("Box", typeof(RectTransform));
        box.transform.SetParent(root.transform, false);
        ((RectTransform)box.transform).sizeDelta = new Vector2(680f, 380f);
        box.AddComponent<Image>().color = new Color(0.08f, 0.09f, 0.12f, 1f);

        var title = LobbyUI.MakeText(box.transform, "Title", 34f, new Vector2(0f, 135f), new Vector2(620f, 50f), new Color(1f, 0.4f, 0.4f));
        title.text = "<b>DELETE ACCOUNT?</b>";
        var body = LobbyUI.MakeText(box.transform, "Body", 22f, new Vector2(0f, 35f), new Vector2(620f, 140f), Color.white);
        body.text = "This permanently deletes your account, level, scores, coins, paint and friends list. " +
                    "It cannot be undone, and the username may not come back.";
        body.textWrappingMode = TextWrappingModes.Normal;

        Button yes = null, no = null;
        yes = LobbyUI.MakeButton(box.transform, "Yes", "DELETE FOREVER", new Vector2(-150f, -120f), new Vector2(270f, 64f),
            new Color(0.7f, 0.1f, 0.1f), 22f, () =>
            {
                yes.interactable = no.interactable = false;
                body.text = "Deleting your account...";
                DeleteAccount(root, body, yes, no);
            }, out _);
        no = LobbyUI.MakeButton(box.transform, "No", "CANCEL", new Vector2(150f, -120f), new Vector2(270f, 64f),
            new Color(0.25f, 0.27f, 0.33f), 22f, () => Destroy(root), out _);
    }

    // Step two. Order matters: everything tied to the account is removed while
    // still signed in, and the account itself goes last.
    async void DeleteAccount(GameObject popup, TMP_Text body, Button yes, Button no)
    {
        if (AuthManager.Instance == null || !AuthManager.Instance.IsSignedIn)
        {
            body.text = "You need to be online and signed in to delete your account.";
            no.interactable = true;
            return;
        }
        if (pendingSave != null && runner != null) { runner.StopCoroutine(pendingSave); pendingSave = null; }

        CoopRunGuard.DropSession(); // leave any lobby first
        if (FriendsManager.Instance != null)
        {
            var fm = FriendsManager.Instance;
            var others = new System.Collections.Generic.List<string>();
            foreach (var r in fm.Friends) if (r != null) others.Add(r.Id);
            foreach (var r in fm.Incoming) if (r != null) others.Add(r.Id);
            foreach (var r in fm.Outgoing) if (r != null) others.Add(r.Id);
            foreach (string id in others)
            {
                try { await Unity.Services.Friends.FriendsService.Instance.DeleteRelationshipAsync(id); }
                catch (System.Exception e) { Debug.LogWarning("Friend removal failed: " + e.Message); }
            }
        }
        if (CloudSaveManager.Instance != null) await CloudSaveManager.Instance.DeleteCloud();

        try
        {
            await Unity.Services.Authentication.AuthenticationService.Instance.DeleteAccountAsync();
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("Account delete failed: " + e.Message);
            if (body != null) body.text = "Could not delete the account. Check your connection and try again, " +
                                          "or email " + Legal.Contact + ".";
            if (yes != null) yes.interactable = true;
            if (no != null) no.interactable = true;
            return;
        }

        // Gone on the server: now forget it on this device too.
        if (AuthManager.Instance != null) AuthManager.Instance.Logout();
        ProfileManager.ResetLocal(); // does not push, so nothing goes back up
        SceneManager.LoadScene(LoginSceneName);
    }

    // Read fresh every time: a cloud pull swaps the whole profile object.
    static PlayerProfile P => ProfileManager.Profile;

    static string OnOff(bool on) { return on ? "ON" : "OFF"; }

    static void Row(Transform card, float y, System.Func<string> label, System.Action flip)
    {
        TMP_Text text = null;
        LobbyUI.MakeButton(card, "ControlRow", label(), new Vector2(0f, y), new Vector2(560f, 50f),
            new Color(0.16f, 0.2f, 0.28f), 20f,
            () => { flip(); text.text = label(); RequestSave(); }, out text);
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
        if (CloudSaveManager.Instance != null)
        {
            if (!await CloudSaveManager.Instance.Push())
                Debug.LogWarning("Logout: last cloud upload failed; unsynced progress on this device is discarded.");
            CloudSaveManager.Instance.ForgetUnsynced(); // local profile is wiped below
        }

        // A live lobby must not survive into the login screen — NetworkManager
        // is DontDestroyOnLoad, so without this the next player inherits it.
        CoopRunGuard.DropSession();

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
