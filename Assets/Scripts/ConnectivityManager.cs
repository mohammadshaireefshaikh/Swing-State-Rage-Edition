using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

// Always-on internet watchdog. Boots itself at app start (no scene wiring),
// survives every scene load, and continuously checks real connectivity by
// pinging a fast HTTP 204 endpoint. On failure it shows a blocking
// "Reconnecting" overlay and keeps retrying; hides it the moment the net
// returns.
//
// "Real" check: Application.internetReachability only says the network
// adapter is up, not that the internet works. A 204 ping catches packet
// loss / dead-router / captive-portal cases too.
public class ConnectivityManager : MonoBehaviour
{
    // Google's captive-portal check — returns 204 with an empty body, fast.
    const string PingUrl = "https://clients3.google.com/generate_204";
    const float OnlineInterval = 5f;   // seconds between checks while online
    const float OfflineInterval = 2f;  // faster retry while offline
    const int RequestTimeout = 5;      // seconds per request

    static ConnectivityManager instance;

    GameObject overlay;
    RectTransform spinner;
    TMP_Text statusText;
    bool isOnline = true;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (instance != null) return;
        var go = new GameObject("ConnectivityManager");
        instance = go.AddComponent<ConnectivityManager>();
        DontDestroyOnLoad(go);
    }

    void Awake()
    {
        if (instance != null && instance != this) { Destroy(gameObject); return; }
        instance = this;
        BuildOverlay();
        StartCoroutine(CheckLoop());
    }

    void Update()
    {
        // Spin the loader while the overlay is visible.
        if (overlay != null && overlay.activeSelf && spinner != null)
            spinner.Rotate(0f, 0f, -180f * Time.unscaledDeltaTime);
    }

    IEnumerator CheckLoop()
    {
        var wait = new WaitForSecondsRealtime(0.5f);
        while (true)
        {
            bool ok = false;
            yield return CheckOnce(r => ok = r);

            if (ok && !isOnline) SetOnline(true);
            else if (!ok && isOnline) SetOnline(false);

            float interval = isOnline ? OnlineInterval : OfflineInterval;
            float t = 0f;
            while (t < interval) { t += 0.5f; yield return wait; }
        }
    }

    IEnumerator CheckOnce(System.Action<bool> done)
    {
        // Quick pre-check: if the adapter itself is down, don't even try.
        if (Application.internetReachability == NetworkReachability.NotReachable)
        {
            done(false);
            yield break;
        }

        using (var req = UnityWebRequest.Get(PingUrl))
        {
            req.timeout = RequestTimeout;
            req.disposeDownloadHandlerOnDispose = true;
            yield return req.SendWebRequest();
            bool success = req.result == UnityWebRequest.Result.Success
                           || req.responseCode == 204 || req.responseCode == 200;
            done(success);
        }
    }

    void SetOnline(bool online)
    {
        isOnline = online;
        if (overlay != null) overlay.SetActive(!online);
        if (statusText != null) statusText.text = "RECONNECTING";
    }

    void BuildOverlay()
    {
        var canvasGO = new GameObject("ConnectivityOverlay", typeof(RectTransform));
        canvasGO.transform.SetParent(transform, false);
        var canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000; // above everything, incl. game HUD
        var scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        canvasGO.AddComponent<GraphicRaycaster>();

        // Full-screen dim that also blocks clicks to the game underneath.
        var dim = new GameObject("Dim", typeof(RectTransform));
        dim.transform.SetParent(canvasGO.transform, false);
        var drt = dim.GetComponent<RectTransform>();
        drt.anchorMin = Vector2.zero; drt.anchorMax = Vector2.one; drt.offsetMin = Vector2.zero; drt.offsetMax = Vector2.zero;
        var dimg = dim.AddComponent<Image>();
        dimg.color = new Color(0f, 0f, 0f, 0.78f);
        dimg.raycastTarget = true;

        // Spinner (rotating square).
        var sp = new GameObject("Spinner", typeof(RectTransform));
        sp.transform.SetParent(dim.transform, false);
        spinner = sp.GetComponent<RectTransform>();
        spinner.anchorMin = spinner.anchorMax = spinner.pivot = new Vector2(0.5f, 0.5f);
        spinner.anchoredPosition = new Vector2(0f, 40f);
        spinner.sizeDelta = new Vector2(70f, 70f);
        var spImg = sp.AddComponent<Image>();
        var rounded = Resources.Load<Sprite>("rounded"); // may be null; fine
        spImg.sprite = rounded;
        spImg.color = new Color(1f, 0.72f, 0.05f);

        // Text.
        var txtGO = new GameObject("Status", typeof(RectTransform));
        txtGO.transform.SetParent(dim.transform, false);
        var trt = txtGO.GetComponent<RectTransform>();
        trt.anchorMin = trt.anchorMax = trt.pivot = new Vector2(0.5f, 0.5f);
        trt.anchoredPosition = new Vector2(0f, -60f);
        trt.sizeDelta = new Vector2(800f, 120f);
        statusText = txtGO.AddComponent<TextMeshProUGUI>();
        statusText.text = "RECONNECTING";
        statusText.fontSize = 40;
        statusText.fontStyle = FontStyles.Bold;
        statusText.alignment = TextAlignmentOptions.Center;
        statusText.color = Color.white;
        if (TMP_Settings.defaultFontAsset != null) statusText.font = TMP_Settings.defaultFontAsset;

        var sub = new GameObject("Sub", typeof(RectTransform));
        sub.transform.SetParent(dim.transform, false);
        var srt = sub.GetComponent<RectTransform>();
        srt.anchorMin = srt.anchorMax = srt.pivot = new Vector2(0.5f, 0.5f);
        srt.anchoredPosition = new Vector2(0f, -120f);
        srt.sizeDelta = new Vector2(900f, 60f);
        var subText = sub.AddComponent<TextMeshProUGUI>();
        subText.text = "Check your internet connection.";
        subText.fontSize = 22;
        subText.alignment = TextAlignmentOptions.Center;
        subText.color = new Color(0.8f, 0.82f, 0.88f);
        if (TMP_Settings.defaultFontAsset != null) subText.font = TMP_Settings.defaultFontAsset;

        overlay = canvasGO;
        overlay.SetActive(false); // hidden until a check fails
    }
}
