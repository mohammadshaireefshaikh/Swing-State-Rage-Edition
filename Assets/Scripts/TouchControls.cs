using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// On-screen controls for phones (PRD v2). Shooting needs no widget at all:
// hold a finger on the screen to fire the web at that point, lift to let go
// (WebShooterController reads the finger as the pointer). A phone has no W/S,
// so the only buttons are two small reel buttons, shown while the reel setting
// is on.
//
// NOT tested on a real phone yet.
//
// Self-building (no scene wiring). Profile.touchControls: -1 auto (phones
// only), 0 off, 1 forced on (touch laptops).
public class TouchControls : MonoBehaviour
{
    // Set true by the editor only, to preview the layout without a phone.
    public static bool ForceEnable;

    WebShooterController player;
    GameObject buttons;
    float reel, refindTimer;

    static bool Wanted
    {
        get
        {
            int mode = ProfileManager.Profile.touchControls;
            return ForceEnable || mode == 1 || (mode == -1 && Application.isMobilePlatform);
        }
    }

    void Update()
    {
        if (player == null || !player.enabled)
        {
            refindTimer -= Time.unscaledDeltaTime;
            if (refindTimer <= 0f) { refindTimer = 0.5f; player = FindLocalPlayer(); }
        }
        bool show = Wanted && ProfileManager.Profile.reelKeys && player != null && player.enabled;
        if (show && buttons == null) Build();
        if (buttons != null && buttons.activeSelf != show) { buttons.SetActive(show); reel = 0f; }
        if (player != null) player.vReel = show ? reel : 0f;
    }

    // Local player = the one whose controller is enabled (the partner's copy
    // has it disabled by NetworkPlayerSetup).
    static WebShooterController FindLocalPlayer()
    {
        foreach (var w in Object.FindObjectsByType<WebShooterController>(FindObjectsSortMode.None))
            if (w.enabled) return w;
        return null;
    }

    void Build()
    {
        buttons = new GameObject("TouchControlsCanvas", typeof(RectTransform));
        buttons.transform.SetParent(transform, false);
        var canvas = buttons.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20000; // under the co-op banner (31000) and reconnect overlay (32000)
        var scaler = buttons.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        buttons.AddComponent<GraphicRaycaster>();

        ReelButton("REEL IN", new Vector2(-60f, 300f), 1f);
        ReelButton("LET OUT", new Vector2(-60f, 80f), -1f);
    }

    void ReelButton(string label, Vector2 pos, float value)
    {
        var go = new GameObject(label, typeof(RectTransform));
        go.transform.SetParent(buttons.transform, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0f); // bottom-right, under the thumb
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(190f, 190f);
        var img = go.AddComponent<Image>();
        img.color = new Color(0.20f, 0.45f, 0.75f, 0.7f);
        img.sprite = MakeCircleSprite();

        var hb = go.AddComponent<HoldButton>();
        hb.onDown = () => reel = value;
        hb.onUp = () => { if (reel == value) reel = 0f; };

        var t = LobbyUI.MakeText(go.transform, "Label", 26f, Vector2.zero, new Vector2(190f, 190f), Color.white);
        t.text = label;
        t.fontStyle = TMPro.FontStyles.Bold;
    }

    // A soft white circle, generated once: avoids shipping a texture. Also
    // used by the chest's shockwave ring and sparks.
    static Sprite cachedCircle;
    public static Sprite MakeCircleSprite()
    {
        if (cachedCircle != null) return cachedCircle;
        const int R = 64;
        var tex = new Texture2D(R, R, TextureFormat.ARGB32, false);
        Vector2 c = new Vector2(R / 2f, R / 2f);
        for (int y = 0; y < R; y++)
            for (int x = 0; x < R; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), c);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((R / 2f - d) / 2f)));
            }
        tex.Apply();
        cachedCircle = Sprite.Create(tex, new Rect(0, 0, R, R), new Vector2(0.5f, 0.5f));
        return cachedCircle;
    }

    // Always present: the setting can be switched on mid-session.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        var go = new GameObject("TouchControls");
        go.AddComponent<TouchControls>();
        DontDestroyOnLoad(go);
    }
}

// Press-and-hold button. onClick fires on release only, which is wrong for a
// reel that must run while held.
public class HoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    public System.Action onDown, onUp;
    bool held;

    public void OnPointerDown(PointerEventData e) { held = true; onDown?.Invoke(); }
    public void OnPointerUp(PointerEventData e) { if (held) { held = false; onUp?.Invoke(); } }

    // Released off-screen or component disabled: never leave the reel latched on.
    void OnDisable() { if (held) { held = false; onUp?.Invoke(); } }
}
