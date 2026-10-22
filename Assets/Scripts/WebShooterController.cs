using UnityEngine;

// Dual-hand web-shooter movement. LMB/RMB fire webs from left/right hand
// toward the mouse cursor. W/S reel or slack the left web, Q/E the right.
// 3D physics constrained to the XY plane for 2.5D gameplay.
public class WebShooterController : MonoBehaviour
{
    public Transform leftHand;
    public Transform rightHand;

    public float maxWebRange = 15f;
    public float pullSpeed = 6f;
    public float slackSpeed = 6f;
    public float spring = 60f;
    public float damper = 8f;

    [Header("Feature toggles")]
    [Tooltip("Web snaps if rock comes between your hand and the anchor.")]
    public bool cutWebOnObstruction = true;
    [Tooltip("Stop reeling before the body is winched into the rock face.")]
    public bool keepRopeDistance = true;
    [Tooltip("A / D pump the swing sideways. The Settings menu can also disable this.")]
    public bool swingKeys = true;

    [Header("Rope realism")]
    public float ropeClearance = 0.5f; // obstruction check stops short of the anchor
    public float minRopeLength = 2f;   // used when Keep Rope Distance is on

    [Header("Swing input (A / D)")]
    public float swingForce = 14f;

    // Shortest allowed rope. Falls back to a token gap when the clearance
    // feature is switched off, so the joint still can't collapse to zero.
    float MinRope { get { return keepRopeDistance ? minRopeLength : 0.5f; } }

    [Header("Speed limits")]
    // Reeling pumps energy into the pendulum on every swing. With nothing to
    // bleed it off the player accelerates without bound, so these cap it.
    public float maxSpeed = 18f;       // overall speed cap
    public float maxClimbSpeed = 11f;  // separate, tighter cap on upward speed
    public float ropeDrag = 0.4f;      // energy bled off per second while attached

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

        if (cutWebOnObstruction)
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

        // A / D pump the swing sideways, like kicking your legs on a swing.
        // Optional: toggled in the settings menu.
        bool attached = leftJoint != null || rightJoint != null;
        if (attached && swingKeys && SettingsManager.SwingKeysEnabled)
        {
            float lateral = 0f;
            if (Input.GetKey(KeyCode.A)) lateral -= 1f;
            if (Input.GetKey(KeyCode.D)) lateral += 1f;
            if (lateral != 0f)
                rb.AddForce(Vector3.right * lateral * swingForce, ForceMode.Acceleration);
        }

        // Light drag only while a web is attached: keeps swings lively but
        // stops each pump from stacking onto the last.
        if (attached && ropeDrag > 0f)
            v -= v * ropeDrag * Time.fixedDeltaTime;

        // Cap climb separately — this is what stops "hold W and rocket away".
        if (v.y > maxClimbSpeed) v.y = maxClimbSpeed;

        // Overall cap (also limits horizontal fling speed).
        float speed = v.magnitude;
        if (speed > maxSpeed) v *= maxSpeed / speed;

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

        RaycastHit hit;
        if (Physics.Raycast(origin, dir, out hit, maxWebRange))
        {
            Vector3 anchorPoint = hit.point;
            anchorPoint.z = 0f;
            joint = gameObject.AddComponent<SpringJoint>();
            joint.autoConfigureConnectedAnchor = false;
            joint.connectedAnchor = anchorPoint;
            Vector3 localHand = transform.InverseTransformPoint(hand.position);
            localHand.z = 0f;
            joint.anchor = localHand;
            joint.spring = spring;
            joint.damper = damper;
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
        joint.maxDistance = Mathf.Clamp(joint.maxDistance + delta * Time.deltaTime, MinRope, maxWebRange);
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
