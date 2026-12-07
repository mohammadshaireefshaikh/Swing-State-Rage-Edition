using Unity.Netcode;
using UnityEngine;

// The "joined string" between the two players. Draws a rope line between
// both networked players and pulls the LOCAL player back when the rope is
// stretched past GameConfig.tetherRestLength. Each client only applies force
// to its own body (owner-authoritative physics), so both feel the tug.
public class PlayerTether : NetworkBehaviour
{
    LineRenderer line;
    Rigidbody rb;
    Transform other;
    float reach; // 0..1: the rope shoots across to the partner instead of popping in

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
    }

    public override void OnNetworkSpawn()
    {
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
            if (p != this) { other = p.transform; break; }
    }

    void Update()
    {
        if (other == null) FindOther();
        if (line != null)
        {
            if (other == null) { line.enabled = false; }
            else
            {
                line.enabled = true;
                reach = Mathf.MoveTowards(reach, 1f, Time.deltaTime / 1.2f);
                Vector3 from = transform.position + Vector3.up * 0.9f;
                Vector3 to = other.position + Vector3.up * 0.9f;
                line.SetPosition(0, from);
                line.SetPosition(1, Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, reach)));
            }
        }
    }

    void FixedUpdate()
    {
        // Force only on the body this client owns and simulates.
        if (!IsOwner || other == null || rb == null || rb.isKinematic) return;

        Vector3 toOther = other.position - transform.position;
        toOther.z = 0f;
        float dist = toOther.magnitude;
        if (dist < 0.001f) return;
        Vector3 dirToOther = toOther / dist;
        var cfg = GameConfig.Current;

        // Soft zone: rope is taut, spring pulls you back toward your partner.
        float stretch = dist - cfg.tetherRestLength;
        if (stretch > 0f)
            rb.AddForce(dirToOther * stretch * cfg.tetherPullStrength);

        // Hard cap: rope cannot stretch past tetherMaxLength. Snap the position
        // back onto the limit and kill only the outward part of the velocity so
        // motion along the rope arc still feels smooth.
        if (dist > cfg.tetherMaxLength)
        {
            transform.position += dirToOther * (dist - cfg.tetherMaxLength);
            float outward = Vector3.Dot(rb.linearVelocity, -dirToOther);
            if (outward > 0f) rb.linearVelocity += dirToOther * outward;
        }
    }
}
