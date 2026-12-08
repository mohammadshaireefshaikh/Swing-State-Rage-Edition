using System;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Core;
using UnityEngine;

// Account system built on Unity Authentication (managed, secure — Unity
// stores password hashes, we never see raw passwords).
//
// Sign-up/sign-in use a username + password. Unity's password rules:
//   8-30 chars, at least 1 uppercase, 1 lowercase, 1 number, 1 symbol.
// Username rules: 3-20 chars, letters/digits and . - @ _ (case-insensitive).
//
// PREREQUISITE (one-time, on the Unity dashboard):
//   Project > Authentication > Sign-in methods > enable "Username and Password".
//
// This is a singleton that survives scene loads so the signed-in session
// persists from the login screen into the game.
public class AuthManager : MonoBehaviour
{
    public static AuthManager Instance { get; private set; }

    // AuthenticationService.Instance THROWS (never returns null) until Unity
    // Services are initialised, e.g. before login or after a script reload
    // during play. Every per-frame caller goes through here, so guard once.
    static bool Ready => UnityServices.State == ServicesInitializationState.Initialized;

    public bool IsSignedIn => Ready && AuthenticationService.Instance.IsSignedIn;
    public string PlayerId => IsSignedIn ? AuthenticationService.Instance.PlayerId : null;
    public string Status { get; private set; } = "";
    // The account name the player signed in with — also used as the in-game
    // character name.
    public string Username { get; private set; } = "";

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    // Same rule as the silent re-login: don't hit the service with no internet,
    // or the player gets a raw transport error instead of a clear message.
    bool Online()
    {
        if (ConnectivityManager.IsOnline) return true;
        Status = "No internet connection. Connect and try again.";
        return false;
    }

    async Task EnsureInit()
    {
        if (UnityServices.State != ServicesInitializationState.Initialized)
            await UnityServices.InitializeAsync();
    }

    // Create a new account, then the player is signed in automatically.
    public async Task<bool> SignUp(string username, string password)
    {
        if (!Online()) return false;
        try
        {
            Status = "Creating account...";
            await EnsureInit();
            await AuthenticationService.Instance.SignUpWithUsernamePasswordAsync(username, password);
            Username = username;
            SessionCache.Save(username, PlayerId);
            Status = "Account created. Signed in.";
            return true;
        }
        catch (AuthenticationException e) { Status = Clean(e.Message); }
        catch (RequestFailedException e) { Status = Clean(e.Message); }
        catch (Exception e) { Status = Clean(e.Message); }
        return false;
    }

    // Log in to an existing account.
    public async Task<bool> SignIn(string username, string password)
    {
        if (!Online()) return false;
        try
        {
            Status = "Signing in...";
            await EnsureInit();
            await AuthenticationService.Instance.SignInWithUsernamePasswordAsync(username, password);
            Username = username;
            SessionCache.Save(username, PlayerId);
            Status = "Signed in.";
            return true;
        }
        catch (AuthenticationException e) { Status = Clean(e.Message); }
        catch (RequestFailedException e) { Status = Clean(e.Message); }
        catch (Exception e) { Status = Clean(e.Message); }
        return false;
    }

    // ------------------------------------------------------- silent re-login

    // True when the Authentication package still holds an encrypted session
    // token for this machine (its own storage, ~30-day lifetime).
    public bool HasCachedToken => Ready && AuthenticationService.Instance.SessionTokenExists;

    // Sign in without a password using the cached session token, but only if
    // OUR record (SessionCache) is younger than SessionCache.MaxDays. Returns
    // false when the player must type credentials again.
    //
    // Uses SignInAnonymouslyAsync because that is the package's session-token
    // resume path: when a token exists it calls SignInWithSessionTokenAsync and
    // returns the SAME account, whatever provider originally created it.
    // CreateAccount = false is the safety catch — without it a missing or
    // rejected token would silently mint a brand-new anonymous account and the
    // player would appear to have lost all their progress.
    public async Task<bool> TryRestoreSession()
    {
        try
        {
            await EnsureInit();

            if (IsSignedIn)
            {
                if (string.IsNullOrEmpty(Username)) Username = SessionCache.Username;
                return true;
            }

            if (!SessionCache.Exists) return false;

            if (!SessionCache.IsValid)
            {
                Status = "Session expired. Please log in.";
                ForgetSession();
                return false;
            }

            if (!HasCachedToken)
            {
                // Our record survived but Unity's token did not (new machine,
                // cleared prefs, or a 30-day token expiry).
                Status = "Please log in.";
                SessionCache.Clear();
                return false;
            }

            Status = "Signing you back in...";
            await AuthenticationService.Instance.SignInAnonymouslyAsync(
                new SignInOptions { CreateAccount = false });

            // Belt and braces: if we somehow landed on a different account than
            // the one we cached, refuse it rather than load the wrong profile.
            string expected = SessionCache.PlayerId;
            if (!string.IsNullOrEmpty(expected) && PlayerId != expected)
            {
                Status = "Session mismatch. Please log in.";
                ForgetSession();
                return false;
            }

            Username = SessionCache.Username;
            SessionCache.Save(Username, PlayerId); // re-stamp: active players never expire
            Status = "Welcome back, " + Username + ".";
            return true;
        }
        catch (AuthenticationException e) { Status = Clean(e.Message); }
        catch (RequestFailedException e) { Status = Clean(e.Message); }
        catch (Exception e) { Status = Clean(e.Message); }

        // Any failure here means the cached credential is no good — drop it so
        // the next launch goes straight to the login card instead of retrying.
        ForgetSession();
        return false;
    }

    // Sign out but keep the machine remembered (not currently used by the UI —
    // the settings LOGOUT button calls Logout()).
    public void SignOut()
    {
        if (IsSignedIn) AuthenticationService.Instance.SignOut();
        Status = "Signed out.";
    }

    // Explicit logout from the settings screen: forget everything so the next
    // launch shows the login card.
    public void Logout()
    {
        ForgetSession();
        Username = "";
        Status = "Logged out.";
    }

    void ForgetSession()
    {
        try
        {
            if (Ready)
            {
                // clearCredentials: true also wipes the package's session token.
                if (IsSignedIn) AuthenticationService.Instance.SignOut(true);
                else AuthenticationService.Instance.ClearSessionToken();
            }
        }
        catch (Exception e) { Debug.LogWarning("Sign-out cleanup: " + e.Message); }
        SessionCache.Clear();
    }

    static string Clean(string msg)
    {
        if (string.IsNullOrEmpty(msg)) return "Something went wrong.";
        int nl = msg.IndexOf('\n');
        if (nl > 0) msg = msg.Substring(0, nl);
        return msg.Length > 120 ? msg.Substring(0, 120) : msg;
    }
}
