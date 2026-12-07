using System;
using System.Collections;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Owns the lifetime of a co-op run and guarantees BOTH players leave together.
//
// The rule: a two-player run is only valid with two players in it. The moment
// either side goes away — clean leave, crash, alt-F4, relay timeout, pulled
// ethernet cable — the remaining player's run ends, their score is banked
// against that partner, and they are returned to the menu. Nobody is left
// swinging alone on a tether attached to a ghost.
//
// Lives on the NetworkManager object (DontDestroyOnLoad), so it is present from
// the menu through the run and survives the scene transition between them.
[DefaultExecutionOrder(-8000)]
public class CoopRunGuard : MonoBehaviour
{
    public const string MenuScene = "MainMenu";
    public const string GameSceneName = "GameScene";

    public static CoopRunGuard Instance { get; private set; }

    // True while a networked run is actually in progress (GameScene + listening).
    public static bool InNetworkedRun { get; private set; }

    // Set when a run ends abnormally, so the menu can explain itself after load.
    public static string LastAbortReason { get; private set; } = "";

    // Live score of the LOCAL player, tracked off DemoGameManager's event so
    // this class needs no reference to the player object.
    int localScore;
    bool aborting;

    GameObject overlay;
    TMP_Text headline;
    TMP_Text detail;

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(this); return; }
        Instance = this;
    }

    void OnEnable()
    {
        DemoGameManager.ScoreChanged += OnScoreChanged;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Hook(true);
    }

    void OnDisable()
    {
        DemoGameManager.ScoreChanged -= OnScoreChanged;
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

    void OnScoreChanged(int s) { localScore = s; }

    // A join-code run now starts inside the menu scene, so there is no
    // GameScene load to mark its beginning. GameFlow calls this instead.
    public static void BeginRun()
    {
        InNetworkedRun = true;
        if (Instance != null) { Instance.localScore = 0; Instance.aborting = false; }
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        var nm = NetworkManager.Singleton;
        bool networked = nm != null && nm.IsListening;

        if (scene.name == GameSceneName && networked)
        {
            InNetworkedRun = true;
            localScore = 0;
            aborting = false;
        }
        else if (scene.name != GameSceneName)
        {
            InNetworkedRun = false;
        }
    }

    // ------------------------------------------------------------- disconnects

    void OnClientDisconnect(ulong clientId)
    {
        var nm = NetworkManager.Singleton;
        if (nm == null) return;

        bool itWasMe = clientId == nm.LocalClientId;

        // In the menu a departure is not a failure — the lobby just empties.
        if (!InNetworkedRun)
        {
            if (!itWasMe) Debug.Log("CoopRunGuard: client " + clientId + " left the lobby.");
            return;
        }

        // As the server we also get this callback for our OWN id during a normal
        // shutdown, which would otherwise re-enter Abort while already aborting.
        if (nm.IsServer && itWasMe) return;

        Abort(itWasMe
            ? "CONNECTION LOST"
            : "PARTNER LEFT",
            itWasMe
                ? "You were disconnected from the host."
                : "Your partner disconnected, so the run ended.");
    }

    void OnTransportFailure()
    {
        if (!InNetworkedRun) return;
        Abort("CONNECTION LOST", "The network connection failed.");
    }

    // Called by the pause menu's MENU button so a deliberate exit tears the
    // session down instead of leaving a half-dead NetworkManager behind. The
    // partner's own guard sees the disconnect and follows.
    public void LeaveRun()
    {
        if (aborting) { return; }
        if (!InNetworkedRun) { LoadMenu(); return; }
        Abort("LEAVING", "Ending the run for both players...");
    }

    void Abort(string title, string message)
    {
        if (aborting) return;
        aborting = true;
        InNetworkedRun = false;
        LastAbortReason = title + " - " + message;

        BankPairScore();
        FreezeLocalPlayer();
        ShowOverlay(title, message);
        StartCoroutine(TearDownThenMenu());
    }

    // Bank the run against this specific partner before the connection details
    // are gone. Uses the cached partner identity because the remote player
    // object may already have been destroyed by the time we get here.
    void BankPairScore()
    {
        string partnerId = NetworkPlayerSetup.PartnerAuthId;
        if (string.IsNullOrEmpty(partnerId) || localScore <= 0) return;

        bool newHigh = ProfileManager.RecordPairScore(
            partnerId, NetworkPlayerSetup.PartnerName, localScore);
        Debug.Log("CoopRunGuard: banked " + localScore + " vs " +
                  NetworkPlayerSetup.PartnerName + (newHigh ? " (NEW PAIR BEST)" : ""));
    }

    // Stop the local body dead. Without this the player keeps swinging behind
    // the overlay and can post a higher score after the run has already ended.
    static void FreezeLocalPlayer()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || nm.LocalClient.PlayerObject == null) return;
        var go = nm.LocalClient.PlayerObject.gameObject;

        foreach (var j in go.GetComponents<SpringJoint>()) Destroy(j);
        // Same trap as DemoGameManager.EndGame: zeroing velocity without
        // isKinematic leaves gravity running, so the "frozen" body falls forever
        // behind the overlay.
        var rb = go.GetComponent<Rigidbody>();
        if (rb != null && !rb.isKinematic) // already frozen if we died first
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.isKinematic = true;
        }
        var ctrl = go.GetComponent<WebShooterController>();
        if (ctrl != null) ctrl.enabled = false;
    }

    IEnumerator TearDownThenMenu()
    {
        // Let the player read the message.
        yield return new WaitForSecondsRealtime(2.5f);

        var nm = NetworkManager.Singleton;
        if (nm != null && nm.IsListening) nm.Shutdown();

        // Release the relay lobby too, or the code stays alive and re-joinable.
        if (SessionManager.Instance != null) SessionManager.Instance.LeaveLobby();

        // A paused-by-offline run must not carry timeScale 0 into the menu.
        Time.timeScale = 1f;

        LoadMenu();
    }

    void LoadMenu()
    {
        HideOverlay();
        MultiplayerConfig.Reset();
        SceneManager.LoadScene(MenuScene);
    }

    public static void ClearAbortReason() { LastAbortReason = ""; }

    // ---------------------------------------------------------------- overlay

    void ShowOverlay(string title, string message)
    {
        if (overlay == null) BuildOverlay();
        if (headline != null) headline.text = title;
        if (detail != null) detail.text = message;
        if (overlay != null) overlay.SetActive(true);
    }

    void HideOverlay()
    {
        if (overlay != null) overlay.SetActive(false);
    }

    // Built at runtime, parented to this DontDestroyOnLoad object, so it needs
    // no scene wiring and survives the load back to the menu.
    void BuildOverlay()
    {
        var canvasGO = new GameObject("CoopAbortOverlay", typeof(RectTransform));
        canvasGO.transform.SetParent(transform, false);
        var canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // Just under ConnectivityManager (32000): a dead connection is the more
        // fundamental problem and should win if both fire at once.
        canvas.sortingOrder = 31000;
        var scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        canvasGO.AddComponent<GraphicRaycaster>();

        var dim = new GameObject("Dim", typeof(RectTransform));
        dim.transform.SetParent(canvasGO.transform, false);
        var drt = dim.GetComponent<RectTransform>();
        drt.anchorMin = Vector2.zero; drt.anchorMax = Vector2.one;
        drt.offsetMin = Vector2.zero; drt.offsetMax = Vector2.zero;
        var dimg = dim.AddComponent<Image>();
        dimg.color = new Color(0f, 0f, 0f, 0.82f);
        dimg.raycastTarget = true; // also blocks clicks into the dying scene

        headline = MakeText(dim.transform, "Headline", 56f, new Vector2(0f, 30f),
                            new Color(1f, 0.35f, 0.35f), FontStyles.Bold);
        detail = MakeText(dim.transform, "Detail", 26f, new Vector2(0f, -40f),
                          new Color(0.85f, 0.87f, 0.92f), FontStyles.Normal);

        overlay = canvasGO;
        overlay.SetActive(false);
    }

    static TMP_Text MakeText(Transform parent, string name, float size,
                             Vector2 pos, Color colour, FontStyles style)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(1200f, 120f);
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
