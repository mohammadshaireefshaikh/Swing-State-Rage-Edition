using UnityEngine;

// Handles checkpoint saving, fall respawn, and goal detection for the demo.
// Attach to the player. Checkpoints, FallZone and Goal are trigger volumes
// identified by tag.
public class DemoGameManager : MonoBehaviour
{
    Vector3 respawnPoint;
    Rigidbody rb;

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        respawnPoint = transform.position;
    }

    void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Checkpoint"))
        {
            respawnPoint = other.transform.position;
        }
        else if (other.CompareTag("FallZone"))
        {
            Respawn();
        }
        else if (other.CompareTag("Goal"))
        {
            Debug.Log("GOAL REACHED! Demo complete.");
            Respawn();
        }
    }

    void Respawn()
    {
        foreach (SpringJoint j in GetComponents<SpringJoint>()) Destroy(j);
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        transform.position = respawnPoint;
    }
}
