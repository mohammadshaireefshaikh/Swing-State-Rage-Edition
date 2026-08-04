using System.Collections.Generic;
using UnityEngine;

// Sends decorative bird flocks across the sky behind the play plane. Birds are
// spawned at depth (positive Z) so they read as scenery and never collide with
// the player or the webs.
public class AmbientFlockSpawner : MonoBehaviour
{
    public Transform player;
    public GameObject birdPrefab;

    [Header("Timing")]
    public float minInterval = 6f;
    public float maxInterval = 14f;

    [Header("Flock")]
    public int minBirds = 3;
    public int maxBirds = 7;
    public float spacing = 1.6f;   // gap between birds in the V

    [Header("Placement")]
    public float depthMin = 16f;   // how far behind the play plane
    public float depthMax = 42f;
    public float heightOffset = 14f;
    public float heightSpread = 16f;
    public float speedMin = 3.5f;
    public float speedMax = 7f;
    public float travelDistance = 90f;

    float timer;
    readonly List<AmbientBird> pool = new List<AmbientBird>();

    void Start()
    {
        if (player == null)
        {
            var w = Object.FindFirstObjectByType<WebShooterController>();
            if (w != null) player = w.transform;
        }
        timer = Random.Range(1f, 3f);
    }

    void Update()
    {
        if (player == null || birdPrefab == null) return;

        timer -= Time.deltaTime;
        if (timer > 0f) return;
        timer = Random.Range(minInterval, maxInterval);
        SpawnFlock();
    }

    void SpawnFlock()
    {
        int count = Random.Range(minBirds, maxBirds + 1);
        float side = Random.value < 0.5f ? -1f : 1f;
        float depth = Random.Range(depthMin, depthMax);
        float speed = Random.Range(speedMin, speedMax);
        float baseY = player.position.y + heightOffset + Random.Range(-heightSpread * 0.5f, heightSpread * 0.5f);
        float startX = player.position.x - side * (travelDistance * 0.5f);
        float life = travelDistance / speed;

        for (int i = 0; i < count; i++)
        {
            var b = GetBird();
            if (b == null) continue;
            // Simple V: each bird trails back and steps up from the leader.
            float trail = i * spacing;
            Vector3 pos = new Vector3(
                startX - side * trail,
                baseY + (i % 2 == 0 ? 1f : -1f) * (i * 0.28f),
                depth + (i % 3) * 0.6f);
            b.Launch(pos, new Vector3(side * speed, 0f, 0f), life);
        }
    }

    AmbientBird GetBird()
    {
        foreach (var b in pool)
            if (b != null && !b.gameObject.activeSelf) return b;

        var go = Instantiate(birdPrefab, transform);
        var nb = go.GetComponent<AmbientBird>();
        if (nb != null) pool.Add(nb);
        return nb;
    }
}
