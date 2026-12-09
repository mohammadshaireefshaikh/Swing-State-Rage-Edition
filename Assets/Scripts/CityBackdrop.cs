using UnityEngine;

// The city around the tower, seen side-on (camera looks down +z):
//   z  2..6   near sidewalk: lamps, trees, street furniture
//   z  6..13  road with a crossing behind the tower
//   z 13..17  far sidewalk
//   z 20..48  3D buildings of random width and height
//   z 62..130 flat haze skyline: plain blocks the fog fades out (reads as 3D)
// Pieces come from Resources/Art (Bld_*, Prop_*, Str_*), built by Tools >
// Swing State > Build Art Prefabs. Visual only: no colliders, static-batched.
// People and traffic are CityLife, which moves and so is not batched.
public static class CityBackdrop
{
    public const float RoadNear = 6.5f, RoadFar = 13f, Span = 75f;

    static readonly (float z, float spanX, int minFloors, int maxFloors, float minScale, float maxScale)[] Rows =
    {
        (21f, 60f, 2, 6,  1.0f, 1.3f),
        (32f, 80f, 3, 9,  1.2f, 1.6f),
        (47f, 100f, 4, 12, 1.4f, 2.0f),
    };

    public static readonly Color Haze = new Color(0.86f, 0.46f, 0.32f); // sunset horizon, so buildings fade into the sky

    public static void Build(Transform parent, Vector3 ground, float halfWidth, int seed)
    {
        var rng = new System.Random(seed ^ 0x5157);
        var root = new GameObject("CityBackdrop").transform;
        root.SetParent(parent, true); // stays at the world origin: positions below are world

        // Warm sunset haze: near buildings stay crisp, the far skyline melts away.
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = Haze;
        RenderSettings.fogStartDistance = 45f;
        RenderSettings.fogEndDistance = 170f;

        var g = ground;
        // Paving reaches toward the camera so no slab edge shows at the bottom.
        Slab(root, g + new Vector3(0f, -1f, 30f), new Vector3(400f, 2f, 140f), new Color(0.92f, 0.70f, 0.58f));
        Slab(root, g + new Vector3(0f, 0.01f, (RoadNear + RoadFar) * 0.5f), new Vector3(Span * 2.6f, 0.04f, RoadFar - RoadNear), new Color(0.46f, 0.40f, 0.46f));
        for (int k = 0; k < 2; k++) // kerbs
            Slab(root, g + new Vector3(0f, 0.06f, k == 0 ? RoadNear : RoadFar), new Vector3(Span * 2.6f, 0.14f, 0.25f), new Color(0.98f, 0.90f, 0.80f));
        for (float x = -Span * 1.3f; x < Span * 1.3f; x += 3.2f) // lane dashes
            if (Mathf.Abs(x) > 3f) Slab(root, g + new Vector3(x, 0.04f, (RoadNear + RoadFar) * 0.5f), new Vector3(1.6f, 0.02f, 0.18f), new Color(0.98f, 0.95f, 0.88f));
        for (float x = -2.4f; x <= 2.4f; x += 0.8f) // zebra crossing behind the tower
            Slab(root, g + new Vector3(x, 0.04f, (RoadNear + RoadFar) * 0.5f), new Vector3(0.45f, 0.02f, RoadFar - RoadNear - 0.6f), new Color(0.98f, 0.95f, 0.88f));
        Place(root, "Str_TrafficLight", g + new Vector3(-3.4f, 0f, RoadNear - 0.4f), 1f, 0f);
        Place(root, "Str_TrafficLight", g + new Vector3(3.4f, 0f, RoadFar + 0.4f), 1f, 180f);

        foreach (var r in Rows)
        {
            float x = -r.spanX;
            while (x < r.spanX)
            {
                float s = Range(rng, r.minScale, r.maxScale);
                float w = 3f * s;
                float cx = x + w * 0.5f;
                x += w + Range(rng, 1.5f, 6f);
                Building(root, rng, g + new Vector3(cx, 0f, r.z + Range(rng, -2f, 2f)), s, rng.Next(r.minFloors, r.maxFloors + 1));
            }
        }

        HazeSkyline(root, rng, g);
        StreetProps(root, rng, g, halfWidth);
        StaticBatchingUtility.Combine(root.gameObject);

        CityLife.Build(parent, g, seed);
    }

    // Distant skyline as plain blocks pre-tinted toward the haze, three
    // layers deep. No windows: at that distance the fog would hide them.
    static void HazeSkyline(Transform root, System.Random rng, Vector3 g)
    {
        Color[] pastel = { new Color(0.98f, 0.72f, 0.58f), new Color(0.80f, 0.70f, 0.88f), new Color(0.99f, 0.82f, 0.62f), new Color(0.96f, 0.66f, 0.66f) };
        float[] zs = { 64f, 88f, 120f };
        for (int layer = 0; layer < zs.Length; layer++)
        {
            float x = -150f;
            while (x < 150f)
            {
                float w = Range(rng, 5f, 12f), h = Range(rng, 10f, 34f + layer * 14f);
                var c = Color.Lerp(pastel[rng.Next(pastel.Length)], Haze, 0.35f + layer * 0.2f);
                var at = g + new Vector3(x + w * 0.5f, h * 0.5f, zs[layer] + Range(rng, -4f, 4f));
                Slab(root, at, new Vector3(w, h, Range(rng, 5f, 10f)), c);
                if (rng.Next(3) == 0) // a dome or spire now and then breaks the flat tops
                {
                    var top = CityBackdrop.Prim(rng.Next(2) == 0 ? PrimitiveType.Sphere : PrimitiveType.Cylinder);
                    Paint(top, root, at + Vector3.up * h * 0.5f, new Vector3(w * 0.5f, w * 0.35f, w * 0.5f), Color.Lerp(c, Haze, 0.15f));
                }
                x += w + Range(rng, -1f, 4f);
            }
        }
    }

    // Ground floor, a stack of floors in one colour, a roof.
    static void Building(Transform root, System.Random rng, Vector3 at, float s, int floors)
    {
        int colour = rng.Next(1, 5);
        var b = new GameObject("Building").transform;
        b.SetParent(root, false);
        b.localPosition = at;
        b.rotation = Quaternion.Euler(0f, rng.Next(4) * 90f, 0f); // windows on all sides: any turn works
        float y = 0f;
        for (int f = 0; f < floors; f++)
        {
            string piece = f == 0 ? $"Bld_Ground_{colour}" : $"Bld_Floor_{colour}{"abc"[rng.Next(3)]}";
            Place(b, piece, new Vector3(0f, y + s, 0f), s);
            y += 2f * s;
        }
        Place(b, $"Bld_Roof_{rng.Next(1, 3)}", new Vector3(0f, y, 0f), s);
    }

    static void StreetProps(Transform root, System.Random rng, Vector3 g, float half)
    {
        // In the street between the walls, behind the player.
        Place(root, "Prop_Bench", g + new Vector3(0f, 0f, 1.1f), 1f, 180f);
        Place(root, "Prop_PottedTree", g + new Vector3(-2.2f, 0f, 1.2f), 1f);
        Place(root, "Prop_PottedTree", g + new Vector3(2.2f, 0f, 1.2f), 1f);
        Place(root, "Prop_Grass", g + new Vector3(-0.9f, 0f, -1.2f), 1f);
        Place(root, "Prop_Rock", g + new Vector3(1.4f, 0f, -1.1f), 1f);

        string[] furniture = { "Str_BusStop", "Str_FoodCart", "Str_CafeTable", "Str_BalloonStand", "Str_Trash", "Str_Hydrant", "Str_Mailbox", "Prop_Bench", "Prop_PlanterWall" };
        for (int side = -1; side <= 1; side += 2)
        {
            for (int i = 0; i < 11; i++)
            {
                float x = side * (half + 4f + i * 6.5f);
                Place(root, "Prop_StreetLamp", g + new Vector3(x, 0f, 2.4f), 1f);
                Place(root, rng.Next(2) == 0 ? "Prop_Tree_1" : "Prop_Tree_2", g + new Vector3(x + side * 3.2f, 0f, 5.6f), Range(rng, 0.9f, 1.2f), rng.Next(360));
                Place(root, furniture[rng.Next(furniture.Length)], g + new Vector3(x + side * 1.4f, 0f, 5.3f), 1f, 180f);
                // the far side of the road
                Place(root, "Prop_StreetLamp", g + new Vector3(x + 2f, 0f, RoadFar + 0.6f), 1f);
                Place(root, rng.Next(2) == 0 ? "Prop_Bush" : furniture[rng.Next(furniture.Length)], g + new Vector3(x - 1.2f, 0f, RoadFar + 3.2f), 1f, 180f);
                Place(root, "Prop_Grass", g + new Vector3(x + Range(rng, -2f, 2f), 0f, Range(rng, -1f, 2f)), 1f, rng.Next(360));
            }
            Place(root, "Str_Billboard", g + new Vector3(side * 26f, 0f, 17.5f), 1.2f, 180f);
        }
    }

    // `pos` is local to `parent` (root sits at the world origin).
    static void Place(Transform parent, string piece, Vector3 pos, float scale, float yaw = 0f)
    {
        var art = Resources.Load<GameObject>("Art/" + piece);
        if (art == null) return;
        var go = Object.Instantiate(art, parent, false);
        foreach (var c in go.GetComponentsInChildren<Collider>()) Kill(c);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        go.transform.localScale *= scale;
        go.isStatic = true;
    }

    static void Slab(Transform root, Vector3 centre, Vector3 size, Color c) =>
        Paint(CityBackdrop.Prim(PrimitiveType.Cube), root, centre, size, c);

    static MaterialPropertyBlock tint;
    static void Paint(GameObject go, Transform root, Vector3 centre, Vector3 size, Color c)
    {
        Kill(go.GetComponent<Collider>());
        go.transform.SetParent(root, false);
        go.transform.localPosition = centre;
        go.transform.localScale = size;
        tint ??= new MaterialPropertyBlock();
        tint.SetColor("_BaseColor", c);
        go.GetComponent<Renderer>().SetPropertyBlock(tint);
        go.isStatic = true;
    }

    // Runtime primitives get the pipeline's default material, which WebGL builds
    // strip (renders magenta). Give them a real URP Lit material from Resources.
    static Material plain;
    public static GameObject Prim(PrimitiveType t)
    {
        var go = GameObject.CreatePrimitive(t);
        if (plain == null) plain = Resources.Load<Material>("Plain");
        if (plain != null) go.GetComponent<Renderer>().sharedMaterial = plain;
        return go;
    }

    public static void Kill(Object o) { if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o); }

    public static float Range(System.Random rng, float a, float b) => a + (float)rng.NextDouble() * (b - a);
}
