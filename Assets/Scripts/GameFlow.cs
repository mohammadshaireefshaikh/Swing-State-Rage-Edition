using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

// Solo runs happen INSIDE the main menu scene: the character on the pedestal
// is the real player, and Play eases the camera out instead of loading
// another scene. Co-op still loads GameScene and never touches this.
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

    [Header("Motion")]
    public float gameFov = 60f;
    public float zoomOutSeconds = 2.5f;
    public float zoomInSeconds = 1.6f;
    public float uiFadeSeconds = 0.3f;

    Camera cam;
    Vector3 menuCamPos, homePos;
    Quaternion menuCamRot, homeRot;
    float menuFov;
    CanvasGroup menuGroup;
    bool returning;

    void Awake()
    {
        Instance = this;
        cam = cameraFollow.GetComponent<Camera>();
        menuCamPos = cam.transform.position;
        menuCamRot = cam.transform.rotation;
        menuFov = cam.fieldOfView;
        homePos = player.transform.position;
        homeRot = player.transform.rotation;
        menuGroup = menuCanvas.GetComponent<CanvasGroup>();
        if (menuGroup == null) menuGroup = menuCanvas.AddComponent<CanvasGroup>();
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    // The menu island sits under the pedestal, closer than the normal
    // fall-death distance and out of web range of everything: landing there
    // would strand the player. Dropping well below the pedestal ends the run.
    void Update()
    {
        if (Playing && !returning && player.transform.position.y < homePos.y - 6f)
        {
            var gm = player.GetComponent<DemoGameManager>();
            if (gm.enabled) gm.Kill();
        }
    }

    public void StartRun()
    {
        if (Playing) return;
        Playing = true;

        // HUD first, so the first score event has a listener.
        gameplayRoot.SetActive(true);
        gameHud.SetActive(true);
        player.GetComponent<DemoGameManager>().enabled = true;
        player.GetComponent<WebShooterController>().enabled = true;
        StartCoroutine(Intro());
    }

    IEnumerator Intro()
    {
        menuGroup.interactable = false;
        menuGroup.blocksRaycasts = false;
        StartCoroutine(Fade(menuGroup, 0f));

        // Blend toward where CameraFollow will sit; the target moves, because
        // the player is already swinging.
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

    // Death screen buttons and pause > exit both land here.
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
