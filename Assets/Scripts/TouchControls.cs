using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// On-screen controls for touch devices (iOS / Android).
//
// Layout:
//   left  = one joystick   -> aim (both hands fire toward it) + vertical reel
//   right = two buttons    -> LEFT HAND, RIGHT HAND (attach/detach, hold)
//
// One joystick does aim AND reel because after a web attaches its anchor is
// fixed, so the aim it keeps setting only matters at the next fire — the same
// stick can drive reel-in/out meanwhile without conflict. Feeds the virtual
// input flags on WebShooterController; the keyboard/mouse path is untouched.
//
// Self-building (no scene wiring) like ConnectivityManager and the lobby ready
// row. Gated to mobile: desktop keeps mouse + keyboard.
public class TouchControls : MonoBehaviour
{
    // Set true by the editor only, to preview/verify the layout without a phone.
    public static bool ForceEnable;

    const float JoyRadius = 130f;      // knob travel from centre, px @ 1080p ref
    const float JoySize = 320f;        // base circle diameter
    static readonly Color Base = new Color(1f, 1f, 1f, 0.12f);
    static readonly Color Knob = new Color(1f, 0.72f, 0.05f, 0.85f);
    static readonly Color BtnCol = new Color(0.20f, 0.45f, 0.75f, 0.85f);

    WebShooterController player;
    float refindTimer;

    RectTransform knob;
    Vector2 joyCentre;   // screen pos of the joystick base centre
    int joyPointerId = -2; // -2 = none active

    void Start()
    {
        if (!Application.isMobilePlatform && !ForceEnable)
        {
            // Desktop: no touch UI at all. Component stays but does nothing.
            enabled = false;
            return;
        }
        Build();
    }

    void Update()
    {
        // Player spawns after scene load (networked runs especially), and dies
        // /respawns; keep a live reference cheaply.
        if (player == null)
        {
            refindTimer -= Time.unscaledDeltaTime;
            if (refindTimer <= 0f)
            {
                refindTimer = 0.5f;
                player = FindLocalPlayer();
                if (player != null) player.vUseVirtual = true;
            }
        }
    }

    // Local player = the one whose controller is enabled (remote bodies have it
    // disabled by NetworkPlayerSetup). Falls back to the only one in solo play.
    static WebShooterController FindLocalPlayer()
    {
        WebShooterController any = null;
        foreach (var w in Object.FindObjectsByType<WebShooterController>(
                     FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            any = w;
            if (w.enabled) return w;
        }
        return any;
    }

    // ---------------------------------------------------------------- building

    void Build()
    {
        var canvasGO = new GameObject("TouchControlsCanvas", typeof(RectTransform));
        canvasGO.transform.SetParent(transform, false);
        var canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay; // never ScreenSpaceCamera (DoF blurs UI)
        // Below the abort (31000) and reconnect (32000) overlays so those still
        // cover the sticks when a run ends or the net drops.
        canvas.sortingOrder = 20000;
        var scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGO.AddComponent<GraphicRaycaster>();

        BuildJoystick(canvasGO.transform);
        BuildHandButton(canvasGO.transform, "LEFT HAND", new Vector2(-360f, 150f),
                        () => Set(ref VLeft, true), () => Set(ref VLeft, false));
        BuildHandButton(canvasGO.transform, "RIGHT HAND", new Vector2(-120f, 150f),
                        () => Set(ref VRight, true), () => Set(ref VRight, false));
    }

    // Small indirection so the button lambdas can flip the flags on a possibly
    // not-yet-found player without null checks scattered around.
    bool VLeft, VRight;
    void Set(ref bool field, bool v)
    {
        field = v;
        if (player != null) { player.vLeftHand = VLeft; player.vRightHand = VRight; }
    }

    void BuildJoystick(Transform parent)
    {
        var baseGO = new GameObject("Joystick", typeof(RectTransform));
        baseGO.transform.SetParent(parent, false);
        var brt = baseGO.GetComponent<RectTransform>();
        brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0f, 0f);   // bottom-left
        brt.anchoredPosition = new Vector2(260f, 220f);
        brt.sizeDelta = new Vector2(JoySize, JoySize);
        var bimg = baseGO.AddComponent<Image>();
        bimg.color = Base;
        bimg.sprite = Knob != Base ? MakeCircleSprite() : null;
        bimg.type = Image.Type.Simple;

        var knobGO = new GameObject("Knob", typeof(RectTransform));
        knobGO.transform.SetParent(baseGO.transform, false);
        knob = knobGO.GetComponent<RectTransform>();
        knob.anchorMin = knob.anchorMax = knob.pivot = new Vector2(0.5f, 0.5f);
        knob.anchoredPosition = Vector2.zero;
        knob.sizeDelta = new Vector2(120f, 120f);
        var kimg = knobGO.AddComponent<Image>();
        kimg.color = Knob;
        kimg.sprite = MakeCircleSprite();
        kimg.raycastTarget = false;

        // Drag handling lives on the base so touches anywhere in the circle grab it.
        var handler = baseGO.AddComponent<JoystickHandler>();
        handler.owner = this;
        handler.baseRect = brt;
    }

    void BuildHandButton(Transform parent, string label, Vector2 pos,
                         System.Action onDown, System.Action onUp)
    {
        var go = new GameObject(label.Replace(" ", "") + "Button", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0f);      // bottom-right
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(220f, 220f);
        var img = go.AddComponent<Image>();
        img.color = BtnCol;
        img.sprite = MakeCircleSprite();

        var hb = go.AddComponent<HoldButton>();
        hb.onDown = onDown;
        hb.onUp = onUp;

        var txtGO = new GameObject("Label", typeof(RectTransform));
        txtGO.transform.SetParent(go.transform, false);
        var trt = txtGO.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
        trt.offsetMin = trt.offsetMax = Vector2.zero;
        var t = txtGO.AddComponent<TMPro.TextMeshProUGUI>();
        t.text = label;
        t.fontSize = 30f;
        t.fontStyle = TMPro.FontStyles.Bold;
        t.alignment = TMPro.TextAlignmentOptions.Center;
        t.color = Color.white;
        t.raycastTarget = false;
        if (TMPro.TMP_Settings.defaultFontAsset != null) t.font = TMPro.TMP_Settings.defaultFontAsset;
    }

    // --------------------------------------------------------- joystick input

    // Called by JoystickHandler with the knob offset in canvas units [-R..R].
    public void OnJoystick(Vector2 offset)
    {
        Vector2 clamped = Vector2.ClampMagnitude(offset, JoyRadius);
        if (knob != null) knob.anchoredPosition = clamped;

        Vector2 norm = clamped / JoyRadius;      // -1..1 each axis
        if (player != null)
        {
            player.vAim = norm;                  // heading; TryAttach normalizes
            player.vReel = norm.y;               // up = reel in, down = slack
        }
    }

    public void OnJoystickRelease()
    {
        if (knob != null) knob.anchoredPosition = Vector2.zero;
        if (player != null) { player.vAim = Vector2.zero; player.vReel = 0f; }
    }

    // A 1px white circle sprite, generated once — avoids shipping a texture and
    // the default UI sprite being a square.
    static Sprite cachedCircle;
    static Sprite MakeCircleSprite()
    {
        if (cachedCircle != null) return cachedCircle;
        const int R = 64;
        var tex = new Texture2D(R, R, TextureFormat.ARGB32, false);
        Vector2 c = new Vector2(R / 2f, R / 2f);
        for (int y = 0; y < R; y++)
            for (int x = 0; x < R; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), c);
                float a = Mathf.Clamp01((R / 2f - d) / 2f); // soft edge
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        tex.Apply();
        cachedCircle = Sprite.Create(tex, new Rect(0, 0, R, R), new Vector2(0.5f, 0.5f));
        return cachedCircle;
    }

    // Bootstraps itself in every scene, mirroring ConnectivityManager, so no
    // scene needs a TouchControls object placed by hand.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (!Application.isMobilePlatform && !ForceEnable) return;
        var go = new GameObject("TouchControls");
        go.AddComponent<TouchControls>();
        DontDestroyOnLoad(go);
    }
}

// Drag receiver on the joystick base. Converts pointer position to a knob
// offset relative to the base centre.
public class JoystickHandler : MonoBehaviour,
    IPointerDownHandler, IDragHandler, IPointerUpHandler
{
    public TouchControls owner;
    public RectTransform baseRect;

    public void OnPointerDown(PointerEventData e) => Apply(e);
    public void OnDrag(PointerEventData e) => Apply(e);

    public void OnPointerUp(PointerEventData e)
    {
        if (owner != null) owner.OnJoystickRelease();
    }

    void OnDisable()
    {
        // A stick that vanishes mid-drag must not leave aim/reel latched.
        if (owner != null) owner.OnJoystickRelease();
    }

    void Apply(PointerEventData e)
    {
        if (owner == null || baseRect == null) return;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            baseRect, e.position, e.pressEventCamera, out Vector2 local);
        // local is relative to the base's pivot (bottom-left); recentre.
        Vector2 offset = local - baseRect.rect.size * 0.5f;
        owner.OnJoystick(offset);
    }
}

// Press-and-hold button. onClick fires on release only, which is wrong for a
// hand that must stay attached while held.
public class HoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    public System.Action onDown, onUp;
    bool held;

    public void OnPointerDown(PointerEventData e) { held = true; onDown?.Invoke(); }
    public void OnPointerUp(PointerEventData e) { if (held) { held = false; onUp?.Invoke(); } }

    // Released off-screen or component disabled: never leave the hand latched on.
    void OnDisable() { if (held) { held = false; onUp?.Invoke(); } }
}
