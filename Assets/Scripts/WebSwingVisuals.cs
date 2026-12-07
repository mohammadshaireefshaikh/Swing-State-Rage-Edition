using UnityEngine;

// Procedural swing juice for the stickman: aims each arm at its active web
// anchor and leans the body by swing velocity. Runs in LateUpdate so it
// wins over the Animator's idle pose.
//
// IMPORTANT: the Animator rewrites these bones to the clip pose every frame
// BEFORE this runs, so every correction here is recomputed from that fresh
// pose each frame. Never smooth FROM last frame's bone.rotation: the
// Animator's reset creates a tug-of-war (flicker, arm never aims).
//
// Attach to the player (with WebShooterController). Wire arm bones + body.
[DefaultExecutionOrder(1000)] // after Animator
public class WebSwingVisuals : MonoBehaviour
{
    [Header("Refs")]
    public WebShooterController controller;
    public Transform leftArm;
    public Transform rightArm;
    public Transform bodyVisual;

    [Header("Arm aim")]
    public Vector3 armAimOffset = new Vector3(90f, 0f, 0f); // fallback only, when no hand bone is wired

    [Header("Body lean")]
    public float leanPerSpeed = 3f;
    public float maxLean = 30f;
    [Range(1f, 30f)] public float leanLerp = 8f;

    [Header("Animation (state names in Stickman_Controler)")]
    public float fallYellSpeed = 8f;   // falling faster than this with no web = panic
    public float idleBelowSpeed = 3f;  // touching ground and slower than this = idle
    public float animBlend = 0.15f;

    Quaternion bodyBaseLocalRot;
    float currentLean;
    [Range(0f, 90f)] public float faceTurn = 70f; // how far the body turns side-on while running

    Animator animator;
    string currentState;
    Transform hips;
    float facing = 1f, currentYaw, leanAxisSign = 1f;
    Vector3 lastPos, remoteVel;
    Vector3 Vel => controller.enabled ? controller.Velocity : remoteVel;

    void Awake()
    {
        if (controller == null) controller = GetComponent<WebShooterController>();
        if (bodyVisual != null)
        {
            bodyBaseLocalRot = bodyVisual.localRotation;
            // Which way the bone's own Z points in the world, so the lean keeps its old direction.
            leanAxisSign = Vector3.Dot(bodyVisual.forward, Vector3.forward) < 0f ? -1f : 1f;
        }
        animator = GetComponent<Animator>();
        if (animator != null && animator.isHuman) hips = animator.GetBoneTransform(HumanBodyBones.Hips);
    }

    void Update()
    {
        if (controller == null) return;
        // A co-op partner's copy has no physics (kinematic, controller off), so
        // its Rigidbody velocity is always zero: measure it from the movement.
        if (!controller.enabled && Time.deltaTime > 0f)
            remoteVel = Vector3.Lerp(remoteVel, (transform.position - lastPos) / Time.deltaTime, 0.3f);
        lastPos = transform.position;
        if (animator == null) return;
        Vector3 v = Vel;
        // Feet probe: starts inside our own capsule, so it never hits ourselves.
        bool touching = Physics.SphereCast(transform.position + Vector3.up * 0.5f, 0.3f, Vector3.down,
            out _, 0.35f, ~0, QueryTriggerInteraction.Ignore);

        string next;
        float speed = 1f;
        if (touching && v.magnitude < idleBelowSpeed) next = "Idle";
        else if (touching)
        {
            // Legs run only on a platform, faster with speed. Never mid-swing.
            next = "Run";
            speed = Mathf.Lerp(0.7f, 1.4f, v.magnitude / GameConfig.Current.maxSpeed);
        }
        else if (controller.LeftAttached || controller.RightAttached) next = "Jumping Up"; // hanging on a web
        else if (v.y < -fallYellSpeed) next = "Yelling";
        else next = "Jumping Up";

        animator.speed = speed;
        if (next == currentState) return; // crossfade only on change, or the blend restarts every frame
        currentState = next;
        // Jumping Up opens with a ground crouch; skip it, we are already airborne.
        animator.CrossFadeInFixedTime(next, animBlend, 0, next == "Jumping Up" ? 0.5f : 0f);
    }

    void LateUpdate()
    {
        if (controller == null) return;
        // Order matters: whole-body turn, then lean, then arms last so they
        // end up exactly on the web whatever the body is doing.
        FaceTravel();
        LeanBody();
        AimArm(leftArm, controller.leftHand, controller.LeftAttached, controller.LeftAnchor);
        AimArm(rightArm, controller.rightHand, controller.RightAttached, controller.RightAnchor);
    }

    // The model faces the camera, which hides a run cycle (legs swing toward
    // the lens). While running/swinging, turn the skeleton to face the way it
    // is travelling. Visual only: rotates the hips bone, not the Rigidbody.
    void FaceTravel()
    {
        if (hips == null) return;
        float vx = Vel.x;
        if (Mathf.Abs(vx) > 1f) facing = Mathf.Sign(vx);
        float target = currentState == "Run" ? facing * faceTurn : 0f;
        currentYaw = Mathf.Lerp(currentYaw, target, leanLerp * Time.deltaTime);
        hips.rotation = Quaternion.AngleAxis(currentYaw, Vector3.up) * hips.rotation;
    }

    void AimArm(Transform arm, Transform hand, bool attached, Vector3 anchor)
    {
        if (arm == null || !attached) return; // detached: leave the Animator pose alone

        Vector3 dir = anchor - arm.position;
        dir.z = 0f;
        if (dir.sqrMagnitude < 0.0001f) return;

        // Straighten the elbow, then swing the whole arm so shoulder -> hand
        // lies exactly along shoulder -> anchor. Measuring the real hand
        // direction (instead of a fixed bone-axis offset) keeps it exact for
        // any clip and any body turn.
        if (arm.childCount > 0) arm.GetChild(0).localRotation = Quaternion.identity;
        Vector3 cur = hand != null ? hand.position - arm.position : Vector3.zero;
        // No smoothing: any lag here shows as the arm pointing off the web
        // (measured ~10 degrees mid-swing with the old Slerp).
        arm.rotation = cur.sqrMagnitude > 0.0001f
            ? Quaternion.FromToRotation(cur, dir) * arm.rotation
            : Quaternion.LookRotation(dir, Vector3.up) * Quaternion.Euler(armAimOffset);
    }

    void LeanBody()
    {
        if (bodyVisual == null) return;
        float vx = Vel.x;
        float targetLean = Mathf.Clamp(-vx * leanPerSpeed, -maxLean, maxLean);
        currentLean = Mathf.Lerp(currentLean, targetLean, leanLerp * Time.deltaTime);
        // Lean about the world depth axis so it still tilts in the screen
        // plane once FaceTravel has turned the body side-on.
        bodyVisual.localRotation = bodyBaseLocalRot;
        bodyVisual.rotation = Quaternion.AngleAxis(currentLean * leanAxisSign, Vector3.forward) * bodyVisual.rotation;
    }
}
