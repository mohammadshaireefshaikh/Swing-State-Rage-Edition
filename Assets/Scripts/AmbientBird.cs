using UnityEngine;

// Decorative background bird. Has no collider and cannot hurt the player —
// the lethal ones are the separate Bird component. Purely atmosphere.
public class AmbientBird : MonoBehaviour
{
    public Transform leftWing;
    public Transform rightWing;
    public float flapSpeed = 9f;
    public float flapAngle = 26f;

    Vector3 velocity;
    float life, maxLife, phase;

    public void Launch(Vector3 pos, Vector3 vel, float lifetime)
    {
        transform.position = pos;
        velocity = vel;
        maxLife = lifetime;
        life = 0f;
        phase = Random.Range(0f, 10f);
        transform.rotation = Quaternion.Euler(0f, vel.x > 0f ? 0f : 180f, 0f);
        gameObject.SetActive(true);
    }

    void Update()
    {
        transform.position += velocity * Time.deltaTime;

        float flap = Mathf.Sin((Time.time + phase) * flapSpeed) * flapAngle;
        if (leftWing != null) leftWing.localRotation = Quaternion.Euler(0f, 0f, flap);
        if (rightWing != null) rightWing.localRotation = Quaternion.Euler(0f, 0f, -flap);

        life += Time.deltaTime;
        if (life > maxLife) gameObject.SetActive(false);
    }
}
