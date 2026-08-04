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

    public bool IsSignedIn => AuthenticationService.Instance != null
                              && AuthenticationService.Instance.IsSignedIn;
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

    async Task EnsureInit()
    {
        if (UnityServices.State != ServicesInitializationState.Initialized)
            await UnityServices.InitializeAsync();
    }

    // Create a new account, then the player is signed in automatically.
    public async Task<bool> SignUp(string username, string password)
    {
        try
        {
            Status = "Creating account...";
            await EnsureInit();
            await AuthenticationService.Instance.SignUpWithUsernamePasswordAsync(username, password);
            Username = username;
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
        try
        {
            Status = "Signing in...";
            await EnsureInit();
            await AuthenticationService.Instance.SignInWithUsernamePasswordAsync(username, password);
            Username = username;
            Status = "Signed in.";
            return true;
        }
        catch (AuthenticationException e) { Status = Clean(e.Message); }
        catch (RequestFailedException e) { Status = Clean(e.Message); }
        catch (Exception e) { Status = Clean(e.Message); }
        return false;
    }

    public void SignOut()
    {
        if (IsSignedIn) AuthenticationService.Instance.SignOut();
        Status = "Signed out.";
    }

    static string Clean(string msg)
    {
        if (string.IsNullOrEmpty(msg)) return "Something went wrong.";
        int nl = msg.IndexOf('\n');
        if (nl > 0) msg = msg.Substring(0, nl);
        return msg.Length > 120 ? msg.Substring(0, 120) : msg;
    }
}
