using System.Collections.Generic;
using TMPro;
using UnityEngine;

// The level: two endless walls with the players climbing between them, a
// floor to start on with a big block at each side, and coins in the gap.
//
// Nothing here is random at run time. Every block and coin is worked out from
// its index and the run seed, so both co-op machines build the same tower
// without sending any of it over the network. Blocks and coins are pooled.
public class TowerSpawner : MonoBehaviour
{
    public Transform player;
    public Vector3 ground;            // where the start stage stands; set by GameFlow

    const float BlockH = 2f;          // wall block height
    const float WallDepth = 3f;
    const float Ahead = 45f, Behind = 35f;
    const float CoinStep = 3.5f, CoinReach = 1.1f;

    readonly Dictionary<int, GameObject> blocks = new Dictionary<int, GameObject>();   // key: row * 2 + side
    readonly Dictionary<int, GameObject> coins = new Dictionary<int, GameObject>();
    readonly Stack<GameObject> blockPool = new Stack<GameObject>(), coinPool = new Stack<GameObject>();
    readonly HashSet<int> taken = new HashSet<int>();
    readonly List<int> scratch = new List<int>();
    MaterialPropertyBlock tint;
    Material coinMat;
    bool built;

    static TowerSpawner live;
    // Copied once: the live value is cleared when the host leaves, and the
    // tower must not reshuffle under a player who carries on alone.
    static int seed;

    void Awake()
    {
        live = this;
        tint = new MaterialPropertyBlock();
        // The partner grabbed a coin first: it is gone here too.
        Net.On("SS_Coin", v => { if (live != null) live.Take((int)v[0], false); });
    }

    // Stable 0..1 from an index, mixed with the run seed (0 offline).
    static float Hash(int i, int salt)
    {
        unchecked
        {
            uint h = (uint)(i * 374761393 + salt * 668265263 + seed);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFFFF) / (float)0x1000000;
        }
    }

    void Update()
    {
        if (player == null) return;
        // The coin layout uses the host's seed; wait for it before placing any.
        if (Net.Listening && NetworkPlayerSetup.RunSeed == 0) return;
        if (!built) { seed = NetworkPlayerSetup.RunSeed; BuildBase(); }

        float y = player.position.y;
        int lo = Mathf.FloorToInt((y - Behind - ground.y) / BlockH), hi = Mathf.CeilToInt((y + Ahead - ground.y) / BlockH);
        for (int row = Mathf.Max(lo, -6); row <= hi; row++)
            for (int side = 0; side < 2; side++)
                if (!blocks.ContainsKey(row * 2 + side)) blocks[row * 2 + side] = MakeBlock(row, side);
        Recycle(blocks, blockPool, lo * 2, hi * 2 + 1);

        int clo = Mathf.Max(0, Mathf.FloorToInt((y - Behind - ground.y) / CoinStep)), chi = Mathf.CeilToInt((y + Ahead - ground.y) / CoinStep);
        for (int i = clo; i <= chi; i++)
            if (!coins.ContainsKey(i) && !taken.Contains(i)) coins[i] = MakeCoin(i);
        Recycle(coins, coinPool, clo, chi);

        // Whoever touches a coin first owns it. Each machine checks only its
        // own player. ponytail: no host referee, so two players touching the
        // same coin inside one network delay both get it; let the host decide
        // if coins ever need to be exact.
        Vector3 body = player.position + Vector3.up * 0.9f;
        scratch.Clear();
        foreach (var kv in coins)
        {
            kv.Value.transform.Rotate(0f, 180f * Time.deltaTime, 0f, Space.World);
            if (((Vector2)(kv.Value.transform.position - body)).sqrMagnitude < CoinReach * CoinReach) scratch.Add(kv.Key);
        }
        foreach (int id in scratch) Take(id, true);
    }

    void Recycle(Dictionary<int, GameObject> map, Stack<GameObject> pool, int lo, int hi)
    {
        scratch.Clear();
        foreach (var kv in map) if (kv.Key < lo || kv.Key > hi) scratch.Add(kv.Key);
        foreach (int k in scratch) { map[k].SetActive(false); pool.Push(map[k]); map.Remove(k); }
    }

    void Take(int id, bool mine)
    {
        if (!taken.Add(id)) return;
        if (coins.TryGetValue(id, out var c))
        {
            if (mine) Popup("+1", c.transform.position, new Color(1f, 0.82f, 0.2f));
            c.SetActive(false); coinPool.Push(c); coins.Remove(id);
        }
        if (!mine) return;
        ProfileManager.Profile.coins++; // saved with the rest of the run at game over
        Net.Send("SS_Coin", id);
    }

    GameObject Cube(Vector3 pos, Vector3 size, float shade)
    {
        var go = blockPool.Count > 0 ? blockPool.Pop() : GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "TowerBlock";
        go.transform.SetParent(transform, false);
        go.transform.position = pos;
        go.transform.localScale = size;
        var c = new Color(0.34f, 0.31f, 0.33f) * shade; c.a = 1f;
        tint.SetColor("_BaseColor", c);
        go.GetComponent<Renderer>().SetPropertyBlock(tint);
        go.SetActive(true);
        return go;
    }

    // One wall block. Its thickness varies a little by row so the wall reads
    // as stacked stone, and the inner face (where webs land) is uneven.
    GameObject MakeBlock(int row, int side)
    {
        float half = GameConfig.Current.towerHalfWidth;
        float thick = 3f + Hash(row * 2 + side, 1) * 0.5f;
        float dir = side == 0 ? -1f : 1f;
        float x = ground.x + dir * (half + thick * 0.5f - (thick - 3f));
        return Cube(new Vector3(x, ground.y + row * BlockH + BlockH * 0.5f, 0f),
                    new Vector3(thick, BlockH * 0.97f, WallDepth), 0.8f + Hash(row * 2 + side, 2) * 0.4f);
    }

    // The floor between the walls and the two big blocks at its sides.
    void BuildBase()
    {
        built = true;
        float half = GameConfig.Current.towerHalfWidth;
        Cube(new Vector3(ground.x, ground.y - 1f, 0f), new Vector3(half * 2f, 2f, WallDepth), 0.7f).name = "TowerFloor";
        for (int s = -1; s <= 1; s += 2)
            Cube(new Vector3(ground.x + s * (half - 1.25f), ground.y + 1.25f, 0f), new Vector3(2.5f, 2.5f, WallDepth), 1.15f).name = "StartBlock";
    }

    GameObject MakeCoin(int i)
    {
        GameObject go;
        if (coinPool.Count > 0) go = coinPool.Pop();
        else
        {
            go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "Coin";
            Destroy(go.GetComponent<Collider>()); // picked up by distance; must not block webs or bodies
            go.transform.SetParent(transform, false);
            go.transform.localScale = new Vector3(0.55f, 0.05f, 0.55f);
            if (coinMat == null)
            {
                coinMat = new Material(go.GetComponent<Renderer>().sharedMaterial);
                coinMat.SetColor("_BaseColor", new Color(1f, 0.78f, 0.1f));
                coinMat.EnableKeyword("_EMISSION");
                coinMat.SetColor("_EmissionColor", new Color(0.9f, 0.6f, 0.05f));
            }
            go.GetComponent<Renderer>().sharedMaterial = coinMat;
        }
        float half = GameConfig.Current.towerHalfWidth - 1.5f;
        go.transform.SetPositionAndRotation(
            new Vector3(ground.x + (Hash(i, 3) * 2f - 1f) * half, ground.y + 6f + i * CoinStep + Hash(i, 4) * 1.5f, 0f),
            Quaternion.Euler(90f, 0f, 0f));
        go.SetActive(true);
        return go;
    }

    // Small number that floats up and fades ("+1" on a coin).
    public static void Popup(string text, Vector3 at, Color colour)
    {
        var go = new GameObject("Popup");
        var t = go.AddComponent<TextMeshPro>();
        t.text = text;
        t.fontSize = 6f;
        t.fontStyle = FontStyles.Bold;
        t.alignment = TextAlignmentOptions.Center;
        t.color = colour;
        go.transform.position = at + Vector3.back * 2f;
        go.AddComponent<PopupRise>();
    }
}

public class PopupRise : MonoBehaviour
{
    float age;
    void Update()
    {
        age += Time.deltaTime;
        transform.position += Vector3.up * (2.2f * Time.deltaTime);
        var t = GetComponent<TextMeshPro>();
        t.alpha = 1f - age / 0.8f;
        if (age > 0.8f) Destroy(gameObject);
    }
}
