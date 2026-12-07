using UnityEngine;

// One camera rule for the whole game: aim at the midpoint between the two
// players and pull back until both fit. With one player, aim at that player.
public class CameraFollow : MonoBehaviour
{
    public Transform target;
    public Vector3 offset = new Vector3(0f, 1.5f, -12f);
    public float smoothTime = 0.25f;

    Vector3 velocity;
    static float shake;

    // Brick hits and the chest slam. Ignored with reduced motion on.
    public static void Shake(float amount)
    {
        if (!ProfileManager.Profile.reducedMotion) shake = Mathf.Max(shake, amount);
    }

    // Where the camera wants to be right now. GameFlow blends toward this
    // during the intro, so the hand-over to LateUpdate has no jump.
    public Vector3 Desired()
    {
        Vector3 focus = target.position;
        float back = 0f;
        Transform other = NetworkPlayerSetup.Remote;
        if (other != null && other != target)
        {
            focus = (focus + other.position) * 0.5f;
            // ponytail: linear pull-back past 6 units apart; the rope keeps the pair far closer than that.
            back = Mathf.Max(0f, Vector3.Distance(target.position, other.position) - 6f);
        }
        Vector3 desired = focus + offset;
        desired.z = offset.z - back;
        return desired;
    }

    void LateUpdate()
    {
        if (target == null) return;
        transform.position = Vector3.SmoothDamp(transform.position, Desired(), ref velocity, smoothTime);
        if (shake > 0.001f)
        {
            transform.position += (Vector3)Random.insideUnitCircle * shake;
            shake = Mathf.MoveTowards(shake, 0f, Time.unscaledDeltaTime * 2.5f);
        }
    }
}
