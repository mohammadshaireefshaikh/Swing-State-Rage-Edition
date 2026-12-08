using System.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

// Runs happen INSIDE the main menu scene: the character on the pedestal is the
// real player, and starting eases the camera out instead of loading another
// scene. Solo uses the offline character; join-code co-op swaps in the two
// networked players on the two stages. LAN direct-IP still loads GameScene.
//
// Motion recipe (one curve, two durations): SmoothStep everywhere, short
// tier for UI fades, long tier for camera moves. Unscaled time throughout,
// because the pause menu holds Time.timeScale at 0. With reduced motion on,
// lobby camera moves cut instead of sliding.
public class GameFlow : MonoBehaviour
{
    public static GameFlow Instance { get; private set; }
    public bool Playing { get; private set; }

    [Header("Wiring")]
    public GameObject player;         // stands on the pedestal, input off until Play
    public GameObject gameplayRoot;   // spawners + HUD, inactive while in the menu
    public GameObject gameHud;        // child of gameplayRoot
    public GameObject menuCanvas;
    public CameraFollow cameraFollow; // on the main camera, disabled while in the menu

    [Header("Co-op lobby")]
    public GameObject partnerStage;   // second pedestal to the left, shown once a friend is in the lobby
    public GameObject partnerDummy;   // stand-in for the friend until the real player spawns

    [Header("Motion")]
    public float gameFov = 60f;
    public float zoomOutSeconds = 2.5f;
    public float zoomInSeconds = 1.6f;
    public float uiFadeSeconds = 0.3f;

    // The two stages must stand closer than the rope's rest length
    // (GameConfig.tetherRestLength), or the run starts with the rope stretched.
    const float StageGap = 2.3f;

    Camera cam;
    Vector3 menuCamPos, lobbyCamPos, homePos, leftPos;
    Quaternion menuCamRot, homeRot;
    float menuFov;
    CanvasGroup menuGroup;
    GameObject lobbyPlayer;           // the offline character; `player` becomes the networked body in co-op
    TowerSpawner tower;
    BrickSpawner bricks;
    Coroutine lobbyCam;
    bool returning, lobbyShown, lobbyInit, waitingForHost;

    void Awake()
    {
        Instance = this;
        cam = cameraFollow.GetComponent<Camera>();
        menuCamPos = cam.transform.position;
        menuCamRot = cam.transform.rotation;
        menuFov = cam.fieldOfView;
        lobbyPlayer = player;
        homePos = player.transform.position;
        homeRot = player.transform.rotation;
        leftPos = homePos + Vector3.left * StageGap;
        if (partnerStage != null)
            partnerStage.transform.position = new Vector3(leftPos.x, partnerStage.transform.position.y, partnerStage.transform.position.z);

        // Lobby view: aim at the midpoint of the two stages and step back a little.
        lobbyCamPos = menuCamPos + Vector3.left * (StageGap * 0.5f) - (menuCamRot * Vector3.forward) * 1.6f;

        menuGroup = menuCanvas.GetComponent<CanvasGroup>();
        if (menuGroup == null) menuGroup = menuCanvas.AddComponent<CanvasGroup>();

        // PRD v2: the level is a tower between two walls. The floating rocks
        // and the birds are switched off here rather than deleted from the
        // scene, so GameScene (LAN) keeps working and this is one line to undo.
        var rocks = gameplayRoot.GetComponentInChildren<PlatformSpawner>(true);
        if (rocks != null) rocks.gameObject.SetActive(false);
        var birds = gameplayRoot.GetComponentInChildren<HazardSpawner>(true);
        if (birds != null) birds.gameObject.SetActive(false);
        tower = gameplayRoot.AddComponent<TowerSpawner>();
        tower.ground = homePos;
        bricks = gameplayRoot.AddComponent<BrickSpawner>();
        bricks.ground = homePos;

        // Either player pressing RETRY or MENU after game over takes both
        // back to the lobby, still connected.
        Net.On("SS_Back", _ => { if (Instance != null) Instance.ReturnToMenu(); });
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    // Solo RETRY: reload for a clean tower, then go straight into the run.
    // The menu never shows; the camera pulls back and the player can swing.
    static bool restartOnLoad;

    public void RetrySolo()
    {
        if (!Playing || returning) return;
        returning = true;
        Time.timeScale = 1f;
        restartOnLoad = true;
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    IEnumerator Start()
    {
        if (!restartOnLoad) yield break;
        restartOnLoad = false;
        menuGroup.alpha = 0f;
        menuGroup.interactable = false;
        menuGroup.blocksRaycasts = false;
        yield return null; // let the rest of the scene finish its own Start
        if (!Net.Listening) StartRun();
        else { menuGroup.alpha = 1f; menuGroup.interactable = true; menuGroup.blocksRaycasts = true; }
    }

    // Connected, and the other player has not left. (ReadyUpController's own
    // flag is not refreshed during a run.)
    static bool PairTogether =>
        Net.Listening && (!Net.IsServer || NetworkManager.Singleton.ConnectedClientsIds.Count > 1);

    // Where a networked player stands at the start of a co-op run. The host
    // takes the centre stage, the friend the left one, on both machines.
    public Vector3 StagePos(bool host) { return host ? homePos : leftPos; }

    void Update()
    {
        // The host reloads the lobby for both. If it vanished first, do it ourselves.
        if (waitingForHost && !Net.Listening) { waitingForHost = false; SceneManager.LoadScene(SceneManager.GetActiveScene().name); }
        if (!Playing) UpdateLobbyStage();
    }

    // Lobby: once a friend has joined, show the second stage with a stand-in
    // on it and move the camera so both are in frame. Each machine puts its
    // own character where its real player will spawn (host centre, friend
    // left), so both machines show the same picture and nothing jumps when
    // the run starts.
    void UpdateLobbyStage()
    {
        var nm = NetworkManager.Singleton;
        bool show = nm != null && nm.IsListening && ReadyUpController.PartnerPresent;
        if (show == lobbyShown && lobbyInit) return;
        // First frame after a (re)load, e.g. coming back from a run with the
        // pair intact: start in the lobby view, do not slide into it.
        bool cut = !lobbyInit || ProfileManager.Profile.reducedMotion;
        lobbyInit = true;
        lobbyShown = show;

        bool meLeft = show && !nm.IsServer;
        player.transform.position = meLeft ? leftPos : homePos;
        if (partnerStage != null) partnerStage.SetActive(show);
        if (partnerDummy != null)
        {
            partnerDummy.transform.position = meLeft ? homePos : leftPos;
            partnerDummy.SetActive(show);
        }

        if (lobbyCam != null) StopCoroutine(lobbyCam);
        Vector3 to = show ? lobbyCamPos : menuCamPos;
        if (cut) cam.transform.position = to;
        else lobbyCam = StartCoroutine(LobbyCamTo(to));
    }

    IEnumerator LobbyCamTo(Vector3 to)
    {
        Vector3 from = cam.transform.position;
        for (float t = 0f; t < zoomInSeconds; t += Time.unscaledDeltaTime)
        {
            cam.transform.position = Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / zoomInSeconds));
            yield return null;
        }
        cam.transform.position = to;
    }

    // ------------------------------------------------------------------ solo

    public void StartRun()
    {
        if (Playing) return;
        Playing = true;
        Juice.Sfx("start", 1f, 0.6f);
        Begin();
        Unlock(); // solo: free to swing while the camera is still pulling back
        HideMenu();
        StartCoroutine(Intro());
    }

    // ----------------------------------------------------------------- co-op

    // Called on both machines when the ready-up countdown ends (see
    // ReadyUpController.Launch). The networked players spawn on the stages,
    // the camera pulls back while the tether connects them, and input stays
    // locked until both are finished.
    public void StartCoopRun()
    {
        if (Playing) return;
        Playing = true;
        Juice.Sfx("start", 1f, 0.6f);
        CoopRunGuard.BeginRun();
        HideMenu();
        StartCoroutine(CoopIntro());
    }

    IEnumerator CoopIntro()
    {
        // The start message can beat the spawn messages here: wait for both bodies.
        var nm = NetworkManager.Singleton;
        for (float t = 0f; t < 5f; t += Time.unscaledDeltaTime)
        {
            if (nm == null || !nm.IsListening) yield break; // CoopRunGuard has already switched us to solo
            bool mine = nm.LocalClient != null && nm.LocalClient.PlayerObject != null;
            // Our real body stands where the lobby character is: two colliders on
            // one spot would shove it off the stage, so the lobby one goes at once.
            if (mine) lobbyPlayer.SetActive(false);
            if (mine && FindObjectsByType<NetworkPlayerSetup>(FindObjectsSortMode.None).Length >= 2) break;
            yield return null;
        }
        if (nm.LocalClient == null || nm.LocalClient.PlayerObject == null)
        {
            Debug.LogError("GameFlow: our network player never spawned.");
            if (CoopRunGuard.Instance != null) CoopRunGuard.Instance.LeaveRun();
            yield break;
        }

        // Real players replace the lobby stand-ins on the same spots.
        lobbyPlayer.SetActive(false);
        if (partnerDummy != null) partnerDummy.SetActive(false);
        player = nm.LocalClient.PlayerObject.gameObject;

        Begin();
        yield return Intro();
        // The tether takes ~1.2 s to connect, well inside the zoom.
        if (!returning && player != lobbyPlayer) Unlock();
    }

    // The connection died mid-run (host left, or the network failed). The
    // offline character takes over where our networked body was, so the run
    // carries on as a solo run. ponytail: the web in hand is not carried
    // over; the player re-shoots. Pass the anchor in if that ever feels bad.
    public void ContinueSolo(Vector3 pos, Vector3 vel, float startY, int score)
    {
        if (!Playing) return;
        player = lobbyPlayer;
        // Already dead, or already on the way back to the menu: nothing to
        // resume. The game over buttons now take the solo path home.
        if (returning || DemoGameManager.RunOver) return;

        player.transform.position = pos;
        player.SetActive(true);
        var rb = player.GetComponent<Rigidbody>();
        rb.isKinematic = false;
        rb.linearVelocity = vel;
        player.GetComponent<DemoGameManager>().Resume(startY, score);
        bricks.Clear(); // their fall times were on the host's clock
        Begin();
        Unlock();
    }

    // ---------------------------------------------------------------- shared

    // Point the camera and the spawners at whoever is playing, show the HUD.
    void Begin()
    {
        if (lobbyCam != null) StopCoroutine(lobbyCam);
        cameraFollow.target = player.transform;
        tower.player = player.transform;
        bricks.player = player.transform;

        // HUD first, so the first score event has a listener.
        gameplayRoot.SetActive(true);
        gameHud.SetActive(true);
    }

    void Unlock()
    {
        player.GetComponent<DemoGameManager>().enabled = true;
        player.GetComponent<WebShooterController>().enabled = true;
    }

    void HideMenu()
    {
        menuGroup.interactable = false;
        menuGroup.blocksRaycasts = false;
        StartCoroutine(Fade(menuGroup, 0f));
    }

    IEnumerator Intro()
    {
        // Blend toward where CameraFollow will sit; the target can move, because
        // a solo player is already swinging.
        Vector3 fromPos = cam.transform.position;
        for (float t = 0f; t < zoomOutSeconds; t += Time.unscaledDeltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / zoomOutSeconds);
            if (cameraFollow.target != null)
                cam.transform.SetPositionAndRotation(
                    Vector3.Lerp(fromPos, cameraFollow.Desired(), k),
                    Quaternion.Slerp(menuCamRot, Quaternion.identity, k));
            cam.fieldOfView = Mathf.Lerp(menuFov, gameFov, k);
            yield return null;
            if (returning) yield break; // died or quit before the zoom finished
        }
        cam.transform.rotation = Quaternion.identity;
        cam.fieldOfView = gameFov;
        cameraFollow.enabled = true;
    }

    // Game over buttons in a connected run: take the partner along.
    public void BackToLobby()
    {
        Net.Send("SS_Back");
        ReturnToMenu();
    }

    // Death screen buttons and pause > exit (solo) land here.
    public void ReturnToMenu()
    {
        if (!Playing || returning) return;
        returning = true;
        Time.timeScale = 1f;
        StartCoroutine(Outro());
    }

    IEnumerator Outro()
    {
        cameraFollow.enabled = false;
        gameHud.SetActive(false);

        // Freeze the body (it may still be alive if we came from pause). It
        // can be gone already if the host dropped a moment ago.
        if (player == null) player = lobbyPlayer;
        player.GetComponent<DemoGameManager>().enabled = false;
        player.GetComponent<WebShooterController>().enabled = false;
        foreach (SpringJoint j in player.GetComponents<SpringJoint>()) Destroy(j);
        var rb = player.GetComponent<Rigidbody>();
        if (!rb.isKinematic) rb.linearVelocity = Vector3.zero;
        rb.isKinematic = true;

        // Back to the lobby view if the pair is still together.
        Vector3 toPos = PairTogether ? lobbyCamPos : menuCamPos;
        Vector3 fromPos = cam.transform.position;
        Quaternion fromRot = cam.transform.rotation;
        float fromFov = cam.fieldOfView;
        bool home = false;
        for (float t = 0f; t < zoomInSeconds; t += Time.unscaledDeltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / zoomInSeconds);
            cam.transform.SetPositionAndRotation(
                Vector3.Lerp(fromPos, toPos, k),
                Quaternion.Slerp(fromRot, menuCamRot, k));
            cam.fieldOfView = Mathf.Lerp(fromFov, menuFov, k);
            // Put the body back on its stage at the fastest point of the
            // move, so it is already standing there when the camera arrives.
            if (!home && k >= 0.5f && player != null)
            {
                home = true;
                bool left = Net.Listening && !Net.IsServer;
                player.transform.SetPositionAndRotation(left ? leftPos : homePos, homeRot);
            }
            yield return null;
        }
        cam.transform.SetPositionAndRotation(toPos, menuCamRot);
        cam.fieldOfView = menuFov;
        // Dip to black: the reload below rebuilds the menu, which used to show
        // as a second pop right after this fade-in.
        yield return ScreenFade.OutThenInOnLoad();

        // ponytail: reload instead of hand-resetting spawners, score and pools.
        // Same scene, same camera pose, so it is invisible. Replace with a real
        // reset only if the reload hitch ever becomes noticeable.
        string scene = SceneManager.GetActiveScene().name;
        var nm = NetworkManager.Singleton;
        if (!Net.Listening) SceneManager.LoadScene(scene);
        else if (!nm.IsServer) waitingForHost = true; // the host's load brings us along
        else
        {
            // Still connected: the pair goes back to the lobby together. Player
            // bodies outlive a scene load, so they are removed first.
            foreach (var c in nm.ConnectedClientsList)
                if (c.PlayerObject != null) c.PlayerObject.Despawn(true);
            if (ReadyUpController.Instance != null) ReadyUpController.Instance.ResetForLobby();
            nm.SceneManager.LoadScene(scene, LoadSceneMode.Single);
        }
    }

    IEnumerator Fade(CanvasGroup g, float to)
    {
        float from = g.alpha;
        for (float t = 0f; t < uiFadeSeconds; t += Time.unscaledDeltaTime)
        {
            g.alpha = Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / uiFadeSeconds));
            yield return null;
        }
        g.alpha = to;
    }
}
