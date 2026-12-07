using Unity.Netcode;
using UnityEngine;

// The rope between the two players. Each machine simulates only its own body
// and pulls it toward where the partner appears to be (their smoothed network
// copy, nudged ahead along their velocity). The pull is a soft capped spring,
// not a hard limit: two machines never agree exactly on the distance, and a
// hard limit would turn that disagreement into jitter.
public class PlayerTether : NetworkBehaviour
{
    // A brick cut the rope: no line and no pull for the rest of the run.
    public static bool Cut;

    LineRenderer line;
    Rigidbody rb;
    Transform other;
    Vector3 otherLast, otherVel;
    float reach; // 0..1: the rope shoots across to the partner instead of popping in

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
    }

    public override void OnNetworkSpawn()
    {
        Cut = false;
        // Only the lower client id draws the rope so it isn't rendered twice.
        if (OwnerClientId == LowestPlayerId())
        {
            line = new GameObject("TetherLine").AddComponent<LineRenderer>();
            line.transform.SetParent(transform);
            line.positionCount = 2;
            line.startWidth = 0.08f;
            line.endWidth = 0.08f;
            line.material = new Material(Shader.Find("Sprites/Default"));
            line.startColor = new Color(1f, 0.85f, 0.3f);
            line.endColor = new Color(1f, 0.85f, 0.3f);
            line.enabled = false;
        }
    }

    ulong LowestPlayerId()
    {
        ulong lowest = ulong.MaxValue;
        foreach (var p in FindObjectsByType<PlayerTether>())
            if (p.OwnerClientId < lowest) lowest = p.OwnerClientId;
        return lowest;
    }

    void FindOther()
    {
        other = null;
        foreach (var p in FindObjectsByType<PlayerTether>())
            if (p != this) { other = p.transform; otherLast = other.position; otherVel = Vector3.zero; break; }
    }

    void Update()
    {
        if (other == null) FindOther();
        if (line == null) return;
        if (other == null || Cut) { line.enabled = false; return; }
        line.enabled = true;
        reach = Mathf.MoveTowards(reach, 1f, Time.deltaTime / 1.2f);
        Vector3 from = transform.position + Vector3.up * 0.9f;
        Vector3 to = other.position + Vector3.up * 0.9f;
        line.SetPosition(0, from);
        line.SetPosition(1, Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, reach)));
    }

    void FixedUpdate()
    {
        // Force only on the body this client owns and simulates.
        if (!IsOwner || other == null || Cut || rb == null || rb.isKinematic) return;
        var cfg = GameConfig.Current;

        // The partner's copy has no physics here, so its speed is measured.
        otherVel = Vector3.Lerp(otherVel, (other.position - otherLast) / Time.fixedDeltaTime, 0.2f);
        otherLast = other.position;

        Vector3 toOther = other.position + otherVel * cfg.tetherLookahead - transform.position;
        toOther.z = 0f;
        float dist = toOther.magnitude;
        float stretch = dist - cfg.tetherRestLength;
        if (stretch <= 0f || dist < 0.001f) return;

        Vector3 dir = toOther / dist;
        float apart = Vector3.Dot(rb.linearVelocity - otherVel, -dir); // > 0 while moving apart
        float pull = stretch * cfg.tetherPullStrength + Mathf.Max(0f, apart) * cfg.tetherDamping;
        rb.AddForce(dir * Mathf.Min(pull, cfg.tetherMaxForce), ForceMode.Acceleration);
    }
}
