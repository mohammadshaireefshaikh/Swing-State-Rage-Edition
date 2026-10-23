using UnityEngine;

// Dual-hand web-shooter movement. LMB/RMB fire webs from left/right hand
// toward the mouse cursor. W/S reel or slack the left web, Q/E the right.
// 3D physics constrained to the XY plane for 2.5D gameplay.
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

    Rigidbody rb;
    SpringJoint leftJoint;
    SpringJoint rightJoint;
    LineRenderer leftLine;
    LineRenderer rightLine;

    // Read-only state for visuals (arm aiming, body lean).
    // --- Virtual input from on-screen touch controls (TouchControls) ---
    // ORed with keyboard/mouse so both paths stay live and neither knows about
    // the other. All ignored until vUseVirtual is set true.
    [HideInInspector] public bool vUseVirtual;
    [HideInInspector] public Vector2 vAim;      // joystick heading, used as fire aim
    [HideInInspector] public bool vLeftHand;    // press-and-hold = web attached
    [HideInInspector] public bool vRightHand;
    [HideInInspector] public float vReel;       // +1 reel in, -1 slack, applies to BOTH ropes
    bool prevVLeft, prevVRight;                  // edge detection for attach/detach

    public bool LeftAttached => leftJoint != null;
    public bool RightAttached => rightJoint != null;
    public Vector3 LeftAnchor => leftJoint != null ? leftJoint.connectedAnchor : Vector3.zero;
    public Vector3 RightAnchor => rightJoint != null ? rightJoint.connectedAnchor : Vector3.zero;
    public Vector3 Velocity => rb != null ? rb.linearVelocity : Vector3.zero;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.constraints = RigidbodyConstraints.FreezePositionZ | RigidbodyConstraints.FreezeRotation;
        leftLine = CreateLine("LeftWebLine");
        rightLine = CreateLine("RightWebLine");
    }

    LineRenderer CreateLine(string name)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(transform);
        LineRenderer lr = go.AddComponent<LineRenderer>();
        lr.positionCount = 2;
        lr.startWidth = 0.06f;
        lr.endWidth = 0.06f;
        lr.material = new Material(Shader.Find("Sprites/Default"));
        lr.startColor = Color.white;
        lr.endColor = Color.white;
        lr.enabled = false;
        return lr;
    }

    void Update()
    {
        // Mouse (edge-triggered by the API) + virtual hand buttons (edge-detected
        // here). Both fire toward the same aim source, resolved in TryAttach.
        if (Input.GetMouseButtonDown(0) || (vLeftHand && !prevVLeft))
            TryAttach(ref leftJoint, leftHand != null ? leftHand : transform);
        if (Input.GetMouseButtonUp(0) || (!vLeftHand && prevVLeft))
            Detach(ref leftJoint);
        if (Input.GetMouseButtonDown(1) || (vRightHand && !prevVRight))
            TryAttach(ref rightJoint, rightHand != null ? rightHand : transform);
        if (Input.GetMouseButtonUp(1) || (!vRightHand && prevVRight))
            Detach(ref rightJoint);
        prevVLeft = vLeftHand;
        prevVRight = vRightHand;

        var cfg = GameConfig.Current;
        float pullSpeed = cfg.pullSpeed;
        float slackSpeed = cfg.slackSpeed;

        // Reel: keyboard is per-rope (W/S left, Q/E right); the joystick reels
        // BOTH ropes at once, scaled by how far it is pushed.
        if (leftJoint != null)
        {
            if (Input.GetKey(KeyCode.W)) Reel(leftJoint, -pullSpeed);
            if (Input.GetKey(KeyCode.S)) Reel(leftJoint, slackSpeed);
        }
        if (rightJoint != null)
        {
            if (Input.GetKey(KeyCode.Q)) Reel(rightJoint, -pullSpeed);
            if (Input.GetKey(KeyCode.E)) Reel(rightJoint, slackSpeed);
        }
        if (Mathf.Abs(vReel) > 0.05f)
        {
            float delta = vReel > 0f ? -pullSpeed * vReel : slackSpeed * -vReel;
            if (leftJoint != null) Reel(leftJoint, delta);
            if (rightJoint != null) Reel(rightJoint, delta);
        }

        if (cfg.cutWebOnObstruction)
        {
            CheckRopeObstruction(ref leftJoint, leftHand != null ? leftHand : transform);
            CheckRopeObstruction(ref rightJoint, rightHand != null ? rightHand : transform);
        }

        UpdateLine(leftLine, leftHand != null ? leftHand : transform, leftJoint);
        UpdateLine(rightLine, rightHand != null ? rightHand : transform, rightJoint);
    }

    // Snaps a web whose line to the anchor is blocked by geometry.
    void CheckRopeObstruction(ref SpringJoint joint, Transform hand)
    {
        if (joint == null) return;

        Vector3 origin = hand.position;
        origin.z = 0f;
        Vector3 to = joint.connectedAnchor - origin;
        to.z = 0f;
        float dist = to.magnitude;
        float ropeClearance = GameConfig.Current.ropeClearance;
        if (dist <= ropeClearance) return;

        // Stop short of the anchor so the surface we're attached to doesn't
        // register as an obstruction.
        if (Physics.Raycast(origin, to / dist, dist - ropeClearance))
            Detach(ref joint);
    }

    void FixedUpdate()
    {
        if (rb == null) return;
        Vector3 v = rb.linearVelocity;
        var cfg = GameConfig.Current;

        // Joints only take spring/damper when created, so push them every
        // step or a mid-swing config edit wouldn't be felt until re-attach.
        if (leftJoint != null) { leftJoint.spring = cfg.spring; leftJoint.damper = cfg.damper; }
        if (rightJoint != null) { rightJoint.spring = cfg.spring; rightJoint.damper = cfg.damper; }

        // A / D pump the swing sideways, like kicking your legs on a swing.
        // Optional: toggled in the settings menu.
        bool attached = leftJoint != null || rightJoint != null;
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

    void TryAttach(ref SpringJoint joint, Transform hand)
    {
        if (joint != null) return;
        // Hand bones sit off the z=0 gameplay plane (sprite layer sorting),
        // so the ray must be flattened onto the plane or it passes in front
        // of / behind the platform colliders and never hits.
        Vector3 origin = hand.position;
        origin.z = 0f;
        Vector3 dir = AimDir(origin);
        if (dir == Vector3.zero) return;

        var cfg = GameConfig.Current;
        RaycastHit hit;
        if (Physics.Raycast(origin, dir, out hit, cfg.maxWebRange))
        {
            Vector3 anchorPoint = hit.point;
            anchorPoint.z = 0f;
            joint = gameObject.AddComponent<SpringJoint>();
            joint.autoConfigureConnectedAnchor = false;
            joint.connectedAnchor = anchorPoint;
            Vector3 localHand = transform.InverseTransformPoint(hand.position);
            localHand.z = 0f;
            joint.anchor = localHand;
            joint.spring = cfg.spring;
            joint.damper = cfg.damper;
            joint.maxDistance = Mathf.Max(MinRope, Vector3.Distance(origin, anchorPoint) * 0.9f);
            joint.minDistance = MinRope;
        }
    }

    void Detach(ref SpringJoint joint)
    {
        if (joint == null) return;
        Destroy(joint);
        joint = null;
    }

    void Reel(SpringJoint joint, float delta)
    {
        joint.maxDistance = Mathf.Clamp(joint.maxDistance + delta * Time.deltaTime, MinRope, GameConfig.Current.maxWebRange);
    }

    void UpdateLine(LineRenderer line, Transform hand, SpringJoint joint)
    {
        if (joint == null) { line.enabled = false; return; }
        line.enabled = true;
        line.SetPosition(0, hand.position);
        line.SetPosition(1, joint.connectedAnchor);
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
        Vector3 dir = MouseWorldPoint() - flatOrigin;
        dir.z = 0f;
        return dir.sqrMagnitude < 0.001f ? Vector3.zero : dir.normalized;
    }

    Vector3 MouseWorldPoint()
    {
        // Project the mouse ray onto the gameplay plane (z = 0).
        Ray ray = Camera.main.ScreenPointToRay(Input.mousePosition);
        Plane plane = new Plane(Vector3.forward, Vector3.zero);
        float dist;
        if (plane.Raycast(ray, out dist)) return ray.GetPoint(dist);
        return transform.position;
    }
}
