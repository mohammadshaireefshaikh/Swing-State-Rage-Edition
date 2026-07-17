using UnityEngine;

// The 10 selectable character colors. Index 0 is the pack's default pink.
public static class CharacterColors
{
    public static readonly Color[] Palette =
    {
        new Color(1.00f, 0.62f, 0.71f), // Pink (default)
        new Color(0.90f, 0.20f, 0.20f), // Red
        new Color(1.00f, 0.55f, 0.10f), // Orange
        new Color(1.00f, 0.85f, 0.15f), // Yellow
        new Color(0.25f, 0.80f, 0.30f), // Green
        new Color(0.15f, 0.85f, 0.85f), // Cyan
        new Color(0.25f, 0.45f, 0.95f), // Blue
        new Color(0.65f, 0.30f, 0.90f), // Purple
        new Color(0.95f, 0.95f, 0.95f), // White
        new Color(0.15f, 0.15f, 0.18f), // Black
    };

    public static readonly string[] Names =
    {
        "Pink", "Red", "Orange", "Yellow", "Green",
        "Cyan", "Blue", "Purple", "White", "Black"
    };

    // Tints every renderer under root. Uses MaterialPropertyBlock so the
    // shared material asset is never modified.
    public static void Apply(GameObject root, int index)
    {
        if (index < 0 || index >= Palette.Length) index = 0;
        Color c = Palette[index];
        MaterialPropertyBlock block = new MaterialPropertyBlock();
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>())
        {
            // Skip non-character renderers (web lines etc.)
            if (r is LineRenderer) continue;
            r.GetPropertyBlock(block);
            block.SetColor("_BaseColor", c);
            block.SetColor("_Color", c); // built-in shader fallback
            r.SetPropertyBlock(block);
        }
    }
}
