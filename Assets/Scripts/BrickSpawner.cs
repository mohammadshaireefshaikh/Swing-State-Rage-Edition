using System.Collections.Generic;
using UnityEngine;

// Falling bricks, the tower's hazard. More of them the higher the players are.
//
// Keeping two screens in agreement (PRD v2):
//   * The host (or the lone offline player) decides each brick and announces
//     it: number, column, start height, start time.
//   * Every machine then moves it straight down at one fixed speed from the
//     shared clock. No tumbling or bouncing: free physics would drift apart.
//   * Each player judges hits on their OWN body and web.
//   * Only the host judges the rope, and tells both machines.
//
// What a brick does (owner decision, Q4). It keeps falling through whatever
// it hits, so where it lands decides everything:
//   * on a web                      -> that web is cut, the player can shoot again
//   * on a player                   -> blood, knocked loose from the web, run goes on
//   * on the rope between the two   -> big blood, rope cut, game over for both
// A brick that clips the partner-facing side of a player carries on down
// across the rope, so that case ends the run without any extra rule.
public class BrickSpawner : MonoBehaviour
{
    public Transform player;
    public Vector3 ground;

    class Brick { public int id; public float x, startY; public double startTime; public GameObject go; public bool hitBody; }

    static readonly Vector3 Size = new Vector3(1.3f, 0.65f, 0.9f);
    const float SpawnAbove = 24f, DespawnBelow = 30f;

    readonly List<Brick> bricks = new List<Brick>();
    readonly Stack<GameObject> pool = new Stack<GameObject>();
    MaterialPropertyBlock tint;
    WebShooterController web;
    float timer;
    int nextId, score;
    bool ended;

    static BrickSpawner live;

    void Awake()
    {
        live = this;
        tint = new MaterialPropertyBlock();
        Net.On("SS_Brick", v => { if (live != null && !Net.IsServer) live.Add((int)v[0], (float)v[1], (float)v[2], v[3]); });
        Net.On("SS_Cut", v => { if (live != null) live.RopeCut(new Vector3((float)v[0], (float)v[1], 0f)); });
    }

    void OnEnable() { DemoGameManager.ScoreChanged += OnScore; DemoGameManager.GameOver += OnGameOver; }
    void OnDisable() { DemoGameManager.ScoreChanged -= OnScore; DemoGameManager.GameOver -= OnGameOver; }
    void OnScore(int s) { score = s; }
    void OnGameOver(int s, int best, bool newBest) { ended = true; }

    public void Clear()
    {
        foreach (var b in bricks) { b.go.SetActive(false); pool.Push(b.go); }
        bricks.Clear();
        timer = 2f;
    }

    void Update()
    {
        if (player == null) return;
        var cfg = GameConfig.Current;
        Transform partner = NetworkPlayerSetup.Remote;

        if (Net.Authority && !ended && score >= cfg.brickStartScore)
        {
            timer -= Time.deltaTime;
            if (timer <= 0f)
            {
                timer = Mathf.Lerp(cfg.brickStartInterval, cfg.brickMinInterval,
                                   Mathf.Clamp01(score / (float)Mathf.Max(1, cfg.brickRampScore)));
                float reach = cfg.towerHalfWidth - 1.2f;
                // Half the bricks drop near a player, the rest anywhere in the gap.
                Transform aim = partner != null && Random.value < 0.5f ? partner : player;
                float x = Random.value < 0.5f
                    ? aim.position.x + Random.Range(-2.5f, 2.5f)
                    : ground.x + Random.Range(-reach, reach);
                x = Mathf.Clamp(x, ground.x - reach, ground.x + reach);
                float top = Mathf.Max(player.position.y, partner != null ? partner.position.y : float.MinValue) + SpawnAbove;
                int id = nextId++;
                Add(id, x, top, Net.Clock);
                Net.Send("SS_Brick", id, x, top, Net.Clock);
            }
        }

        if (web == null || web.transform != player) web = player.GetComponent<WebShooterController>();
        Vector3 body = player.position + Vector3.up * 0.9f;
        var bodyBox = new Bounds(new Vector3(body.x, body.y, 0f), new Vector3(0.7f, 1.8f, 4f));
        double now = Net.Clock;

        for (int i = bricks.Count - 1; i >= 0; i--)
        {
            Brick b = bricks[i];
            float y = b.startY - cfg.brickSpeed * (float)(now - b.startTime);
            b.go.transform.position = new Vector3(b.x, y, 0f);
            if (y < player.position.y - DespawnBelow)
            {
                b.go.SetActive(false); pool.Push(b.go); bricks.RemoveAt(i);
                continue;
            }
            if (ended) continue;
            var box = new Bounds(new Vector3(b.x, y, 0f), new Vector3(Size.x, Size.y, 4f));

            // Our own web and body: judged here, on the machine that owns them.
            if (web != null && web.enabled && web.CutWebs(box))
            {
                Gore.Splash(new Vector3(b.x, y, 0f), 6, new Color(0.9f, 0.9f, 0.95f)); // web strands, not blood
                Juice.Sfx("webcut", 1f, 0.5f);
            }
            if (!b.hitBody && web != null && web.enabled && box.Intersects(bodyBox))
            {
                b.hitBody = true;
                Gore.Splash(body, 26, Gore.Blood);
                CameraFollow.Shake(0.25f);
                Juice.Sfx("hit", 1f, 0.8f);
                web.DropWebs();
                var rb = player.GetComponent<Rigidbody>();
                if (rb != null && !rb.isKinematic) rb.AddForce(Vector3.down * 4f, ForceMode.VelocityChange);
            }

            // The rope: the host is the only judge.
            if (Net.IsServer && CoopRunGuard.Coop && !PlayerTether.Cut && partner != null)
            {
                Vector3 a = body, c = partner.position + Vector3.up * 0.9f;
                a.z = c.z = 0f;
                if (SegmentHits(box, a, c, out Vector3 at))
                {
                    Net.Send("SS_Cut", at.x, at.y);
                    RopeCut(at);
                }
            }
        }
    }

    static bool SegmentHits(Bounds box, Vector3 a, Vector3 b, out Vector3 at)
    {
        at = a;
        Vector3 d = b - a;
        float len = d.magnitude;
        if (len < 0.001f) return false;
        if (!box.IntersectRay(new Ray(a, d / len), out float dist) || dist > len) return false;
        at = a + d / len * Mathf.Max(0f, dist);
        return true;
    }

    // Runs on both machines. Shared fate then ends the partner's run as well,
    // but each machine also kills its own player here so neither waits on the other.
    void RopeCut(Vector3 at)
    {
        if (PlayerTether.Cut) return;
        PlayerTether.Cut = true;
        Gore.Splash(at, 90, Gore.Blood);
        CameraFollow.Shake(0.6f);
        Juice.Sfx("ropecut", 0.9f, 0.9f);
        if (player != null)
        {
            var rules = player.GetComponent<DemoGameManager>();
            if (rules != null && rules.enabled) rules.Kill();
        }
    }

    void Add(int id, float x, float startY, double startTime)
    {
        GameObject go;
        if (pool.Count > 0) go = pool.Pop();
        else if (Resources.Load<GameObject>($"Art/Hazard_Brick_v{id % 3 + 1}") is GameObject art)
        {
            go = Instantiate(art, transform, false);
            go.name = "Brick";
            Destroy(go.GetComponent<Collider>()); // hits are worked out above; it must not block webs or bodies
            TowerSpawner.Fit(go, Size);
        }
        else
        {
            go = CityBackdrop.Prim(PrimitiveType.Cube);
            go.name = "Brick";
            Destroy(go.GetComponent<Collider>()); // hits are worked out above; it must not block webs or bodies
            go.transform.SetParent(transform, false);
            go.transform.localScale = Size;
            tint.SetColor("_BaseColor", new Color(0.62f, 0.2f, 0.13f));
            go.GetComponent<Renderer>().SetPropertyBlock(tint);
        }
        // A fixed tilt per brick: looks thrown, without any motion to keep in sync.
        go.transform.rotation = Quaternion.Euler(0f, 0f, (id * 37 % 31) - 15f);
        go.transform.position = new Vector3(x, startY, 0f);
        go.SetActive(true);
        bricks.Add(new Brick { id = id, x = x, startY = startY, startTime = startTime, go = go });
    }
}

// Blood and debris. One shared particle system, emitted by hand.
public static class Gore
{
    public static readonly Color Blood = new Color(0.62f, 0.02f, 0.03f);
    static ParticleSystem ps;

    public static void Splash(Vector3 at, int count, Color colour)
    {
        if (ps == null) Build();
        if (ProfileManager.Profile.reducedMotion) count = Mathf.Min(count, 8);
        at.z = -0.6f; // in front of the walls and the bodies
        for (int i = 0; i < count; i++)
        {
            Vector2 dir = Random.insideUnitCircle;
            float tone = Random.Range(0.6f, 1.15f);
            var p = new ParticleSystem.EmitParams
            {
                position = at + (Vector3)(dir * 0.2f),
                velocity = new Vector3(dir.x, dir.y + 0.5f, 0f) * Random.Range(2f, 4f + count * 0.07f),
                startSize = Random.Range(0.08f, 0.16f + count * 0.003f),
                startLifetime = Random.Range(0.5f, 1.3f),
                startColor = new Color(colour.r * tone, colour.g * tone, colour.b * tone, 1f)
            };
            ps.Emit(p, 1);
        }
    }

    static void Build()
    {
        var go = new GameObject("Gore");
        Object.DontDestroyOnLoad(go);
        ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true; // a finished system stops simulating hand-emitted particles
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = 1.6f;
        main.maxParticles = 600;
        var emission = ps.emission; emission.enabled = false;
        var shape = ps.shape; shape.enabled = false;
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.material = new Material(Shader.Find("Sprites/Default")) { mainTexture = TouchControls.MakeCircleSprite().texture };
        ps.Play();
    }
}
