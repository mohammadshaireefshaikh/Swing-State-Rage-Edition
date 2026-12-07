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

        // Policy links in a new strip along the bottom: the card grows down
        // only, and everything already on it stays where it was on screen.
        const float Strip = 64f;
        card.sizeDelta += new Vector2(0f, Strip);
        card.anchoredPosition -= new Vector2(0f, Strip * 0.5f);
        foreach (RectTransform child in card) child.anchoredPosition += new Vector2(0f, Strip * 0.5f);
        var canvas = card.GetComponentInParent<Canvas>();
        if (canvas != null) Legal.AddLinks(card, canvas.rootCanvas.transform, new Vector2(0f, -card.sizeDelta.y * 0.5f + 34f));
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
        if (CloudSaveManager.Instance != null) await CloudSaveManager.Instance.Push();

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
