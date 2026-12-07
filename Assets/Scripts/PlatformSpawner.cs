using System.Collections.Generic;
using UnityEngine;

// Endless procedural platforms. Spawns staggered platforms rising above the
// player and DISABLES (pools) ones that fall below the loss threshold, then
// reuses them for new spawns — no Destroy, no GC churn. Same gray-box cube
// style as the hand-built level.
public class PlatformSpawner : MonoBehaviour
{
    public Transform player;
    // Optional: assign a prefab from an art pack to replace the gray cubes.
    // Must have (or get) a collider so the player can land on it.
    public List<GameObject> platformPrefab = new List<GameObject>();
    public Material platformMaterial;
    [Header("Spacing")]
    public float minGap = 6f;   // closest a platform can be to the previous one
    public float maxGap = 7f;   // furthest
    Vector3 lastPos;
    bool hasLast;

    [Header("Platform shape")]
    // Non-uniform scale applied to every spawned platform. Lower X for narrower
    // rocks, higher Y for taller ones — narrow pillars leave far more open air
    // to swing through than wide flat domes.
    public Vector3 platformScale = new Vector3(0.55f, 1.7f, 1f);

    public float startY = 5f;
    public float stepY = 5.5f;        // vertical gap between platforms
    public float spawnAheadY = 45f;   // keep platforms generated this far above the player
    // How far below the player a platform must be before it's pooled. Kept
    // larger than the game's fall threshold so nothing still reachable is
    // disabled.
    public float despawnBelowY = 25f;
    public float xRange = 7f;

    float nextY;
    readonly List<GameObject> live = new List<GameObject>();
    // One pool per rock shape (key = index into platformPrefab, -1 = cube), so
    // platform N is the same shape on both co-op clients whatever each one has
    // recycled so far.
    readonly Dictionary<GameObject, int> kindOf = new Dictionary<GameObject, int>();
    readonly Dictionary<int, Stack<GameObject>> pools = new Dictionary<int, Stack<GameObject>>();

    // All layout randomness comes from here, never UnityEngine.Random. In
    // co-op it is seeded with the host's run seed, so both players get the
    // identical tower.
    System.Random rng;
    float Rand(float min, float max) { return min + (float)rng.NextDouble() * (max - min); }

    static bool Networked =>
        Unity.Netcode.NetworkManager.Singleton != null && Unity.Netcode.NetworkManager.Singleton.IsListening;

    void Awake()
    {
        // A seed left over from the previous run must not be picked up before
        // this run's host player has spawned.
        NetworkPlayerSetup.RunSeed = 0;
    }

    void Start()
    {
        nextY = startY;
    }

    // In co-op the scene's offline player is destroyed and the real one spawns
    // later, so the reference is looked up whenever it is missing. Only the
    // local player's controller is enabled, which is the one this finds.
    bool Ready()
    {
        if (player == null)
        {
            var wsc = Object.FindFirstObjectByType<WebShooterController>();
            if (wsc == null) return false;
            player = wsc.transform;
        }
        if (rng == null)
        {
            if (!Networked) rng = new System.Random();
            else if (NetworkPlayerSetup.RunSeed != 0) rng = new System.Random(NetworkPlayerSetup.RunSeed);
            else return false; // host's seed not here yet
        }
        return true;
    }

    // --- Anti-stuck: if the player hasn't moved anywhere for a while, pull the
    // next platform above them down into easy reach. ---
    [Header("Anti-stuck")]
    public float stuckSeconds = 10f;
    public float stuckRadius = 2f;   // movement under this counts as "stuck"
    public float rescueRise = 5f;    // how far above the player the rescue rock lands

    Vector3 stuckAnchor;
    float stuckTimer;

    void CheckStuck()
    {
        if (Vector3.Distance(player.position, stuckAnchor) > stuckRadius)
        {
            stuckAnchor = player.position;
            stuckTimer = 0f;
            return;
        }

        stuckTimer += Time.deltaTime;
        if (stuckTimer < stuckSeconds) return;
        stuckTimer = 0f;

        // Lowest live platform above the player gets shuffled within reach.
        GameObject best = null;
        float bestY = float.MaxValue;
        foreach (var p in live)
        {
            if (p == null) continue;
            float y = p.transform.position.y;
            if (y > player.position.y + 1f && y < bestY) { bestY = y; best = p; }
        }
        if (best == null) return;

        float side = Random.value < 0.5f ? -1f : 1f;
        float x = Mathf.Clamp(player.position.x + side * Random.Range(2f, 4f), -xRange, xRange);
        best.transform.position = new Vector3(x, player.position.y + rescueRise, 0f);
    }

    void Update()
    {
        if (!Ready()) return;

        // Solo only: the rescue moves a rock on this machine alone, which in
        // co-op would put it somewhere the partner cannot see.
        if (!Networked) CheckStuck();

        while (nextY < player.position.y + spawnAheadY)
        {
            Spawn(nextY);
            nextY += stepY;
        }

        // Pool platforms that dropped below the loss line (recycle, don't destroy).
        for (int i = live.Count - 1; i >= 0; i--)
        {
            if (live[i] == null) { live.RemoveAt(i); continue; }
            if (live[i].transform.position.y < player.position.y - despawnBelowY)
            {
                live[i].SetActive(false);
                pools[kindOf[live[i]]].Push(live[i]);
                live.RemoveAt(i);
            }
        }
    }

    void Spawn(float y)
{
    // Shape, gap and side are drawn in a fixed order for every platform, so
    // the sequence depends only on the seed.
    int kind = PickKind();
    if (!pools.TryGetValue(kind, out var pool)) pools[kind] = pool = new Stack<GameObject>();
    GameObject p = pool.Count > 0 ? pool.Pop() : Create(kind);
    kindOf[p] = kind;

    float dy = hasLast ? y - lastPos.y : stepY;
    float gap = Rand(minGap, maxGap);
    // Horizontal offset that makes the straight-line distance from the last
    // platform equal `gap` (0 if the vertical rise already covers it).
    float dx = Mathf.Sqrt(Mathf.Max(0f, gap * gap - dy * dy));

    float side = rng.NextDouble() < 0.5 ? -1f : 1f;
    if (Mathf.Abs(lastPos.x + dx * side) > xRange) side = -side; // stay in bounds
    float x = hasLast ? lastPos.x + dx * side : 0f;

    Vector3 pos = new Vector3(x, y, 0f);
    p.transform.position = pos;
    // Applied per spawn (not just on create) so pooled rocks pick up any
    // shape change immediately.
    p.transform.localScale = platformScale;
    p.SetActive(true);
    live.Add(p);

    lastPos = pos;
    hasLast = true;
}

    // Random pick from the assigned prefabs, skipping empty inspector slots.
    // Returns the list index, or -1 for the gray-box cube.
    int PickKind()
    {
        if (platformPrefab == null || platformPrefab.Count == 0) return -1;
        int start = rng.Next(platformPrefab.Count);
        for (int i = 0; i < platformPrefab.Count; i++)
        {
            int k = (start + i) % platformPrefab.Count;
            if (platformPrefab[k] != null) return k;
        }
        return -1;
    }

    GameObject Create(int kind)
    {
        // Prefab from an art pack, if any are assigned.
        GameObject source = kind >= 0 ? platformPrefab[kind] : null;
        if (source != null)
        {
            var pf = Instantiate(source, transform);
            pf.name = "EndlessPlatform";

            // Art-pack rocks are open shells (no bottom face). A non-convex
            // MeshCollider only registers front faces, so web rays fired from
            // below — which is every shot in this game — pass straight
            // through. Convex builds a solid hull that is hit from any angle.
            // Only WRITE convex when it is actually wrong. Assigning the same
            // value still marks the collider dirty, which forces Unity to
            // re-cook CollisionMeshData at runtime — and that needs CPU-side
            // mesh data the art-pack models do not have ("Read/Write Enabled"
            // is off). The cook then fails, the platform ends up with NO
            // collider, and the player falls straight through it:
            //   "CollisionMeshData couldn't be created because the mesh has
            //    been marked as non-accessible."
            // Colliders baked into the prefab are cooked at import time and
            // need no mesh access, so leaving them untouched is the fix.
            foreach (var mf in pf.GetComponentsInChildren<MeshFilter>())
            {
                var mc = mf.GetComponent<MeshCollider>();
                if (mc == null)
                {
                    mc = mf.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                    mc.convex = true;
                }
                else if (!mc.convex)
                {
                    mc.convex = true;
                }
            }
            return pf;
        }

        // Fallback: gray-box cube.
        var p = GameObject.CreatePrimitive(PrimitiveType.Cube);
        p.name = "EndlessPlatform";
        p.transform.SetParent(transform);
        p.transform.localScale = new Vector3(3f, 0.5f, 2f);
        if (platformMaterial != null)
            p.GetComponent<Renderer>().sharedMaterial = platformMaterial;
        return p;
    }
}
