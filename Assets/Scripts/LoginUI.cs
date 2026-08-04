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

    void Update()
    {
        if (AuthManager.Instance != null && statusText != null)
            statusText.text = AuthManager.Instance.Status;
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
            statusText.text = "Enter a username and password.";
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
            statusText.text = "Loading your data...";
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
