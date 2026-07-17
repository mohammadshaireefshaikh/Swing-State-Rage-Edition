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

    Rigidbody rb;
    SpringJoint leftJoint;
    SpringJoint rightJoint;
    LineRenderer leftLine;
    LineRenderer rightLine;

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
        if (Input.GetMouseButtonDown(0)) TryAttach(ref leftJoint, leftHand != null ? leftHand : transform);
        if (Input.GetMouseButtonUp(0)) Detach(ref leftJoint);
        if (Input.GetMouseButtonDown(1)) TryAttach(ref rightJoint, rightHand != null ? rightHand : transform);
        if (Input.GetMouseButtonUp(1)) Detach(ref rightJoint);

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

        UpdateLine(leftLine, leftHand != null ? leftHand : transform, leftJoint);
        UpdateLine(rightLine, rightHand != null ? rightHand : transform, rightJoint);
    }

    void TryAttach(ref SpringJoint joint, Transform hand)
    {
        if (joint != null) return;
        Vector3 target = MouseWorldPoint();
        // Hand bones sit off the z=0 gameplay plane (sprite layer sorting),
        // so the ray must be flattened onto the plane or it passes in front
        // of / behind the platform colliders and never hits.
        Vector3 origin = hand.position;
        origin.z = 0f;
        Vector3 dir = (target - origin);
        dir.z = 0f;
        if (dir.sqrMagnitude < 0.001f) return;
        dir.Normalize();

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
            joint.maxDistance = Vector3.Distance(origin, anchorPoint) * 0.9f;
            joint.minDistance = 0.5f;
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
        joint.maxDistance = Mathf.Clamp(joint.maxDistance + delta * Time.deltaTime, 1f, maxWebRange);
    }

    void UpdateLine(LineRenderer line, Transform hand, SpringJoint joint)
    {
        if (joint == null) { line.enabled = false; return; }
        line.enabled = true;
        line.SetPosition(0, hand.position);
        line.SetPosition(1, joint.connectedAnchor);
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
