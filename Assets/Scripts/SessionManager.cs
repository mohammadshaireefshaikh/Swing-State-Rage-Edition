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
    public string JoinCode => session != null ? session.Code : null;
    public int PlayerCount => session != null ? session.Players.Count : 0;
    public bool InLobby => session != null;

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    async Task EnsureSignedIn()
    {
        if (UnityServices.State != ServicesInitializationState.Initialized)
            await UnityServices.InitializeAsync();
        if (!AuthenticationService.Instance.IsSignedIn)
            await AuthenticationService.Instance.SignInAnonymouslyAsync();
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
                Name = ProfileManager.Profile.playerName + "'s lobby"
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

    public async void JoinByCode(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) { Status = "Enter a lobby code first."; return; }
        if (session != null) { Status = "Already in a lobby."; return; }
        try
        {
            Status = "Signing in...";
            await EnsureSignedIn();
            Status = "Joining " + code + "...";
            session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code.Trim().ToUpperInvariant());
            Status = "Joined! Waiting for host to start...";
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
        try { await session.LeaveAsync(); } catch { }
        session = null;
        gameStarted = false;
        Status = "Left lobby.";
    }

    void Update()
    {
        if (session == null || gameStarted) return;

        // Host launches the moment the lobby is full; NGO scene management
        // loads the level on the client automatically.
        if (session.IsHost && session.Players.Count >= LobbySize
            && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
        {
            gameStarted = true;
            Status = "Lobby full - starting!";
            NetworkManager.Singleton.SceneManager.LoadScene(GameSceneName, UnityEngine.SceneManagement.LoadSceneMode.Single);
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
