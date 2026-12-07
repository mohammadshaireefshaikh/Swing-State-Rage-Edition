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
// because the pause menu holds Time.timeScale at 0.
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

    Camera cam;
    Vector3 menuCamPos, homePos, leftPos;
    Quaternion menuCamRot, homeRot;
    float menuFov;
    CanvasGroup menuGroup;
    bool returning, lobbyShown;

    void Awake()
    {
        Instance = this;
        cam = cameraFollow.GetComponent<Camera>();
        menuCamPos = cam.transform.position;
        menuCamRot = cam.transform.rotation;
        menuFov = cam.fieldOfView;
        homePos = player.transform.position;
        homeRot = player.transform.rotation;
        leftPos = partnerStage != null
            ? new Vector3(partnerStage.transform.position.x, homePos.y, 0f)
            : homePos + Vector3.left * 2.6f;
        menuGroup = menuCanvas.GetComponent<CanvasGroup>();
        if (menuGroup == null) menuGroup = menuCanvas.AddComponent<CanvasGroup>();
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    // Where a networked player stands at the start of a co-op run. The host
    // takes the centre stage, the friend the left one, on both machines.
    public Vector3 StagePos(bool host) { return host ? homePos : leftPos; }

    void Update()
    {
        if (!Playing) { UpdateLobbyStage(); return; }

        // The menu island sits under the pedestal, closer than the normal
        // fall-death distance and out of web range of everything: landing there
        // would strand the player. Dropping well below the pedestal ends the run.
        if (!returning && player != null && player.transform.position.y < homePos.y - 6f)
        {
            var gm = player.GetComponent<DemoGameManager>();
            if (gm.enabled) gm.Kill();
        }
    }

    // Lobby: once a friend has joined, show the second stage with a stand-in
    // on it. Each machine puts its own character where its real player will
    // spawn (host centre, friend left), so nothing jumps when the run starts.
    void UpdateLobbyStage()
    {
        var nm = NetworkManager.Singleton;
        bool show = nm != null && nm.IsListening && ReadyUpController.PartnerPresent;
        if (show == lobbyShown) return;
        lobbyShown = show;

        bool meLeft = show && !nm.IsServer;
        player.transform.position = meLeft ? leftPos : homePos;
        if (partnerStage != null) partnerStage.SetActive(show);
        if (partnerDummy != null)
        {
            partnerDummy.transform.position = meLeft ? homePos : leftPos;
            partnerDummy.SetActive(show);
        }
    }

    // ------------------------------------------------------------------ solo

    public void StartRun()
    {
        if (Playing) return;
        Playing = true;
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
        CoopRunGuard.BeginRun();
        HideMenu();
        StartCoroutine(CoopIntro());
    }

    IEnumerator CoopIntro()
    {
        // The start message can beat the spawn messages here: wait for both bodies.
        var nm = NetworkManager.Singleton;
        GameObject lobbyPlayer = player;
        for (float t = 0f; t < 5f; t += Time.unscaledDeltaTime)
        {
            if (nm == null || !nm.IsListening) yield break; // CoopRunGuard is already taking us out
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
        if (!returning) Unlock();
    }

    // ---------------------------------------------------------------- shared

    // Point the camera and the spawners at whoever is playing, show the HUD.
    void Begin()
    {
        cameraFollow.target = player.transform;
        var platforms = gameplayRoot.GetComponentInChildren<PlatformSpawner>(true);
        if (platforms != null) platforms.player = player.transform;
        var hazards = gameplayRoot.GetComponentInChildren<HazardSpawner>(true);
        if (hazards != null) hazards.player = player.transform;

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
        for (float t = 0f; t < zoomOutSeconds; t += Time.unscaledDeltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / zoomOutSeconds);
            Vector3 follow = player.transform.position + cameraFollow.offset;
            follow.z = cameraFollow.offset.z;
            cam.transform.SetPositionAndRotation(
                Vector3.Lerp(menuCamPos, follow, k),
                Quaternion.Slerp(menuCamRot, Quaternion.identity, k));
            cam.fieldOfView = Mathf.Lerp(menuFov, gameFov, k);
            yield return null;
            if (returning) yield break; // died or quit before the zoom finished
        }
        cam.transform.rotation = Quaternion.identity;
        cam.fieldOfView = gameFov;
        cameraFollow.enabled = true;
    }

    // Solo only: death screen buttons and pause > exit both land here. A
    // co-op run leaves through CoopRunGuard instead.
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

        // Freeze the body (it may still be alive if we came from pause).
        player.GetComponent<DemoGameManager>().enabled = false;
        player.GetComponent<WebShooterController>().enabled = false;
        foreach (SpringJoint j in player.GetComponents<SpringJoint>()) Destroy(j);
        var rb = player.GetComponent<Rigidbody>();
        if (!rb.isKinematic) rb.linearVelocity = Vector3.zero;
        rb.isKinematic = true;

        Vector3 fromPos = cam.transform.position;
        Quaternion fromRot = cam.transform.rotation;
        float fromFov = cam.fieldOfView;
        bool home = false;
        for (float t = 0f; t < zoomInSeconds; t += Time.unscaledDeltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / zoomInSeconds);
            cam.transform.SetPositionAndRotation(
                Vector3.Lerp(fromPos, menuCamPos, k),
                Quaternion.Slerp(fromRot, menuCamRot, k));
            cam.fieldOfView = Mathf.Lerp(fromFov, menuFov, k);
            // Put the body back on the pedestal at the fastest point of the
            // move, so it is already standing there when the camera arrives.
            if (!home && k >= 0.5f)
            {
                home = true;
                player.transform.SetPositionAndRotation(homePos, homeRot);
            }
            yield return null;
        }
        cam.transform.SetPositionAndRotation(menuCamPos, menuCamRot);
        cam.fieldOfView = menuFov;
        yield return Fade(menuGroup, 1f);

        // ponytail: reload instead of hand-resetting spawners, score and pools.
        // Same scene, same camera pose, so it is invisible. Replace with a real
        // reset only if the reload hitch ever becomes noticeable.
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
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
