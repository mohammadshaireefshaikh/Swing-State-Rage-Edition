using System.Collections.Generic;
using UnityEngine;

// Spawns bird hazards once the player passes a score threshold, then ramps up
// the pressure the higher they climb: shorter gaps between birds, faster
// birds, and eventually more than one at a time.
public class HazardSpawner : MonoBehaviour
{
    public Transform player;
    public GameObject birdPrefab;

    [Header("When birds start")]
    public int startScore = 1200;

    [Header("Intensity ramp")]
    public float startInterval = 3.5f;   // seconds between birds at startScore
    public float minInterval = 0.8f;     // seconds between birds at full intensity
    public int rampScore = 4000;         // points above startScore to reach full intensity
    public float startSpeed = 6f;
    public float maxSpeed = 14f;

    [Header("Placement")]
    public float spawnDistanceX = 26f;   // how far off to the side birds appear
    public float heightSpread = 10f;     // vertical band around the player
    public float leadHeight = 4f;        // bias above the player, so they climb into them

    int score;
    float timer;
    readonly Stack<Bird> pool = new Stack<Bird>();

    void OnEnable() { DemoGameManager.ScoreChanged += OnScore; }
    void OnDisable() { DemoGameManager.ScoreChanged -= OnScore; }
    void OnScore(int s) { score = s; }

    void Update()
    {
        // Looked up whenever missing: in co-op the scene's offline player is
        // destroyed and the real (local) one spawns later.
        if (player == null)
        {
            var wsc = Object.FindFirstObjectByType<WebShooterController>();
            if (wsc != null) player = wsc.transform;
        }
        if (player == null || birdPrefab == null || score < startScore) return;

        timer -= Time.deltaTime;
        if (timer > 0f) return;

        timer = Mathf.Lerp(startInterval, minInterval, Intensity());
        SpawnBird();

        // Late game: occasional second bird in the same wave.
        if (Intensity() > 0.55f && Random.value < Intensity() * 0.5f) SpawnBird();
    }

    // 0 right at startScore, 1 once the player has climbed rampScore beyond it.
    public float Intensity()
    {
        return Mathf.Clamp01((score - startScore) / (float)Mathf.Max(1, rampScore));
    }

    void SpawnBird()
    {
        Bird b = pool.Count > 0 ? pool.Pop() : Instantiate(birdPrefab, transform).GetComponent<Bird>();
        if (b == null) return;

        // side -1 => spawn on the right and fly left, +1 => spawn left, fly right.
        float side = Random.value < 0.5f ? -1f : 1f;
        float y = player.position.y + leadHeight + Random.Range(-heightSpread * 0.5f, heightSpread * 0.5f);
        Vector3 pos = new Vector3(player.position.x - side * spawnDistanceX, y, 0f);
        float speed = Mathf.Lerp(startSpeed, maxSpeed, Intensity()) * Random.Range(0.85f, 1.15f);
        b.Launch(this, pos, side, speed);
    }

    public void Recycle(Bird b) { pool.Push(b); }
}
