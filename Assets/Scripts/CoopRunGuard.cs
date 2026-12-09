using System.Collections;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Watches the connection during a co-op run. The rule (PRD v2): a partner
// leaving never ends the other player's run.
//   * friend leaves  -> the host keeps playing; the run now counts as solo
//   * host leaves    -> the friend's game switches to offline play on the
//                       spot, same position, speed and score
//   * you leave      -> your session closes and you go to the menu
//
// Lives on the NetworkManager object (DontDestroyOnLoad).
[DefaultExecutionOrder(-8000)]
public class CoopRunGuard : MonoBehaviour
{
    public const string MenuScene = "MainMenu";
    public const string GameSceneName = "GameScene";

    public static CoopRunGuard Instance { get; private set; }

    // True while this machine is in a run that is still connected.
    public static bool InNetworkedRun { get; private set; }

    // True while the partner's body is still in the run. NGO destroys it the
    // moment they disconnect, so this needs no bookkeeping of its own.
    public static bool Coop => InNetworkedRun && NetworkPlayerSetup.Remote != null;

    // Shown as a toast by the menu after a load.
    public static string LastAbortReason { get; private set; } = "";
    public static void ClearAbortReason() { LastAbortReason = ""; }

    bool leaving;

    // Our own body, sampled every frame. When the host drops, NGO destroys
    // the networked body before we can ask it anything.
    Vector3 snapPos, snapVel;
    float snapStartY;
    int snapScore;

    GameObject banner;
    TMP_Text headline, detail;
    Coroutine bannerHide;

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(this); return; }
        Instance = this;
    }

    void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
        Hook(true);
        Net.Hook();
        // Version check: NGO hashes ProtocolVersion into its handshake and drops
        // any client whose hash differs, so builds with a different
        // Application.version can't join each other and desync.
        var nm = NetworkManager.Singleton;
        if (nm != null) nm.NetworkConfig.ProtocolVersion = VersionId();
    }

    void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        Hook(false);
    }

    void Hook(bool on)
    {
        var nm = NetworkManager.Singleton;
        if (nm == null) return;
        if (on)
        {
            nm.OnClientDisconnectCallback += OnClientDisconnect;
            nm.OnTransportFailure += OnTransportFailure;
        }
        else
        {
            nm.OnClientDisconnectCallback -= OnClientDisconnect;
            nm.OnTransportFailure -= OnTransportFailure;
        }
    }

    // A join-code run starts inside the menu scene, so there is no GameScene
    // load to mark its beginning. GameFlow calls this instead.
    public static void BeginRun()
    {
        InNetworkedRun = true;
        if (Instance != null) Instance.leaving = false;
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        leaving = false;
        InNetworkedRun = scene.name == GameSceneName && Net.Listening;
    }

    void Update()
    {
        if (!InNetworkedRun) return;
        var nm = NetworkManager.Singleton;
        var mine = nm != null && nm.LocalClient != null ? nm.LocalClient.PlayerObject : null;
        if (mine == null) return;
        snapPos = mine.transform.position;
        var rb = mine.GetComponent<Rigidbody>();
        if (rb != null && !rb.isKinematic) snapVel = rb.linearVelocity;
        var rules = mine.GetComponent<DemoGameManager>();
        if (rules != null && rules.enabled) { snapStartY = rules.StartY; snapScore = rules.Score; }
    }

    // ------------------------------------------------------------- disconnects

    void OnClientDisconnect(ulong clientId)
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || leaving) return;
        bool itWasMe = clientId == nm.LocalClientId;

        if (!InNetworkedRun)
        {
            // In the lobby. If the host went away, our session is dead too.
            if (itWasMe && !nm.IsServer)
            {
                DropSession();
                // After DropSession: LeaveLobby's async "Left lobby." lands first only if it
                // finishes this frame; the version hint is the more useful message.
                if (SessionManager.Instance != null)
                    SessionManager.Instance.SetStatus("Lost the host. If this keeps happening, you and your friend may be on different game versions (" + Application.version + ").");
            }
            return;
        }

        if (nm.IsServer)
        {
            // Our own id also arrives here during a normal shutdown.
            if (!itWasMe) ShowBanner("PARTNER LEFT", "The run continues solo.");
            return;
        }

        GoOffline("HOST LEFT");
    }

    // FNV-1a of the version string. string.GetHashCode differs between Mono and
    // IL2CPP (desktop vs WebGL), so it can't be used here.
    static ushort VersionId()
    {
        uint h = 2166136261;
        foreach (char c in Application.version) h = (h ^ c) * 16777619;
        return (ushort)(h ^ (h >> 16));
    }

    void OnTransportFailure()
    {
        if (InNetworkedRun && !leaving) GoOffline("CONNECTION LOST");
    }

    // Leaving the session is what stops the network: Unity's session code
    // owns the NetworkManager and logs an error if it is shut down under it.
    // Only a network with no session (LAN) is shut down directly.
    internal static void DropSession()
    {
        bool hadSession = SessionManager.Instance != null && SessionManager.Instance.InLobby;
        if (hadSession) SessionManager.Instance.LeaveLobby();
        var nm = NetworkManager.Singleton;
        if (!hadSession && nm != null && nm.IsListening) nm.Shutdown();
        NetworkPlayerSetup.ClearPartner();
        MultiplayerConfig.Reset();
    }

    // The connection is gone but the run is not: carry on alone.
    void GoOffline(string title)
    {
        InNetworkedRun = false;
        DropSession();

        if (GameFlow.Instance == null)
        {
            // LAN run in GameScene has no offline body to switch to.
            LastAbortReason = title;
            SceneManager.LoadScene(MenuScene);
            return;
        }
        GameFlow.Instance.ContinueSolo(snapPos, snapVel, snapStartY, snapScore);
        ShowBanner(title, "The run continues solo.");
    }

    // LEAVE button and pause > exit. Only the player who pressed it leaves;
    // the partner's guard sees the disconnect and keeps their run going.
    public void LeaveRun()
    {
        if (leaving) return;
        leaving = true;
        InNetworkedRun = false;
        Time.timeScale = 1f;
        StartCoroutine(TearDownThenMenu());
    }

    IEnumerator TearDownThenMenu()
    {
        // Also releases the relay lobby, or the code stays alive and re-joinable.
        DropSession();
        var nm = NetworkManager.Singleton;
        float giveUp = Time.unscaledTime + 5f;
        while (nm != null && (nm.IsListening || nm.ShutdownInProgress) && Time.unscaledTime < giveUp) yield return null;
        SceneManager.LoadScene(MenuScene);
    }

    // ----------------------------------------------------------------- banner

    // A strip across the top that fades on its own. It never blocks input:
    // the player it talks to is still swinging.
    void ShowBanner(string title, string message)
    {
        if (banner == null) BuildBanner();
        headline.text = title;
        detail.text = message;
        banner.SetActive(true);
        if (bannerHide != null) StopCoroutine(bannerHide);
        bannerHide = StartCoroutine(HideBannerSoon());
    }

    IEnumerator HideBannerSoon()
    {
        yield return new WaitForSecondsRealtime(3.5f);
        banner.SetActive(false);
    }

    void BuildBanner()
    {
        var canvasGO = new GameObject("CoopBanner", typeof(RectTransform));
        canvasGO.transform.SetParent(transform, false);
        var canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 31000; // just under ConnectivityManager (32000)
        var scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);

        var strip = new GameObject("Strip", typeof(RectTransform));
        strip.transform.SetParent(canvasGO.transform, false);
        var rt = strip.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 1f); rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -110f);
        rt.sizeDelta = new Vector2(0f, 110f);
        var img = strip.AddComponent<Image>();
        img.color = new Color(0f, 0f, 0f, 0.72f);
        img.raycastTarget = false;

        headline = MakeText(strip.transform, 40f, new Vector2(0f, 20f), new Color(1f, 0.72f, 0.2f), FontStyles.Bold);
        detail = MakeText(strip.transform, 24f, new Vector2(0f, -26f), new Color(0.85f, 0.87f, 0.92f), FontStyles.Normal);
        banner = canvasGO;
    }

    static TMP_Text MakeText(Transform parent, float size, Vector2 pos, Color colour, FontStyles style)
    {
        var go = new GameObject("Text", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(1200f, 50f);
        var t = go.AddComponent<TextMeshProUGUI>();
        t.fontSize = size;
        t.fontStyle = style;
        t.alignment = TextAlignmentOptions.Center;
        t.color = colour;
        t.raycastTarget = false;
        if (TMP_Settings.defaultFontAsset != null) t.font = TMP_Settings.defaultFontAsset;
        return t;
    }
}
