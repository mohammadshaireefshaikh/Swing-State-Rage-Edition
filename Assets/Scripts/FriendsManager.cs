using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Friends;
using Unity.Services.Friends.Models;
using Unity.Services.Friends.Notifications;
using UnityEngine;

// Friends list built on the Unity Friends service: send/accept/decline requests,
// remove friends, and read the live relationship lists.
//
// PREREQUISITE (one-time, Unity dashboard):
//   Project > Friends > enable the service.
// Without it every call below fails at runtime with an authorization error.
//
// Identity notes that matter:
//   * Friends are keyed by Unity PlayerId, the same key pair high scores use.
//   * Adding by name needs the Player Names service, and Unity appends a #1234
//     tag to every name it issues. So the shareable handle is "Name#1234", not
//     the bare login username — two people can pick the same username, and the
//     tag is what separates them. MyName exposes the full tagged handle.
//   * A one-way AddFriend is a REQUEST. Calling AddFriend back on someone who
//     already requested you is how you ACCEPT — there is no separate accept
//     call in this SDK.
//
// Self-bootstrapping (no scene wiring), and it waits for sign-in rather than
// assuming it, because the Login scene signs in asynchronously.
// What an invite carries: the lobby's join code, so ACCEPT joins by the same
// path as typing it. Preserve keeps the fields through WebGL code stripping.
[UnityEngine.Scripting.Preserve]
public class LobbyInvite
{
    [UnityEngine.Scripting.Preserve] public string code;
    [UnityEngine.Scripting.Preserve] public string from;
}

public class FriendsManager : MonoBehaviour
{
    // An invite waiting for ACCEPT / DECLINE. The menu shows the pop-up.
    public static LobbyInvite PendingInvite;

    public static FriendsManager Instance { get; private set; }

    // Raised whenever any list changes, so UI can re-draw without polling.
    public static event Action Changed;

    public bool Ready { get; private set; }
    public string Status { get; private set; } = "";
    // Full tagged handle to share with friends, e.g. "Mo#4821".
    public string MyName { get; private set; } = "";

    bool initialising;
    // Failed inits retried every frame hit 429 rate limits. Back off: 5s, 10s... 5 min.
    float nextTry, retryDelay = 5f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (Instance != null) return;
        var go = new GameObject("FriendsManager");
        Instance = go.AddComponent<FriendsManager>();
        DontDestroyOnLoad(go);
    }

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    void Update()
    {
        // Initialise as soon as an account is available, and re-initialise after
        // a logout/login swap so the lists belong to the right player.
        bool signedIn = AuthManager.Instance != null && AuthManager.Instance.IsSignedIn;
        if (signedIn && !Ready && !initialising && Time.unscaledTime >= nextTry) _ = Init();
        if (!signedIn && Ready) Teardown();
    }

    public IReadOnlyList<Relationship> Friends =>
        Ready ? FriendsService.Instance.Friends : Array.Empty<Relationship>();
    public IReadOnlyList<Relationship> Incoming =>
        Ready ? FriendsService.Instance.IncomingFriendRequests : Array.Empty<Relationship>();
    public IReadOnlyList<Relationship> Outgoing =>
        Ready ? FriendsService.Instance.OutgoingFriendRequests : Array.Empty<Relationship>();

    async Task Init()
    {
        initialising = true;
        try
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
                await UnityServices.InitializeAsync();

            await EnsurePlayerName();
            await FriendsService.Instance.InitializeAsync();

            FriendsService.Instance.RelationshipAdded += OnRelationshipAdded;
            FriendsService.Instance.RelationshipDeleted += OnRelationshipDeleted;
            FriendsService.Instance.MessageReceived += OnMessage;
            FriendsService.Instance.PresenceUpdated += OnPresence;
            // Invites only reach friends who are online right now, so say we are.
            await FriendsService.Instance.SetPresenceAvailabilityAsync(Availability.Online);

            Ready = true;
            retryDelay = 5f;
            Status = "";
            Changed?.Invoke();
        }
        catch (Exception e)
        {
            // Most likely cause by far: the Friends service is not enabled on
            // the dashboard. Say so rather than leaving a bare SDK message.
            Status = "Friends unavailable: " + Short(e.Message) +
                     " (is Friends enabled on the Unity dashboard?)";
            Debug.LogWarning("FriendsManager init failed (retry in " + retryDelay + "s): " + e.Message);
            nextTry = Time.unscaledTime + retryDelay;
            retryDelay = Mathf.Min(retryDelay * 2f, 300f);
        }
        finally { initialising = false; }
    }

    void Teardown()
    {
        try
        {
            FriendsService.Instance.RelationshipAdded -= OnRelationshipAdded;
            FriendsService.Instance.RelationshipDeleted -= OnRelationshipDeleted;
            FriendsService.Instance.MessageReceived -= OnMessage;
            FriendsService.Instance.PresenceUpdated -= OnPresence;
        }
        catch { /* service may already be gone */ }
        Ready = false;
        MyName = "";
        Changed?.Invoke();
    }

    // The Friends service can only resolve names for players that HAVE one, so
    // publish the login username as the player name on first run. Unity adds
    // the #tag itself.
    async Task EnsurePlayerName()
    {
        try
        {
            string current = await AuthenticationService.Instance.GetPlayerNameAsync(false);
            if (string.IsNullOrWhiteSpace(current))
            {
                string wanted = AuthManager.Instance != null ? AuthManager.Instance.Username : null;
                if (string.IsNullOrWhiteSpace(wanted)) wanted = ProfileManager.Profile.playerName;
                // Player names reject most punctuation that usernames allow.
                wanted = Sanitise(wanted);
                if (!string.IsNullOrWhiteSpace(wanted))
                    current = await AuthenticationService.Instance.UpdatePlayerNameAsync(wanted);
            }
            MyName = current ?? "";
        }
        catch (Exception e)
        {
            // Not fatal: the player can still be added by PlayerId, and their
            // own list still works. Only name-based adding is lost.
            Debug.LogWarning("Player name setup failed: " + e.Message);
        }
    }

    static string Sanitise(string s)
    {
        if (string.IsNullOrEmpty(s)) return s;
        var sb = new System.Text.StringBuilder(s.Length);
        foreach (char c in s)
            if (char.IsLetterOrDigit(c)) sb.Append(c);
        return sb.ToString();
    }

    void OnRelationshipAdded(IRelationshipAddedEvent e) { Changed?.Invoke(); }
    void OnRelationshipDeleted(IRelationshipDeletedEvent e) { Changed?.Invoke(); }

    void OnPresence(IPresenceUpdatedEvent e) { Changed?.Invoke(); }

    void OnMessage(IMessageReceivedEvent e)
    {
        // Only from actual friends, and never while already paired up.
        if (!IsFriend(e.UserId)) return;
        if (SessionManager.Instance != null && SessionManager.Instance.PlayerCount > 1) return;
        try
        {
            var invite = e.GetAs<LobbyInvite>();
            if (invite != null && !string.IsNullOrEmpty(invite.code)) PendingInvite = invite;
        }
        catch (Exception ex) { Debug.LogWarning("Bad friend message: " + ex.Message); }
    }

    public static bool IsOnline(Relationship r)
    {
        return r != null && r.Member != null && r.Member.Presence != null
               && r.Member.Presence.Availability == Availability.Online;
    }

    // INVITE on a friend's row: open a lobby if we have none, then send them
    // its code. They land in the lobby without typing anything.
    public async Task<bool> Invite(string memberId)
    {
        if (!Guard()) return false;
        var sm = SessionManager.Instance;
        if (sm == null) return false;
        try
        {
            if (!sm.InLobby) sm.CreateLobby();
            for (float t = 0f; t < 15f && string.IsNullOrEmpty(sm.JoinCode); t += Time.unscaledDeltaTime)
                await Awaitable.NextFrameAsync();
            if (string.IsNullOrEmpty(sm.JoinCode)) { Status = "Could not open a lobby: " + sm.Status; return false; }

            await FriendsService.Instance.MessageAsync(memberId,
                new LobbyInvite { code = sm.JoinCode, from = ProfileManager.Profile.playerName });
            Status = "Invite sent. Waiting for them to accept...";
            return true;
        }
        catch (Exception e) { Status = "Invite failed: " + Short(e.Message); }
        return false;
    }

    // ------------------------------------------------------------------ actions

    // Send a friend request by tagged handle ("Mo#4821").
    public async Task<bool> SendRequestByName(string taggedName)
    {
        if (!Guard()) return false;
        if (string.IsNullOrWhiteSpace(taggedName)) { Status = "Enter a friend's name first."; return false; }

        taggedName = taggedName.Trim();
        if (!taggedName.Contains("#"))
        {
            Status = "Names need their tag too, like Mo#4821.";
            return false;
        }
        if (string.Equals(taggedName, MyName, StringComparison.OrdinalIgnoreCase))
        {
            Status = "That's you.";
            return false;
        }

        try
        {
            await FriendsService.Instance.AddFriendByNameAsync(taggedName);
            Status = "Request sent to " + taggedName + ".";
            Changed?.Invoke();
            return true;
        }
        catch (Exception e) { Status = "Could not add " + taggedName + ": " + Short(e.Message); }
        return false;
    }

    // Send a request straight to a PlayerId. Used by the lobby's ADD FRIEND
    // button, where we already know exactly who we matched with and asking the
    // player to retype a Name#tag would be absurd.
    public async Task<bool> SendRequestById(string playerId)
    {
        if (!Guard()) return false;
        if (string.IsNullOrEmpty(playerId)) { Status = "No player to add."; return false; }
        if (AuthManager.Instance != null && playerId == AuthManager.Instance.PlayerId)
        {
            Status = "That's you.";
            return false;
        }

        try
        {
            await FriendsService.Instance.AddFriendAsync(playerId);
            Status = "Friend request sent.";
            Changed?.Invoke();
            return true;
        }
        catch (Exception e) { Status = "Could not send request: " + Short(e.Message); }
        return false;
    }

    public bool IsFriend(string playerId) => InList(Friends, playerId);
    public bool HasOutgoingRequest(string playerId) => InList(Outgoing, playerId);
    public bool HasIncomingRequest(string playerId) => InList(Incoming, playerId);

    static bool InList(IReadOnlyList<Relationship> list, string playerId)
    {
        if (string.IsNullOrEmpty(playerId) || list == null) return false;
        for (int i = 0; i < list.Count; i++)
            if (list[i] != null && list[i].Member != null && list[i].Member.Id == playerId) return true;
        return false;
    }

    // Accepting is just adding them back — see the class comment.
    public async Task<bool> Accept(string memberId)
    {
        if (!Guard()) return false;
        try
        {
            await FriendsService.Instance.AddFriendAsync(memberId);
            Status = "Friend added.";
            Changed?.Invoke();
            return true;
        }
        catch (Exception e) { Status = "Accept failed: " + Short(e.Message); }
        return false;
    }

    public async Task<bool> Decline(string memberId)
    {
        if (!Guard()) return false;
        try
        {
            await FriendsService.Instance.DeleteIncomingFriendRequestAsync(memberId);
            Status = "Request declined.";
            Changed?.Invoke();
            return true;
        }
        catch (Exception e) { Status = "Decline failed: " + Short(e.Message); }
        return false;
    }

    public async Task<bool> CancelOutgoing(string memberId)
    {
        if (!Guard()) return false;
        try
        {
            await FriendsService.Instance.DeleteOutgoingFriendRequestAsync(memberId);
            Status = "Request cancelled.";
            Changed?.Invoke();
            return true;
        }
        catch (Exception e) { Status = "Cancel failed: " + Short(e.Message); }
        return false;
    }

    public async Task<bool> RemoveFriend(string memberId)
    {
        if (!Guard()) return false;
        try
        {
            await FriendsService.Instance.DeleteFriendAsync(memberId);
            Status = "Friend removed.";
            Changed?.Invoke();
            return true;
        }
        catch (Exception e) { Status = "Remove failed: " + Short(e.Message); }
        return false;
    }

    public async Task Refresh()
    {
        if (!Guard()) return;
        try { await FriendsService.Instance.ForceRelationshipsRefreshAsync(); Changed?.Invoke(); }
        catch (Exception e) { Status = "Refresh failed: " + Short(e.Message); }
    }

    bool Guard()
    {
        if (Ready) return true;
        if (string.IsNullOrEmpty(Status)) Status = "Friends service not ready yet.";
        return false;
    }

    // Display name for a relationship, falling back to the id when the profile
    // has no name (a player who never set one).
    public static string DisplayName(Relationship r)
    {
        if (r == null || r.Member == null) return "unknown";
        string n = r.Member.Profile != null ? r.Member.Profile.Name : null;
        return string.IsNullOrWhiteSpace(n) ? ShortId(r.Member.Id) : n;
    }

    public static string ShortId(string id)
    {
        if (string.IsNullOrEmpty(id)) return "?";
        return id.Length <= 8 ? id : id.Substring(0, 8);
    }

    static string Short(string msg)
    {
        if (string.IsNullOrEmpty(msg)) return "unknown error";
        int nl = msg.IndexOf('\n');
        if (nl > 0) msg = msg.Substring(0, nl);
        return msg.Length > 90 ? msg.Substring(0, 90) + "..." : msg;
    }
}
