using UnityEngine;

// Dual-hand web-shooter movement. LMB/RMB fire webs from left/right hand
// toward the mouse cursor. W/S reel or slack the left web, Q/E the right.
// 3D physics constrained to the XY plane for 2.5D gameplay.
//
// A shot is not instant: the web flies from the hand to the anchor
// (GameConfig.webShootSpeed) and only pulls once it lands. An aim marker
// shows where the next shot would land, using the exact same targeting.
public class WebShooterController : MonoBehaviour
{
    public Transform leftHand;
    public Transform rightHand;

    // Tunables live in GameConfig (Assets/Resources/GameConfig.asset).

    // Shortest allowed rope. Falls back to a token gap when the clearance
    // feature is switched off, so the joint still can't collapse to zero.
    float MinRope
    {
        get
        {
            var cfg = GameConfig.Current;
            return cfg.keepRopeDistance ? cfg.minRopeLength : 0.5f;
        }
    }

    // One web per hand. "flying" = shot fired, still travelling to "target".
    class Web
    {
        public SpringJoint joint;
        public LineRenderer line;
        public bool flying;
        public Vector3 target;
        public float reach;   // how far the tip has travelled
        public float slack;   // 1 = loose and wavy, 0 = taut. Decays after landing.
        public bool held;     // co-op partner's copy: attached at "target", no joint here
    }

    const int LinePoints = 14;
    const int ReticlePoints = 24;
    const float ReticleRadius = 0.32f;

    Rigidbody rb;
    readonly Web left = new Web();
    readonly Web right = new Web();
    LineRenderer reticle;

    // --- Virtual input from on-screen touch controls (TouchControls) ---
    // ORed with keyboard/mouse so both paths stay live and neither knows about
    // the other. All ignored until vUseVirtual is set true.
    [HideInInspector] public bool vUseVirtual;
    [HideInInspector] public Vector2 vAim;      // joystick heading, used as fire aim
    [HideInInspector] public bool vLeftHand;    // press-and-hold = web attached
    [HideInInspector] public bool vRightHand;
    [HideInInspector] public float vReel;       // +1 reel in, -1 slack, applies to BOTH ropes
    bool prevVLeft, prevVRight;                  // edge detection for attach/detach

    // Read-only state for visuals (arm aiming, body lean). A web in flight
    // counts as attached so the arm already points along it.
    public bool LeftAttached => left.joint != null || left.flying || left.held;
    public bool RightAttached => right.joint != null || right.flying || right.held;

    // Co-op: this is the partner's body. Its controller is off (no physics, no
    // input here), so NetworkPlayerSetup feeds in the owner's web state every
    // frame and the webs are drawn from that.
    public void SetRemoteWebs(bool leftOn, Vector3 leftAnchor, bool rightOn, Vector3 rightAnchor)
    {
        SetRemote(left, LeftHand, leftOn, leftAnchor);
        SetRemote(right, RightHand, rightOn, rightAnchor);
    }

    void SetRemote(Web web, Transform hand, bool on, Vector3 anchor)
    {
        if (on && !web.held) web.slack = 1f; // fresh shot: ripple, then settle
        web.held = on;
        web.target = anchor;
        UpdateLine(web, hand);
    }
    public Vector3 LeftAnchor => AnchorOf(left);
    public Vector3 RightAnchor => AnchorOf(right);
    public Vector3 Velocity => rb != null ? rb.linearVelocity : Vector3.zero;

    static Vector3 AnchorOf(Web w)
    {
        if (w.joint != null) return w.joint.connectedAnchor;
        return w.flying || w.held ? w.target : Vector3.zero;
    }

    Transform LeftHand => leftHand != null ? leftHand : transform;
    Transform RightHand => rightHand != null ? rightHand : transform;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.constraints = RigidbodyConstraints.FreezePositionZ | RigidbodyConstraints.FreezeRotation;
        left.line = CreateLine("LeftWebLine", LinePoints, 0.06f);
        right.line = CreateLine("RightWebLine", LinePoints, 0.06f);

        reticle = CreateLine("AimReticle", ReticlePoints, 0.045f);
        reticle.loop = true;
        reticle.useWorldSpace = false;
        for (int i = 0; i < ReticlePoints; i++)
        {
            float a = i * Mathf.PI * 2f / ReticlePoints;
            reticle.SetPosition(i, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * ReticleRadius);
        }
    }

    LineRenderer CreateLine(string name, int points, float width)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(transform);
        LineRenderer lr = go.AddComponent<LineRenderer>();
        lr.positionCount = points;
        lr.startWidth = width;
        lr.endWidth = width;
        lr.material = new Material(Shader.Find("Sprites/Default"));
        lr.startColor = Color.white;
        lr.endColor = Color.white;
        lr.enabled = false;
        return lr;
    }

    // The run ended or we went back to the menu: no web or marker may stay
    // frozen on screen (only Update would have hidden them).
    void OnDisable()
    {
        left.flying = right.flying = false;
        if (left.line != null) left.line.enabled = false;
        if (right.line != null) right.line.enabled = false;
        if (reticle != null) reticle.enabled = false;
    }

    void Update()
    {
        // Mouse (edge-triggered by the API) + virtual hand buttons (edge-detected
        // here). Both fire toward the same aim source, resolved in FindAnchor.
        if (Input.GetMouseButtonDown(0) || (vLeftHand && !prevVLeft)) Fire(left, LeftHand);
        if (Input.GetMouseButtonUp(0) || (!vLeftHand && prevVLeft)) Release(left);
        if (Input.GetMouseButtonDown(1) || (vRightHand && !prevVRight)) Fire(right, RightHand);
        if (Input.GetMouseButtonUp(1) || (!vRightHand && prevVRight)) Release(right);
        prevVLeft = vLeftHand;
        prevVRight = vRightHand;

        Fly(left, LeftHand);
        Fly(right, RightHand);

        var cfg = GameConfig.Current;
        float pullSpeed = cfg.pullSpeed;
        float slackSpeed = cfg.slackSpeed;

        // Reel: keyboard is per-rope (W/S left, Q/E right); the joystick reels
        // BOTH ropes at once, scaled by how far it is pushed.
        if (left.joint != null)
        {
            if (Input.GetKey(KeyCode.W)) Reel(left.joint, -pullSpeed);
            if (Input.GetKey(KeyCode.S)) Reel(left.joint, slackSpeed);
        }
        if (right.joint != null)
        {
            if (Input.GetKey(KeyCode.Q)) Reel(right.joint, -pullSpeed);
            if (Input.GetKey(KeyCode.E)) Reel(right.joint, slackSpeed);
        }
        if (Mathf.Abs(vReel) > 0.05f)
        {
            float delta = vReel > 0f ? -pullSpeed * vReel : slackSpeed * -vReel;
            if (left.joint != null) Reel(left.joint, delta);
            if (right.joint != null) Reel(right.joint, delta);
        }

        if (cfg.cutWebOnObstruction)
        {
            CheckRopeObstruction(left, LeftHand);
            CheckRopeObstruction(right, RightHand);
        }

        UpdateLine(left, LeftHand);
        UpdateLine(right, RightHand);
        UpdateReticle();
    }

    // Snaps a web whose line to the anchor is blocked by geometry.
    void CheckRopeObstruction(Web web, Transform hand)
    {
        if (web.joint == null) return;

        Vector3 origin = Flat(hand.position);
        Vector3 to = Flat(web.joint.connectedAnchor - origin);
        float dist = to.magnitude;
        float ropeClearance = GameConfig.Current.ropeClearance;
        if (dist <= ropeClearance) return;

        // Stop short of the anchor so the surface we're attached to doesn't
        // register as an obstruction.
        if (RaycastWorld(origin, to / dist, dist - ropeClearance, out _))
            Release(web);
    }

    // Nearest hit that is not part of a player. A raised hand sits outside
    // our own capsule, so a plain Raycast can hit ourselves: the web would
    // attach to our own body, or our body would count as blocking the rope.
    // ponytail: RaycastAll allocates per call; switch to RaycastNonAlloc if it shows in the profiler.
    bool RaycastWorld(Vector3 origin, Vector3 dir, float dist, out RaycastHit best)
    {
        best = default;
        bool found = false;
        foreach (RaycastHit h in Physics.RaycastAll(origin, dir, dist))
        {
            // Any player body, ours or the partner's: a web anchor is a fixed
            // world point, so sticking it to a moving partner would leave the
            // rope hanging in mid-air.
            if (h.collider.GetComponentInParent<WebShooterController>() != null) continue;
            if (!found || h.distance < best.distance) { best = h; found = true; }
        }
        return found;
    }

    void FixedUpdate()
    {
        if (rb == null) return;
        Vector3 v = rb.linearVelocity;
        var cfg = GameConfig.Current;

        // Joints only take spring/damper when created, so push them every
        // step or a mid-swing config edit wouldn't be felt until re-attach.
        if (left.joint != null) { left.joint.spring = cfg.spring; left.joint.damper = cfg.damper; }
        if (right.joint != null) { right.joint.spring = cfg.spring; right.joint.damper = cfg.damper; }

        // A / D pump the swing sideways, like kicking your legs on a swing.
        // Optional: toggled in the settings menu.
        bool attached = left.joint != null || right.joint != null;
        if (attached && cfg.swingKeys && SettingsManager.SwingKeysEnabled)
        {
            float lateral = 0f;
            if (Input.GetKey(KeyCode.A)) lateral -= 1f;
            if (Input.GetKey(KeyCode.D)) lateral += 1f;
            if (lateral != 0f)
                rb.AddForce(Vector3.right * lateral * cfg.swingForce, ForceMode.Acceleration);
        }

        // Light drag only while a web is attached: keeps swings lively but
        // stops each pump from stacking onto the last.
        if (attached && cfg.ropeDrag > 0f)
            v -= v * cfg.ropeDrag * Time.fixedDeltaTime;

        // Cap climb separately — this is what stops "hold W and rocket away".
        if (v.y > cfg.maxClimbSpeed) v.y = cfg.maxClimbSpeed;

        // Overall cap (also limits horizontal fling speed).
        float speed = v.magnitude;
        if (speed > cfg.maxSpeed) v *= cfg.maxSpeed / speed;

        rb.linearVelocity = v;
    }

    static Vector3 Flat(Vector3 v) { v.z = 0f; return v; }

    // Where a web fired from this hand right now would land. Used by BOTH the
    // shot and the aim marker, so the marker can never lie.
    // Hand bones sit off the z=0 gameplay plane (sprite layer sorting), so the
    // ray is flattened onto the plane or it passes in front of / behind the
    // platform colliders and never hits.
    bool FindAnchor(Transform hand, out Vector3 anchor)
    {
        anchor = Vector3.zero;
        Vector3 origin = Flat(hand.position);
        Vector3 dir = AimDir(origin);
        if (dir == Vector3.zero) return false;
        if (!RaycastWorld(origin, dir, GameConfig.Current.maxWebRange, out RaycastHit hit)) return false;
        anchor = Flat(hit.point);
        return true;
    }

    void Fire(Web web, Transform hand)
    {
        if (web.joint != null || web.flying) return;
        if (!FindAnchor(hand, out Vector3 anchor)) return;
        web.flying = true;
        web.target = anchor;
        web.reach = 0f;
        web.slack = 1f;
    }

    // Advance a web in flight; it becomes a real rope the moment it lands.
    void Fly(Web web, Transform hand)
    {
        if (!web.flying) return;
        web.reach += GameConfig.Current.webShootSpeed * Time.deltaTime;
        if (web.reach < Vector3.Distance(Flat(hand.position), web.target)) return;

        web.flying = false;
        var cfg = GameConfig.Current;
        web.joint = gameObject.AddComponent<SpringJoint>();
        web.joint.autoConfigureConnectedAnchor = false;
        web.joint.connectedAnchor = web.target;
        web.joint.anchor = Flat(transform.InverseTransformPoint(hand.position));
        web.joint.spring = cfg.spring;
        web.joint.damper = cfg.damper;
        web.joint.maxDistance = Mathf.Max(MinRope, Vector3.Distance(Flat(hand.position), web.target) * 0.9f);
        web.joint.minDistance = MinRope;
    }

    // Button released (or rope cut): drops the rope, or cancels a shot mid-air.
    void Release(Web web)
    {
        web.flying = false;
        if (web.joint == null) return;
        Destroy(web.joint);
        web.joint = null;
    }

    void Reel(SpringJoint joint, float delta)
    {
        joint.maxDistance = Mathf.Clamp(joint.maxDistance + delta * Time.deltaTime, MinRope, GameConfig.Current.maxWebRange);
    }

    // Draws the web hand -> tip. In flight the tip is partway to the target
    // and the strand ripples; once landed the ripple dies out and it is taut.
    void UpdateLine(Web web, Transform hand)
    {
        if (web.joint == null && !web.flying && !web.held) { web.line.enabled = false; return; }
        web.line.enabled = true;

        Vector3 start = hand.position;
        Vector3 end = AnchorOf(web);
        if (web.flying)
        {
            float total = Mathf.Max(0.01f, Vector3.Distance(Flat(start), end));
            end = Vector3.Lerp(start, end, Mathf.Clamp01(web.reach / total));
        }
        else web.slack = Mathf.MoveTowards(web.slack, 0f, Time.deltaTime / 0.2f);

        Vector3 along = end - start;
        Vector3 side = Vector3.Cross(along.normalized, Vector3.forward);
        for (int i = 0; i < LinePoints; i++)
        {
            float u = i / (float)(LinePoints - 1);
            // sin(u*PI) pins both ends; the ripple lives only in the middle.
            float ripple = Mathf.Sin(u * Mathf.PI * 3f - Time.time * 30f) * Mathf.Sin(u * Mathf.PI) * 0.16f * web.slack;
            web.line.SetPosition(i, start + along * u + side * ripple);
        }
    }

    // Ring on the spot the next shot would hit. Hidden when nothing is in
    // range, when no hand is free, or when the controller is off.
    void UpdateReticle()
    {
        Web free = !LeftAttached ? left : !RightAttached ? right : null;
        Camera cam = Camera.main;
        if (free == null || cam == null || !FindAnchor(free == left ? LeftHand : RightHand, out Vector3 anchor))
        {
            reticle.enabled = false;
            return;
        }

        reticle.enabled = true;
        // The anchor is on the z=0 plane, inside the rock's volume. Pull the
        // ring toward the camera so it draws in front, on the same screen spot.
        Transform t = reticle.transform;
        t.position = anchor + (cam.transform.position - anchor).normalized * 4f;
        t.rotation = cam.transform.rotation;
        t.localScale = Vector3.one * (1f + 0.08f * Mathf.Sin(Time.unscaledTime * 6f));
    }

    // Fire direction on the z=0 plane. Touch build uses the joystick heading
    // (no cursor exists); otherwise the mouse. Returns Vector3.zero when there
    // is no usable aim so the caller skips the shot.
    Vector3 AimDir(Vector3 flatOrigin)
    {
        if (vUseVirtual)
        {
            Vector3 d = new Vector3(vAim.x, vAim.y, 0f);
            return d.sqrMagnitude < 0.02f ? Vector3.zero : d.normalized;
        }
        Vector3 dir = Flat(MouseWorldPoint() - flatOrigin);
        return dir.sqrMagnitude < 0.001f ? Vector3.zero : dir.normalized;
    }

    Vector3 MouseWorldPoint()
    {
        // Project the mouse ray onto the gameplay plane (z = 0).
        Camera cam = Camera.main;
        if (cam == null) return transform.position;
        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        Plane plane = new Plane(Vector3.forward, Vector3.zero);
        float dist;
        if (plane.Raycast(ray, out dist)) return ray.GetPoint(dist);
        return transform.position;
    }
}
