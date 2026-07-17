using Unity.Netcode;
using UnityEngine;

// The "joined string" between the two players. Draws a rope line between
// both networked players and pulls the LOCAL player back when the rope is
// stretched past tetherLength. Each client only applies force to its own
// body (owner-authoritative physics), so both feel the tug.
public class PlayerTether : NetworkBehaviour
{
    public float tetherLength = 12f;
    public float pullStrength = 30f;

    LineRenderer line;
    Rigidbody rb;
    Transform other;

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
                line.SetPosition(0, transform.position + Vector3.up * 0.9f);
                line.SetPosition(1, other.position + Vector3.up * 0.9f);
            }
        }
    }

    void FixedUpdate()
    {
        // Force only on the body this client owns and simulates.
        if (!IsOwner || other == null || rb == null || rb.isKinematic) return;

        Vector3 toOther = other.position - transform.position;
        toOther.z = 0f;
        float stretch = toOther.magnitude - tetherLength;
        if (stretch > 0f)
            rb.AddForce(toOther.normalized * stretch * pullStrength);
    }
}
