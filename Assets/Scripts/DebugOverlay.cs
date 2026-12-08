#if UNITY_EDITOR || DEVELOPMENT_BUILD // dev tool: never ships to players
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Developer readout for tuning ropes and the tether: per-player speed and web
// rope lengths, plus tether distance / rest / stretch. Boots itself at app
// start (no scene wiring), survives every scene load, hidden until F3.
public class DebugOverlay : MonoBehaviour
{
    // 10 Hz is readable; refreshing every frame just makes the digits flicker.
    const float RefreshInterval = 0.1f;
    // Tether is reported "at cap" a hair before the exact max, since the
    // spring never sits precisely on the limit.

    static DebugOverlay instance;

    GameObject overlay;
    RectTransform panel;
    TMP_Text text;
    float nextRefresh;
    float lastRefreshTime;
    // Players in first-seen order, so P1/P2 stay put between refreshes and
    // follow join order (what local co-op expects).
    readonly List<WebShooterController> players = new List<WebShooterController>();
    // Previous positions per player. Speed comes from these rather than
    // Rigidbody.linearVelocity because the remote player's body is kinematic
    // online and always reports zero.
    Dictionary<WebShooterController, Vector3> lastPositions = new Dictionary<WebShooterController, Vector3>();
    readonly StringBuilder sb = new StringBuilder();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (instance != null) return;
        var go = new GameObject("DebugOverlay");
        instance = go.AddComponent<DebugOverlay>();
        DontDestroyOnLoad(go);
    }

    void Awake()
    {
        if (instance != null && instance != this) { Destroy(gameObject); return; }
        instance = this;
        BuildOverlay();
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.F3))
        {
            bool show = !overlay.activeSelf;
            overlay.SetActive(show);
            if (show)
            {
                // Positions from before it was hidden are stale and would
                // average the speed over the whole hidden period.
                lastPositions.Clear();
                nextRefresh = 0f;
            }
        }

        if (!overlay.activeSelf) return;
        // Unscaled: the pause menu sets timeScale to 0, and the readout should
        // keep updating (showing speed 0) rather than freeze.
        if (Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + RefreshInterval;
        Refresh();
    }

    void Refresh()
    {
        float now = Time.unscaledTime;
        float dt = now - lastRefreshTime;
        lastRefreshTime = now;

        // Re-find every refresh: online, players spawn after the scene loads.
        var foundArr = Object.FindObjectsByType<WebShooterController>();
        var found = new HashSet<WebShooterController>(foundArr);
        // Unity's find order is unspecified, so keep our own: drop the gone,
        // append the new at the end.
        players.RemoveAll(p => p == null || !found.Contains(p));
        foreach (var p in foundArr)
            if (!players.Contains(p)) players.Add(p);

        sb.Clear();
        sb.Append("DEBUG (F3)\n");

        if (players.Count == 0)
        {
            sb.Append("no players");
        }
        else
        {
            // Rebuilt each refresh so despawned players do not linger.
            var positions = new Dictionary<WebShooterController, Vector3>();
            for (int i = 0; i < players.Count; i++)
            {
                var p = players[i];
                Vector3 pos = Flat(p.transform.position);
                positions[p] = pos;

                // First sighting (or just re-shown) has no previous sample.
                float speed = 0f;
                if (dt > 0f && lastPositions.TryGetValue(p, out var prev))
                    speed = Vector3.Distance(pos, prev) / dt;

                string left = p.LeftAttached ? F(Vector3.Distance(pos, p.LeftAnchor)) : "-";
                string right = p.RightAttached ? F(Vector3.Distance(pos, p.RightAnchor)) : "-";

                sb.Append('P').Append(i + 1)
                  .Append("  speed ").Append(F(speed))
                  .Append("   web L ").Append(left.PadRight(4))
                  .Append(" R ").Append(right)
                  .Append('\n');
            }
            lastPositions = positions;

            if (players.Count >= 2)
            {
                float dist = Vector3.Distance(Flat(players[0].transform.position), Flat(players[1].transform.position));
                float rest = GameConfig.Current.tetherRestLength;
                float stretch = Mathf.Max(0f, dist - rest);
                float pull = stretch * GameConfig.Current.tetherPullStrength;

                sb.Append("tether ").Append(F(dist))
                  .Append(" / rest ").Append(F(rest))
                  .Append("   stretch ").Append(F(stretch))
                  .Append("   pull ").Append(F(pull));
                if (pull >= GameConfig.Current.tetherMaxForce) sb.Append("   AT CAP");
            }
        }

        // Monospaced so the columns stop jumping as digits change; the default
        // TMP font is proportional.
        text.text = "<mspace=0.55em>" + sb.ToString().TrimEnd('\n') + "</mspace>";
        // Size the backing to the text so it never covers more of the game
        // than it has to.
        Vector2 size = text.GetPreferredValues(text.text);
        panel.sizeDelta = new Vector2(size.x + 28f, size.y + 20f);
    }

    // Gameplay is locked to z = 0; any z drift is noise, not distance.
    static Vector3 Flat(Vector3 v) { v.z = 0f; return v; }

    // Invariant culture so a comma-decimal locale does not garble the columns.
    static string F(float v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }

    void BuildOverlay()
    {
        var canvasGO = new GameObject("DebugOverlayCanvas", typeof(RectTransform));
        canvasGO.transform.SetParent(transform, false);
        var canvas = canvasGO.AddComponent<Canvas>();
        // Overlay, not ScreenSpaceCamera: camera-space UI gets blurred by
        // post-processing.
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // Above the game HUD but below the blocking disconnect (31000) and
        // reconnect (32000) overlays, which must always win.
        canvas.sortingOrder = 30000;
        var scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        // Deliberately no GraphicRaycaster: the overlay must never eat clicks.

        var panelGO = new GameObject("Panel", typeof(RectTransform));
        panelGO.transform.SetParent(canvasGO.transform, false);
        panel = panelGO.GetComponent<RectTransform>();
        // Top-right: top-left is where the game HUD's MENU button lives.
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(1f, 1f);
        panel.anchoredPosition = new Vector2(-16f, -16f);
        panel.sizeDelta = new Vector2(600f, 160f);
        var bg = panelGO.AddComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.6f);
        bg.raycastTarget = false;

        var txtGO = new GameObject("Text", typeof(RectTransform));
        txtGO.transform.SetParent(panelGO.transform, false);
        var trt = txtGO.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(12f, 10f); trt.offsetMax = new Vector2(-12f, -10f);
        text = txtGO.AddComponent<TextMeshProUGUI>();
        if (TMP_Settings.defaultFontAsset != null) text.font = TMP_Settings.defaultFontAsset;
        text.fontSize = 22;
        text.color = Color.white;
        text.alignment = TextAlignmentOptions.TopLeft;
        text.raycastTarget = false;
        text.richText = true; // needed for the <mspace> tag

        overlay = canvasGO;
        overlay.SetActive(false); // hidden until F3
    }
}

#endif
