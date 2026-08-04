using UnityEngine;

// A bird hazard that flies horizontally across the play space. Touching the
// player ends the run. Pooled and launched by HazardSpawner.
public class Bird : MonoBehaviour
{
    public float speed = 6f;
    public float flapSpeed = 12f;
    public float flapAngle = 35f;
    public float bobAmount = 0.35f;
    public Transform leftWing;
    public Transform rightWing;

    Vector3 dir;
    float despawnX;
    float baseY;
    float phase;
    HazardSpawner owner;

    public void Launch(HazardSpawner spawner, Vector3 position, float travelDir, float moveSpeed)
    {
        owner = spawner;
        transform.position = position;
        baseY = position.y;
        dir = new Vector3(Mathf.Sign(travelDir), 0f, 0f);
        speed = moveSpeed;
        phase = Random.Range(0f, 10f);
        // Face the direction of travel.
        transform.rotation = Quaternion.Euler(0f, dir.x > 0f ? 0f : 180f, 0f);
        despawnX = position.x + dir.x * 70f;
        gameObject.SetActive(true);
    }

    void Update()
    {
        // Fly across with a gentle sine bob so it doesn't read as a straight line.
        Vector3 p = transform.position + dir * speed * Time.deltaTime;
        p.y = baseY + Mathf.Sin((Time.time + phase) * 1.8f) * bobAmount;
        transform.position = p;

        float flap = Mathf.Sin((Time.time + phase) * flapSpeed) * flapAngle;
        if (leftWing != null) leftWing.localRotation = Quaternion.Euler(0f, 0f, flap);
        if (rightWing != null) rightWing.localRotation = Quaternion.Euler(0f, 0f, -flap);

        if ((dir.x > 0f && transform.position.x > despawnX) ||
            (dir.x < 0f && transform.position.x < despawnX))
            Despawn();
    }

    void OnTriggerEnter(Collider other)
    {
        // Only the local player's own rules component reacts, so a remote
        // player's body can't end your run.
        var rules = other.GetComponentInParent<DemoGameManager>();
        if (rules != null && rules.enabled) rules.Kill();
    }

    public void Despawn()
    {
        gameObject.SetActive(false);
        if (owner != null) owner.Recycle(this);
    }
}
