using UnityEngine;

// Procedural swing juice for the stickman: aims each arm at its active web
// anchor and leans the body by swing velocity. Runs in LateUpdate so it
// wins over the Animator's idle pose.
//
// IMPORTANT: the Animator rewrites these bones to the idle pose every frame
// BEFORE this runs. So we keep our own smoothed rotation in a field and set
// the bone from that — never Slerp FROM bone.rotation, or the Animator's
// reset each frame creates a tug-of-war (visible flicker + arm never aims).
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
    public Vector3 armAimOffset = new Vector3(90f, 0f, 0f);
    [Range(1f, 30f)] public float armAimLerp = 15f;

    [Header("Body lean")]
    public float leanPerSpeed = 3f;
    public float maxLean = 30f;
    [Range(1f, 30f)] public float leanLerp = 8f;

    Quaternion leftAim, rightAim;
    bool leftInit, rightInit;
    Quaternion bodyBaseLocalRot;
    float currentLean;

    void Awake()
    {
        if (controller == null) controller = GetComponent<WebShooterController>();
        if (bodyVisual != null) bodyBaseLocalRot = bodyVisual.localRotation;
    }

    void LateUpdate()
    {
        if (controller == null) return;
        AimArm(leftArm, controller.LeftAttached, controller.LeftAnchor, ref leftAim, ref leftInit);
        AimArm(rightArm, controller.RightAttached, controller.RightAnchor, ref rightAim, ref rightInit);
        LeanBody();
    }

    void AimArm(Transform arm, bool attached, Vector3 anchor, ref Quaternion aim, ref bool init)
    {
        if (arm == null) return;

        if (!attached)
        {
            // Follow the Animator pose while detached, so the next attach
            // starts from wherever the idle arm currently is.
            aim = arm.rotation;
            init = false;
            return;
        }

        Vector3 dir = anchor - arm.position;
        dir.z = 0f;
        if (dir.sqrMagnitude < 0.0001f) return;

        Quaternion target = Quaternion.LookRotation(dir, Vector3.up) * Quaternion.Euler(armAimOffset);
        if (!init) { aim = target; init = true; }          // snap on first frame of attach
        else aim = Quaternion.Slerp(aim, target, armAimLerp * Time.deltaTime);

        arm.rotation = aim; // drive bone from our stored rotation, not from the reset pose
    }

    void LeanBody()
    {
        if (bodyVisual == null) return;
        float vx = controller.Velocity.x;
        float targetLean = Mathf.Clamp(-vx * leanPerSpeed, -maxLean, maxLean);
        currentLean = Mathf.Lerp(currentLean, targetLean, leanLerp * Time.deltaTime);
        bodyVisual.localRotation = bodyBaseLocalRot * Quaternion.Euler(0f, 0f, currentLean);
    }
}
