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

    void Start()
    {
        BuildAutoBanner();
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

    public async void OnSignUp()
    {
        if (!Ready()) return;
        bool ok = await AuthManager.Instance.SignUp(usernameInput.text.Trim(), passwordInput.text);
        if (ok) await EnterGame();
    }

    public async void OnLogIn()
    {
        if (!Ready()) return;
        bool ok = await AuthManager.Instance.SignIn(usernameInput.text.Trim(), passwordInput.text);
        if (ok) await EnterGame();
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
