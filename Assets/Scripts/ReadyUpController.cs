using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

// Ready-up gate for co-op. Replaces the old "launch the instant the lobby is
// full" behaviour in SessionManager, which gave nobody a chance to get ready.
//
// Rules:
//   * both players ready        -> 5 second countdown, then start
//   * exactly one player ready  -> 30 second countdown, then start ANYWAY
//   * nobody ready              -> no countdown
// If the second player readies up during the 30s grace window the countdown
// collapses to 5s (never extends). If the only ready player un-readies, the
// countdown cancels.
//
// Implemented with NGO named messages rather than NetworkVariables because this
// runs in MainMenu, where no NetworkObjects are spawned at all (PlayerPrefab is
// deliberately null — see PlayerSpawner). Named messages need no spawned object
// and no prefab registration.
//
// The server is the only authority on the countdown; clients render what they
// are told, so the two screens cannot disagree about when the game starts.
[DefaultExecutionOrder(-8500)]
public class ReadyUpController : MonoBehaviour
{
    public const string GameSceneName = "GameScene";

    const string ReadyMsg = "SS_Ready";   // client -> server
    const string StateMsg = "SS_Lobby";   // server -> clients
    const string StartMsg = "SS_Start";   // server -> clients: begin the run in the menu scene

    // Tunables kept as consts because both sides must agree; the server is the
    // only one that counts, but the client uses these for its own display text.
    public const float BothReadySeconds = 5f;
    public const float GraceSeconds = 30f;

    public static ReadyUpController Instance { get; private set; }

    // ---- state the lobby UI reads (valid on host and client alike) ----
    public static bool LocalReady { get; private set; }
    public static bool PartnerReady { get; private set; }
    public static bool PartnerPresent { get; private set; }
    public static bool CountdownActive { get; private set; }
    public static float CountdownRemaining { get; private set; }
    // True when the countdown is the 30s grace timer rather than the 5s start.
    public static bool CountdownIsGrace { get; private set; }

    // RETRY on the game over screen: ready up by itself once back in the lobby.
    public static bool ReadyOnReturn;

    // Host, when the pair comes back from a run: open the ready gate again.
    public void ResetForLobby()
    {
        launched = false;
        serverReady.Clear();
        LocalReady = PartnerReady = false;
        CancelCountdown();
    }

    readonly Dictionary<ulong, bool> serverReady = new Dictionary<ulong, bool>();
    bool registered;
    bool launched;
    float broadcastTimer;

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(this); return; }
        Instance = this;
    }

    void OnEnable()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null) return;
        nm.OnServerStarted += OnNetStarted;
        nm.OnClientStarted += OnNetStarted;
        nm.OnServerStopped += OnNetStopped;
        nm.OnClientStopped += OnNetStopped;
        nm.OnClientConnectedCallback += OnClientConnected;
        nm.OnClientDisconnectCallback += OnClientDisconnected;
    }

    void OnDisable()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null) return;
        nm.OnServerStarted -= OnNetStarted;
        nm.OnClientStarted -= OnNetStarted;
        nm.OnServerStopped -= OnNetStopped;
        nm.OnClientStopped -= OnNetStopped;
        nm.OnClientConnectedCallback -= OnClientConnected;
        nm.OnClientDisconnectCallback -= OnClientDisconnected;
    }

    void OnNetStarted() { Register(); }

    void OnNetStopped(bool _) { ResetAll(); }

    void OnClientConnected(ulong id)
    {
        Register();
        var nm = NetworkManager.Singleton;
        if (nm != null && nm.IsServer && !serverReady.ContainsKey(id)) serverReady[id] = false;
    }

    void OnClientDisconnected(ulong id)
    {
        var nm = NetworkManager.Singleton;
        if (nm != null && nm.IsServer) serverReady.Remove(id);

        // A partner who leaves the lobby cancels any countdown — starting a
        // "co-op" run alone is never what the remaining player wanted.
        if (nm == null || !nm.IsListening || nm.ConnectedClientsIds.Count < 2)
            CancelCountdown();
    }

    void ResetAll()
    {
        serverReady.Clear();
        LocalReady = PartnerReady = PartnerPresent = false;
        CountdownActive = CountdownIsGrace = false;
        CountdownRemaining = 0f;
        launched = false;
    }

    void CancelCountdown()
    {
        CountdownActive = false;
        CountdownIsGrace = false;
        CountdownRemaining = 0f;
    }

    // -------------------------------------------------------- message plumbing
    // Two-player session, so Net.Send's "the other machine" is all we need.

    static double B(bool b) => b ? 1 : 0;

    static ulong Partner()
    {
        var nm = NetworkManager.Singleton;
        foreach (ulong id in nm.ConnectedClientsIds) if (id != nm.LocalClientId) return id;
        return nm.LocalClientId;
    }

    void Register()
    {
        if (registered) return;
        registered = true;
        Net.On(ReadyMsg, v => { if (Net.IsServer && v.Length > 0) serverReady[Partner()] = v[0] > 0.5; });
        Net.On(StartMsg, _ => { if (GameFlow.Instance != null) GameFlow.Instance.StartCoopRun(); });
        Net.On(StateMsg, v =>
        {
            if (Net.IsServer || v.Length < 6) return;
            // The server is authoritative on everyone's readiness, including
            // ours: this corrects a dropped or reordered ready message.
            LocalReady = v[0] > 0.5; PartnerReady = v[1] > 0.5; PartnerPresent = v[2] > 0.5;
            CountdownActive = v[3] > 0.5; CountdownIsGrace = v[4] > 0.5; CountdownRemaining = (float)v[5];
        });
    }

    // Called by the lobby UI's READY toggle.
    public void SetLocalReady(bool ready)
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsListening) return;

        LocalReady = ready;

        if (nm.IsServer)
        {
            serverReady[nm.LocalClientId] = ready;
            return; // the server applies it directly; no message needed
        }

        Net.Send(ReadyMsg, B(ready));
    }

    // ------------------------------------------------------------ server logic

    void Update()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsListening) return;

        Register();

        if (!nm.IsServer)
        {
            // Clients tick their copy down between broadcasts so the number
            // moves smoothly instead of stepping once per network update.
            if (CountdownActive) CountdownRemaining = Mathf.Max(0f, CountdownRemaining - Time.unscaledDeltaTime);
            return;
        }

        if (launched) return;

        // Only gate the menu; once GameScene is loading this has no business
        // running a countdown.
        if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == GameSceneName) return;

        int connected = nm.ConnectedClientsIds.Count;
        PartnerPresent = connected >= SessionManager.LobbySize;

        // Keep the dictionary in step with who is actually here.
        foreach (ulong id in nm.ConnectedClientsIds)
            if (!serverReady.ContainsKey(id)) serverReady[id] = false;

        int readyCount = 0;
        foreach (ulong id in nm.ConnectedClientsIds)
            if (serverReady.TryGetValue(id, out bool r) && r) readyCount++;

        LocalReady = serverReady.TryGetValue(nm.LocalClientId, out bool hostReady) && hostReady;
        PartnerReady = readyCount - (LocalReady ? 1 : 0) > 0;

        if (!PartnerPresent)
        {
            CancelCountdown();
        }
        else if (readyCount >= connected)
        {
            // Everyone ready: 5s. Collapse a running grace timer down to 5s but
            // never push an already-shorter countdown back up.
            if (!CountdownActive || CountdownIsGrace)
            {
                CountdownRemaining = CountdownActive
                    ? Mathf.Min(CountdownRemaining, BothReadySeconds)
                    : BothReadySeconds;
                CountdownActive = true;
                CountdownIsGrace = false;
            }
        }
        else if (readyCount > 0)
        {
            // Somebody is ready but not everybody: 30s grace, then start anyway.
            if (!CountdownActive)
            {
                CountdownRemaining = GraceSeconds;
                CountdownActive = true;
                CountdownIsGrace = true;
            }
        }
        else
        {
            CancelCountdown();
        }

        if (CountdownActive)
        {
            CountdownRemaining -= Time.unscaledDeltaTime;
            if (CountdownRemaining <= 0f)
            {
                CountdownRemaining = 0f;
                CountdownActive = false;
                Launch();
            }
        }

        // Broadcast ~10x a second; the countdown display does not need more.
        broadcastTimer -= Time.unscaledDeltaTime;
        if (broadcastTimer <= 0f)
        {
            broadcastTimer = 0.1f;
            Broadcast();
        }
    }

    void Broadcast()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsServer) return;
        bool mine = serverReady.TryGetValue(nm.LocalClientId, out bool a) && a;
        bool theirs = serverReady.TryGetValue(Partner(), out bool b) && b;
        LocalReady = mine; PartnerReady = theirs; // host renders its own view directly
        // Sent from the partner's point of view.
        Net.Send(StateMsg, B(theirs), B(mine), B(PartnerPresent), B(CountdownActive), B(CountdownIsGrace), CountdownRemaining);
    }

    void Launch()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsServer || launched) return;
        launched = true;

        // The run happens right here in the menu scene: spawn both bodies on
        // the stages and tell every machine to start its intro. No scene load.
        if (GameFlow.Instance != null)
        {
            Debug.Log("ReadyUpController: countdown finished - starting the run in the menu scene");
            var spawner = GetComponent<PlayerSpawner>();
            if (spawner == null) spawner = FindFirstObjectByType<PlayerSpawner>();
            spawner.SpawnAll();
            Net.Send(StartMsg);
            GameFlow.Instance.StartCoopRun();
            return;
        }

        Debug.Log("ReadyUpController: countdown finished - loading " + GameSceneName);
        nm.SceneManager.LoadScene(GameSceneName, UnityEngine.SceneManagement.LoadSceneMode.Single);
    }
}
