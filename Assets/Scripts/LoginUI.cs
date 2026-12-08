using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

// Login screen controller. Wires the email/password fields to AuthManager
// and loads the main menu on a successful sign-in or sign-up.
public class LoginUI : MonoBehaviour
{
    public const string MenuScene = "MainMenu";

    public TMP_InputField usernameInput;
    public TMP_InputField passwordInput;
    public TMP_Text statusText;
    // The whole username/password card. Hidden during the silent re-login so
    // returning players never see a login form they don't need to fill in.
    public GameObject loginCard;

    // How long to wait for the internet before giving up on the silent
    // re-login and showing the form. The reconnect overlay is on top anyway.
    const float OfflineWaitSeconds = 10f;

    bool autoLoginRunning;
    TMP_Text autoText;
    // Age and terms check for new accounts, plus the policy links.
    bool agreed;
    TMP_Text agreeText;
    GameObject legalRow;

    void Start()
    {
        BuildAutoBanner();
        BuildLegalRow();
        _ = TryAutoLogin();
    }

    void Update()
    {
        // While auto-login owns the screen it writes its own messages.
        if (autoLoginRunning) return;
        if (AuthManager.Instance != null && statusText != null)
            statusText.text = AuthManager.Instance.Status;
    }

    // Silent re-login path. Runs once on scene load: if PlayerPrefs holds a
    // login younger than SessionCache.MaxDays days and Unity still has its
    // session token, go straight to the menu.
    async Task TryAutoLogin()
    {
        if (AuthManager.Instance == null || !SessionCache.Exists)
        {
            ShowCard(true);
            return;
        }

        autoLoginRunning = true;
        ShowCard(false);
        Say(SessionCache.IsValid
            ? "Welcome back, " + SessionCache.Username + "..."
            : "Session expired. Signing out...");

        // No point attempting a token exchange with no internet.
        float waited = 0f;
        while (!ConnectivityManager.IsOnline && waited < OfflineWaitSeconds)
        {
            await Task.Yield();
            waited += Time.unscaledDeltaTime;
        }

        bool ok = ConnectivityManager.IsOnline
                  && await AuthManager.Instance.TryRestoreSession();

        if (ok)
        {
            await EnterGame();
            return; // scene is changing; leave the card hidden
        }

        autoLoginRunning = false;
        ShowCard(true);
        if (!ConnectivityManager.IsOnline) Say("No internet. Connect and try again.");
    }

    void ShowCard(bool show)
    {
        if (loginCard != null) loginCard.SetActive(show);
        if (legalRow != null) legalRow.SetActive(show);
        if (autoText != null) autoText.transform.parent.gameObject.SetActive(!show);
    }

    // Writes to the auto-login banner and, when it is visible, to the card's
    // own status line too. The banner exists because `statusText` lives inside
    // the card, so it disappears exactly when the auto-login needs to talk.
    void Say(string msg)
    {
        if (autoText != null) autoText.text = msg;
        if (statusText != null && statusText.gameObject.activeInHierarchy)
            statusText.text = msg;
    }

    // Built at runtime so it needs no scene wiring and cannot be broken by a
    // hierarchy change on the login card.
    void BuildAutoBanner()
    {
        var canvas = GetComponentInChildren<Canvas>();
        if (canvas == null) canvas = FindFirstObjectByType<Canvas>();
        if (canvas == null) return;

        var holder = new GameObject("AutoLoginBanner", typeof(RectTransform));
        holder.transform.SetParent(canvas.transform, false);
        var hrt = holder.GetComponent<RectTransform>();
        hrt.anchorMin = hrt.anchorMax = hrt.pivot = new Vector2(0.5f, 0.5f);
        hrt.anchoredPosition = Vector2.zero;
        hrt.sizeDelta = new Vector2(900f, 200f);

        var txtGO = new GameObject("Text", typeof(RectTransform));
        txtGO.transform.SetParent(holder.transform, false);
        var trt = txtGO.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
        trt.offsetMin = Vector2.zero; trt.offsetMax = Vector2.zero;
        autoText = txtGO.AddComponent<TextMeshProUGUI>();
        autoText.fontSize = 34;
        autoText.fontStyle = FontStyles.Bold;
        autoText.alignment = TextAlignmentOptions.Center;
        autoText.color = Color.white;
        autoText.raycastTarget = false;
        if (TMP_Settings.defaultFontAsset != null) autoText.font = TMP_Settings.defaultFontAsset;

        holder.SetActive(false);
    }

    // Bottom of the login screen: the tick box SIGN UP needs, and links to
    // the privacy policy and terms (readable before making an account).
    void BuildLegalRow()
    {
        var canvas = GetComponentInChildren<Canvas>();
        if (canvas == null) canvas = FindFirstObjectByType<Canvas>();
        if (canvas == null) return;

        legalRow = new GameObject("LegalRow", typeof(RectTransform));
        legalRow.transform.SetParent(canvas.transform, false);
        var rt = (RectTransform)legalRow.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 30f);
        rt.sizeDelta = new Vector2(900f, 120f);

        LobbyUI.MakeButton(legalRow.transform, "AgeCheck", "", new Vector2(0f, 85f), new Vector2(860f, 48f),
            new Color(0.12f, 0.14f, 0.2f, 0.92f), 19f, () => { agreed = !agreed; DrawAgree(); }, out agreeText);
        DrawAgree();
        Legal.AddLinks(legalRow.transform, canvas.transform, new Vector2(0f, 25f));
        legalRow.SetActive(loginCard == null || loginCard.activeSelf);
    }

    void DrawAgree()
    {
        if (agreeText == null) return;
        // Fixed-width box so the sentence doesn't shift when it is ticked.
        agreeText.text = (agreed ? "<mspace=0.6em>[X]</mspace>" : "<mspace=0.6em>[ ]</mspace>") + "   I am " + Legal.MinAge +
                         " or older and agree to the Terms of Use and Privacy Policy";
    }

    public async void OnSignUp()
    {
        if (busy || !Ready()) return;
        if (!agreed)
        {
            Say("To make an account, tick the box: you must be " + Legal.MinAge +
                " or older and agree to the Terms and Privacy Policy.");
            return;
        }
        SetBusy(true);
        bool ok = await AuthManager.Instance.SignUp(usernameInput.text.Trim(), passwordInput.text);
        if (ok) await EnterGame();
        else SetBusy(false);
    }

    public async void OnLogIn()
    {
        if (busy || !Ready()) return;
        SetBusy(true);
        bool ok = await AuthManager.Instance.SignIn(usernameInput.text.Trim(), passwordInput.text);
        if (ok) await EnterGame();
        else SetBusy(false);
    }

    // One request at a time: a second tap while the first is in flight used to
    // fire a second sign-in. The card's buttons and fields grey out meanwhile.
    bool busy;

    void SetBusy(bool on)
    {
        busy = on;
        if (loginCard == null) return;
        foreach (var s in loginCard.GetComponentsInChildren<UnityEngine.UI.Selectable>(true))
            s.interactable = !on;
    }

    bool Ready()
    {
        if (AuthManager.Instance == null)
        {
            if (statusText != null) statusText.text = "Auth not ready.";
            return false;
        }
        if (usernameInput == null || passwordInput == null) return false;
        if (string.IsNullOrWhiteSpace(usernameInput.text) || string.IsNullOrEmpty(passwordInput.text))
        {
            Say("Enter a username and password.");
            return false;
        }
        return true;
    }

    async Task EnterGame()
    {
        // Pull this account's saved profile (progress + settings) from the cloud
        // before entering, so the menu shows the right data straight away.
        if (CloudSaveManager.Instance != null)
        {
            Say("Loading your data...");
            await CloudSaveManager.Instance.Pull();
        }

        // The account username is the character name. Applied after the pull so
        // it wins over whatever name the cloud copy happened to carry.
        string user = AuthManager.Instance != null ? AuthManager.Instance.Username : null;
        if (!string.IsNullOrWhiteSpace(user) && ProfileManager.Profile.playerName != user)
        {
            ProfileManager.Profile.playerName = user;
            ProfileManager.Save();
        }

        SceneManager.LoadScene(MenuScene);
    }
}
