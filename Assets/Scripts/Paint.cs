using System.Collections;
using System.Collections.Generic;
using TMPro;
using Unity.Services.CloudSave;
using Unity.Services.CloudSave.Models.Data.Player;
using Unity.Services.Core;
using UnityEngine;
using UnityEngine.UI;

// Body-part paint. The stickman is one mesh with one flat material, so each
// vertex's UV is pointed at one texel of a tiny palette texture, picked by the
// bone that moves that vertex most. Works with the stock URP Lit shader.
//
// Profile.paint is six slots of "RRGGBB" in Parts order; "------" = not
// painted, that part shows the base colour.
public static class Paint
{
    public static readonly string[] Parts = { "HEAD", "BODY", "LEFT ARM", "RIGHT ARM", "LEFT LEG", "RIGHT LEG" };
    public const string Blank = "------------------------------------";

    // Texel of each part in the 4x4 palette. Body sits in the middle so every
    // limb is a neighbour: a triangle joining two parts then only ever blends
    // across those two texels.
    // ponytail: RIGHT LEG touches BODY by a corner; a triangle on that seam can
    // show a one-pixel speck of a neighbour colour. Split seam vertices if seen.
    static readonly Vector2Int[] Cell =
    {
        new Vector2Int(1, 2), new Vector2Int(1, 1), new Vector2Int(0, 1),
        new Vector2Int(2, 1), new Vector2Int(1, 0), new Vector2Int(2, 0)
    };

    static Mesh source, remapped;

    public static bool Valid(string paint) { return paint != null && paint.Length == Blank.Length; }

    public static int PartOf(string bone)
    {
        bool left = bone.StartsWith("Left");
        if (bone.Contains("Head") || bone.Contains("Neck")) return 0;
        if (bone.Contains("Arm") || bone.Contains("Hand")) return left ? 2 : 3;
        if (bone.Contains("Leg") || bone.Contains("Foot")) return left ? 4 : 5;
        return 1;
    }

    // Colour of one part: its painted slot, or the base colour when unpainted
    // or unreadable (the string can come from another machine).
    public static Color PartColour(string paint, int part, Color baseColour)
    {
        if (!Valid(paint)) return baseColour;
        return ColorUtility.TryParseHtmlString("#" + paint.Substring(part * 6, 6), out var c) ? c : baseColour;
    }

    public static string WithPart(string paint, int part, Color c)
    {
        if (!Valid(paint)) paint = Blank;
        return paint.Substring(0, part * 6) + ColorUtility.ToHtmlStringRGB(c) + paint.Substring(part * 6 + 6);
    }

    // Base tint plus painted parts. Safe on any character root.
    public static void Apply(GameObject root, int colorIndex, string paint)
    {
        var smr = root.GetComponentInChildren<SkinnedMeshRenderer>(true);
        bool painted = smr != null && Valid(paint) && paint != Blank && Remap(smr);
        if (smr != null && !painted && remapped != null && smr.sharedMesh == remapped)
        {
            smr.sharedMesh = source;
            smr.SetPropertyBlock(null); // drops the palette texture
        }
        CharacterColors.Apply(root, colorIndex);
        if (!painted) return;

        if (colorIndex < 0 || colorIndex >= CharacterColors.Palette.Length) colorIndex = 0;
        Color baseColour = CharacterColors.Palette[colorIndex];
        var block = new MaterialPropertyBlock();
        smr.GetPropertyBlock(block);
        var tex = block.GetTexture("_BaseMap") as Texture2D;
        if (tex == null)
            tex = new Texture2D(4, 4, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        Color body = PartColour(paint, 1, baseColour);
        for (int y = 0; y < 4; y++) for (int x = 0; x < 4; x++) tex.SetPixel(x, y, body);
        for (int i = 0; i < Parts.Length; i++) tex.SetPixel(Cell[i].x, Cell[i].y, PartColour(paint, i, baseColour));
        tex.Apply();
        block.SetTexture("_BaseMap", tex);
        block.SetColor("_BaseColor", Color.white);
        block.SetColor("_Color", Color.white);
        smr.SetPropertyBlock(block);
    }

    // Swaps in a copy of the mesh whose UVs point at the palette texels. Needs
    // Read/Write on the model import; without it paint simply does not show.
    static bool Remap(SkinnedMeshRenderer smr)
    {
        if (remapped != null && smr.sharedMesh == remapped) return true;
        if (remapped == null)
        {
            var m = smr.sharedMesh;
            if (m == null || !m.isReadable) return false;
            var weights = m.boneWeights;
            var bones = smr.bones;
            var uv = new Vector2[m.vertexCount];
            if (weights.Length != uv.Length) return false;
            for (int i = 0; i < uv.Length; i++)
            {
                int b = weights[i].boneIndex0;
                var cell = Cell[b < bones.Length && bones[b] != null ? PartOf(bones[b].name) : 1];
                uv[i] = new Vector2((cell.x + 0.5f) / 4f, (cell.y + 0.5f) / 4f);
            }
            source = m;
            remapped = Object.Instantiate(m);
            remapped.name = m.name + " (paint)";
            remapped.uv = uv;
        }
        if (smr.sharedMesh != source) return false; // some other model
        smr.sharedMesh = remapped;
        return true;
    }

#if UNITY_EDITOR
    // The one check for the string handling above.
    [UnityEditor.MenuItem("Tools/Swing State/Paint self-check")]
    static void SelfCheck()
    {
        Debug.Assert(PartOf("HeadTop_End") == 0 && PartOf("Spine2") == 1 && PartOf("LeftShoulder") == 1);
        Debug.Assert(PartOf("LeftForeArm") == 2 && PartOf("RightHand") == 3 && PartOf("LeftUpLeg") == 4 && PartOf("RightFoot") == 5);
        string p = WithPart("", 3, Color.red);
        Debug.Assert(Valid(p) && p.Substring(18, 6) == "FF0000" && PartColour(p, 3, Color.blue) == Color.red);
        Debug.Assert(PartColour(p, 0, Color.blue) == Color.blue && PartColour("junk", 0, Color.blue) == Color.blue);
        Debug.Assert(!PaintGate.Decide(false, false, true), "no answer from the server must lock");
        Debug.Assert(PaintGate.Decide(true, false, false), "switch off must be free");
        Debug.Assert(!PaintGate.Decide(true, true, false) && PaintGate.Decide(true, true, true));
        Debug.Log("Paint self-check done (no assert above = pass).");
    }
#endif
}

// Is paint for sale-only right now? The switch lives on the server (Cloud Save
// Game Data, which players can read and only the project can write):
//   custom item "config", key "paintPaid" = true   -> paid only
//   missing item, missing key or false             -> free for everyone
// A paying player is marked by the project in their Protected player data,
// key "paintPass" = true (the player can read it, never write it).
// No answer from the server (offline, signed out, error) = locked.
public static class PaintGate
{
    public static bool Checked { get; private set; }   // the server answered
    public static bool Paid { get; private set; }
    public static bool Pass { get; private set; }
    public static bool Allowed => Decide(Checked, Paid, Pass);

    public static bool Decide(bool gotAnswer, bool paid, bool pass) { return gotAnswer && (!paid || pass); }

    static bool IsTrue(Unity.Services.CloudSave.Models.Item item)
    {
        return item.Value.GetAsString().Trim('"', ' ').ToLowerInvariant() == "true";
    }

    public static async Awaitable Refresh()
    {
        Checked = false;
        if (UnityServices.State != ServicesInitializationState.Initialized
            || AuthManager.Instance == null || !AuthManager.Instance.IsSignedIn) return;
        try
        {
            bool paid = false, pass = false;
            try
            {
                var cfg = await CloudSaveService.Instance.Data.Custom.LoadAsync("config", new HashSet<string> { "paintPaid" });
                paid = cfg.TryGetValue("paintPaid", out var item) && IsTrue(item);
            }
            catch (CloudSaveException e) when (e.Reason == CloudSaveExceptionReason.NotFound) { } // item never created = free

            if (paid)
            {
                var mine = await CloudSaveService.Instance.Data.Player.LoadAsync(
                    new HashSet<string> { "paintPass" }, new LoadOptions(new ProtectedReadAccessClassOptions()));
                pass = mine.TryGetValue("paintPass", out var item) && IsTrue(item);
            }
            Paid = paid; Pass = pass; Checked = true;
        }
        catch (System.Exception e) { Debug.LogWarning("Paint check failed, paint stays locked: " + e.Message); }
    }
}

// The paint screen: pick a part, pick a colour (shown on the character at
// once, free), then PAINT spends the coins and saves. Built in code and opened
// from the home screen.
public class PaintUI : MonoBehaviour
{
    static readonly Color Idle = new Color(0.16f, 0.2f, 0.28f), Picked = new Color(0.85f, 0.62f, 0.1f);

    int part, swatch = -1;
    string draft;
    readonly List<Image> partButtons = new List<Image>(), swatchFrames = new List<Image>();
    TMP_Text info, buyLabel;
    Button buy;
    System.Action onClose;

    public static void Open(Canvas canvas, System.Action onClose)
    {
        var go = new GameObject("PaintPanel", typeof(RectTransform), typeof(CanvasGroup));
        go.transform.SetParent(canvas.transform, false);
        go.AddComponent<PaintUI>().onClose = onClose;
    }

    void Start()
    {
        // Right-hand side, so the character in the middle stays in view.
        var rt = (RectTransform)transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0.5f);
        rt.anchoredPosition = new Vector2(-60f, 0f);
        rt.sizeDelta = new Vector2(540f, 700f);
        gameObject.AddComponent<Image>().color = new Color(0.04f, 0.06f, 0.09f, 0.96f);

        var title = LobbyUI.MakeText(transform, "Title", 40f, new Vector2(0f, 300f), new Vector2(500f, 50f), Color.white);
        title.text = "PAINT"; title.fontStyle = FontStyles.Bold;
        info = LobbyUI.MakeText(transform, "Info", 20f, new Vector2(0f, 250f), new Vector2(500f, 40f), new Color(0.8f, 0.84f, 0.9f));

        for (int i = 0; i < Paint.Parts.Length; i++)
        {
            int p = i;
            var b = LobbyUI.MakeButton(transform, "Part" + i, Paint.Parts[i],
                new Vector2(i % 2 == 0 ? -125f : 125f, 185f - (i / 2) * 58f), new Vector2(236f, 50f), Idle, 20f,
                () => { part = p; Redraw(); }, out _);
            partButtons.Add(b.GetComponent<Image>());
        }

        for (int i = 0; i < CharacterColors.Palette.Length; i++)
        {
            int s = i;
            var b = LobbyUI.MakeButton(transform, "Swatch" + i, "",
                new Vector2(-200f + (i % 5) * 100f, -15f - (i / 5) * 84f), new Vector2(72f, 72f), Color.white, 1f,
                () => { swatch = s; Preview(); Redraw(); }, out _);
            swatchFrames.Add(b.GetComponent<Image>());
            // The colour sits inside a frame; the frame lights up when picked.
            var fill = new GameObject("Fill", typeof(RectTransform)).AddComponent<Image>();
            fill.transform.SetParent(b.transform, false);
            fill.rectTransform.sizeDelta = new Vector2(58f, 58f);
            fill.color = CharacterColors.Palette[i];
            fill.raycastTarget = false;
        }

        buy = LobbyUI.MakeButton(transform, "Buy", "", new Vector2(0f, -190f), new Vector2(490f, 64f),
            new Color(0.20f, 0.55f, 0.30f), 24f, Buy, out buyLabel);
        LobbyUI.MakeButton(transform, "Clear", "REMOVE PAINT", new Vector2(-125f, -270f), new Vector2(236f, 52f),
            new Color(0.25f, 0.27f, 0.33f), 20f, Clear, out _);
        LobbyUI.MakeButton(transform, "Close", "BACK", new Vector2(125f, -270f), new Vector2(236f, 52f),
            new Color(0.25f, 0.27f, 0.33f), 20f, Close, out _);

        draft = ProfileManager.Profile.paint;
        Redraw();
        StartCoroutine(Enter());
        _ = Check();
    }

    async Awaitable Check()
    {
        // Keeps asking while the screen is open: sign-in may still be under way.
        while (this != null)
        {
            await PaintGate.Refresh();
            if (this == null) return;
            Redraw();
            if (PaintGate.Checked) return;
            await Awaitable.WaitForSecondsAsync(3f);
        }
    }

    // Short ease-out slide and fade; reduced motion shows it at once.
    IEnumerator Enter()
    {
        if (ProfileManager.Profile.reducedMotion) yield break;
        var rt = (RectTransform)transform;
        var group = GetComponent<CanvasGroup>();
        Vector2 rest = rt.anchoredPosition;
        for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 0.25f)
        {
            float e = 1f - (1f - t) * (1f - t);
            group.alpha = e;
            rt.anchoredPosition = rest + new Vector2((1f - e) * 40f, 0f);
            yield return null;
        }
        group.alpha = 1f;
        rt.anchoredPosition = rest;
    }

    void Redraw()
    {
        var p = ProfileManager.Profile;
        int cost = GameConfig.Current.paintCost;
        for (int i = 0; i < partButtons.Count; i++) partButtons[i].color = i == part ? Picked : Idle;
        for (int i = 0; i < swatchFrames.Count; i++) swatchFrames[i].color = i == swatch ? Picked : new Color(0.1f, 0.12f, 0.16f);

        info.text = cost + " coins a coat   -   you have " + p.coins.ToString("N0");
        bool can = false;
        if (!PaintGate.Checked) buyLabel.text = "CHECKING...  (needs internet)";
        else if (!PaintGate.Allowed) buyLabel.text = "PAINT IS A PAID EXTRA";
        else if (swatch < 0) buyLabel.text = "PICK A COLOUR";
        else if (p.coins < cost) buyLabel.text = "NEED " + (cost - p.coins) + " MORE COINS";
        else { buyLabel.text = "PAINT " + Paint.Parts[part] + "  -  " + cost; can = true; }
        buy.interactable = can;
    }

    void Preview()
    {
        draft = Paint.WithPart(ProfileManager.Profile.paint, part, CharacterColors.Palette[swatch]);
        Show(draft);
    }

    static void Show(string paint)
    {
        var body = GameObject.Find("MenuCharacter");
        if (body != null) Paint.Apply(body, ProfileManager.Profile.colorIndex, paint);
        // In a lobby the body on show is the networked one.
        foreach (var n in FindObjectsByType<NetworkPlayerSetup>())
            if (n.IsOwner) Paint.Apply(n.gameObject, ProfileManager.Profile.colorIndex, paint);
    }

    void Buy()
    {
        var p = ProfileManager.Profile;
        int cost = GameConfig.Current.paintCost;
        if (!PaintGate.Allowed || swatch < 0 || p.coins < cost) { Redraw(); return; }
        p.coins -= cost;
        p.paint = Paint.WithPart(p.paint, part, CharacterColors.Palette[swatch]);
        ProfileManager.Save();
        Publish();
        swatch = -1;
        Redraw();
    }

    void Clear()
    {
        ProfileManager.Profile.paint = "";
        ProfileManager.Save();
        swatch = -1;
        Publish();
        Redraw();
    }

    // Saved paint onto the menu body and, in a lobby, across to the partner.
    static void Publish()
    {
        Show(ProfileManager.Profile.paint);
        foreach (var n in FindObjectsByType<NetworkPlayerSetup>()) n.RefreshColorFromProfile();
    }

    void Close()
    {
        Show(ProfileManager.Profile.paint); // drop an unpaid preview
        onClose?.Invoke();
        Destroy(gameObject);
    }
}
