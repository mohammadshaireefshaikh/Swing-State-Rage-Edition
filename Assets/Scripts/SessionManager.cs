using System;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

// Online lobby via Unity Multiplayer Services (Relay under the hood).
// Host creates a session and receives a share code; a friend joins with the
// code. When the lobby is full (2 players) the host starts the game and NGO
// scene sync brings the client along.
public class SessionManager : MonoBehaviour
{
    public const int LobbySize = 2;
    public const string GameSceneName = "GameScene";

    public static SessionManager Instance { get; private set; }

    ISession session;
    bool gameStarted;

    public string Status { get; private set; } = "";
    public void SetStatus(string s) => Status = s;
    public string JoinCode => session != null ? session.Code : null;
    public int PlayerCount => session != null ? session.Players.Count : 0;
    public bool InLobby => session != null;
    // True when this lobby came from RANDOM MATCH (a stranger) rather than a
    // code or invite. Restored from before commit 1959d2f.
    public bool IsQuickMatch { get; private set; }

    // Unity PlayerId of the other person in the lobby, or "" while alone.
    // Read from the session rather than the player object because no player
    // objects exist yet in the menu.
    public string PartnerPlayerId
    {
        get
        {
            if (session == null) return "";
            string me = AuthManager.Instance != null ? AuthManager.Instance.PlayerId : null;
            var players = session.Players;
            for (int i = 0; i < players.Count; i++)
            {
                string id = players[i] != null ? players[i].Id : null;
                if (!string.IsNullOrEmpty(id) && id != me) return id;
            }
            return "";
        }
    }

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    // Accounts are mandatory, so by this point the player is already signed in
    // via AuthManager. This used to fall back to SignInAnonymouslyAsync(), which
    // would mint a throwaway anonymous account whose PlayerId matches no cloud
    // save and no friends list — the lobby would work while all the player's
    // data silently belonged to somebody else.
    async Task EnsureSignedIn()
    {
        if (UnityServices.State != ServicesInitializationState.Initialized)
            await UnityServices.InitializeAsync();

        if (!AuthenticationService.Instance.IsSignedIn)
            throw new InvalidOperationException(
                "Not signed in. Return to the login screen before hosting or joining.");
    }

    public async void CreateLobby()
    {
        if (session != null) { Status = "Already in a lobby. Code: " + session.Code; return; }
        try
        {
            Status = "Signing in...";
            await EnsureSignedIn();
            Status = "Creating lobby...";
            var options = new SessionOptions
            {
                MaxPlayers = LobbySize,
                Name = ProfileManager.Profile.playerName + "'s lobby",
                // Private: joinable by code only and never listed, so the
                // lobby is reachable only by whoever you give the code to.
                IsPrivate = true
            }.WithRelayNetwork();
            session = await MultiplayerService.Instance.CreateSessionAsync(options);
            Status = "Lobby created. Share the code with your friend!";
            ProfileManager.AddAchievement("Party Starter - created a lobby");
        }
        catch (Exception e)
        {
            Status = "Create failed: " + Shorten(e.Message);
            Debug.LogError("CreateLobby: " + e);
        }
    }

    // Random matchmaking: drop into any public lobby with a free slot, and
    // open one if none exists (the searcher then hosts and waits). No extra
    // service to configure, unlike queue matchmaking.
    public async void QuickMatch()
    {
        if (session != null) { Status = "Already in a lobby."; return; }
        try
        {
            Status = "Signing in...";
            await EnsureSignedIn();
            Status = "Searching for a player...";
            var quick = new QuickJoinOptions { CreateSession = true };
            // Public, so the next searcher can find us if we end up hosting.
            var create = new SessionOptions
            {
                MaxPlayers = LobbySize,
                Name = ProfileManager.Profile.playerName + "'s match",
                IsPrivate = false
            }.WithRelayNetwork();
            session = await MultiplayerService.Instance.MatchmakeSessionAsync(quick, create);
            IsQuickMatch = true;
            Status = session.Players.Count >= LobbySize
                ? "Match found - hit READY when you are."
                : "Waiting for a player to join...";
            ProfileManager.AddAchievement("Wild Swinger - played a random match");
        }
        catch (Exception e)
        {
            Status = "Matchmaking failed: " + Shorten(e.Message);
            Debug.LogError("QuickMatch: " + e);
        }
    }

    public async void JoinByCode(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) { Status = "Enter a lobby code first."; return; }
        if (session != null)
        {
            if (session.Players.Count > 1) { Status = "Already in a lobby."; return; }
            // Alone in our own lobby (e.g. accepting an invite): close it first.
            await Leave();
        }
        try
        {
            Status = "Signing in...";
            await EnsureSignedIn();
            Status = "Joining " + code + "...";
            session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code.Trim().ToUpperInvariant());
            Status = "Joined! Hit READY when you are.";
            ProfileManager.AddAchievement("Social Swinger - joined a friend's lobby");
        }
        catch (Exception e)
        {
            Status = "Join failed: " + Shorten(e.Message);
            Debug.LogError("JoinByCode: " + e);
        }
    }

    public async void LeaveLobby()
    {
        if (session == null) return;
        string before = Status;
        await Leave();
        if (Status == before) Status = "Left lobby."; // keep a reason set meanwhile
    }

    // The one way out of a session. Leaving it is what stops the network:
    // Unity's session code owns the NetworkManager and logs an error if it is
    // shut down underneath it. If the leave itself fails, the network is
    // stopped here so nothing is left believing it is still online.
    async Task Leave()
    {
        var s = session;
        session = null;
        gameStarted = false;
        IsQuickMatch = false;
        if (s != null)
        {
            try { await s.LeaveAsync(); }
            catch (Exception e) { Debug.LogWarning("Leaving the lobby failed: " + e.Message); }
        }
        var nm = NetworkManager.Singleton;
        if (nm != null && nm.IsListening) nm.Shutdown();
    }

    void Update()
    {
        if (session == null || gameStarted) return;

        // Starting the run is ReadyUpController's job now. This used to load
        // GameScene the instant the lobby filled, which meant neither player
        // ever got the chance to say they were ready.
        if (session.IsHost && session.Players.Count >= LobbySize
            && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
        {
            gameStarted = true; // latch so this status is only written once
            Status = "Lobby full - hit READY when you are.";
        }
    }

    static string Shorten(string msg)
    {
        if (string.IsNullOrEmpty(msg)) return "unknown error";
        int nl = msg.IndexOf('\n');
        if (nl > 0) msg = msg.Substring(0, nl);
        return msg.Length > 90 ? msg.Substring(0, 90) + "..." : msg;
    }
}
