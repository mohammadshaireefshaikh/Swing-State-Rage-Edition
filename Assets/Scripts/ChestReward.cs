using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The end-of-run reward on the game over card. Order on screen: the score
// counts up, the chest plays, the coins count up, then the buttons appear,
// so the player reads the result before the reward.
//
// The chest is drawn from plain UI pieces and animated here (PRD v2, seven
// steps): wobble and squash, stretch, slam with a few frozen frames and a
// shake, light rays, shockwave, stars, floating dust. About 2.5 s. A tap or
// click skips to the open chest; with reduced motion on it starts there.
// Unscaled time throughout.
public class ChestReward : MonoBehaviour
{
    static readonly Color Wood = new Color(0.45f, 0.26f, 0.12f), WoodDark = new Color(0.33f, 0.18f, 0.08f);
    static readonly Color Gold = new Color(1f, 0.78f, 0.15f);

    RectTransform card, chest, lid, rays, ring;
    Image glow;
    TMP_Text coinText;
    readonly List<RectTransform> dust = new List<RectTransform>();
    bool skip, open;

    public static void Show(RectTransform card, TMP_Text scoreText, int score, int coins, bool offerLeave, UnityEngine.Events.UnityAction leave)
    {
        var old = card.GetComponent<ChestReward>();
        if (old != null) return; // one chest per run
        var c = card.gameObject.AddComponent<ChestReward>();
        c.card = card;
        c.StartCoroutine(c.Run(scoreText, score, coins, offerLeave, leave));
    }

    IEnumerator Run(TMP_Text scoreText, int score, int coins, bool offerLeave, UnityEngine.Events.UnityAction leave)
    {
        // Make room: the card grows and its rows move apart around the chest.
        const float Grow = 240f;
        card.sizeDelta += new Vector2(0f, Grow);
        var buttons = new List<GameObject>();
        foreach (RectTransform child in card)
        {
            bool isButton = child.GetComponent<Button>() != null;
            child.anchoredPosition += new Vector2(0f, isButton ? -Grow * 0.5f : Grow * 0.5f);
            if (isButton) buttons.Add(child.gameObject);
        }
        if (offerLeave)
        {
            // Splitting the pair is its own button; RETRY and MENU keep it together.
            foreach (var b in buttons) ((RectTransform)b.transform).anchoredPosition += new Vector2(-110f, 0f);
            var lb = LobbyUI.MakeButton(card, "LeaveButton", "LEAVE", new Vector2(225f, -260f), new Vector2(160f, 64f),
                                        new Color(0.55f, 0.16f, 0.16f), 24f, leave, out _);
            buttons.Add(lb.gameObject);
        }
        foreach (var b in buttons) b.SetActive(false);
        Build();

        skip = ProfileManager.Profile.reducedMotion;

        // 0. Score counts up.
        yield return Count(scoreText, "SCORE  ", score, 0.6f);
        yield return Wait(0.15f);

        // 1. Wobble faster and faster, then squash down. Rattles speed up with it.
        float nextRattle = 0f;
        for (float t = 0f; t < 0.9f && !skip; t += Time.unscaledDeltaTime)
        {
            if (t >= nextRattle) { Juice.Sfx("rattle", 0.9f + t * 0.5f, 0.55f); nextRattle = t + Mathf.Lerp(0.16f, 0.05f, t / 0.9f); }
            float k = t / 0.9f;
            chest.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * Mathf.Lerp(10f, 55f, k)) * Mathf.Lerp(3f, 9f, k));
            float squash = Mathf.InverseLerp(0.75f, 1f, k);
            chest.localScale = new Vector3(1f + 0.25f * squash, 1f - 0.3f * squash, 1f);
            yield return null;
        }
        chest.localRotation = Quaternion.identity;

        // 2. Spring up tall and bounce back.
        for (float t = 0f; t < 0.25f && !skip; t += Time.unscaledDeltaTime)
        {
            float k = t / 0.25f, tall = Mathf.Sin(k * Mathf.PI);
            chest.localScale = new Vector3(1f - 0.2f * tall, 1f + 0.35f * tall, 1f);
            yield return null;
        }
        chest.localScale = Vector3.one;

        // 3. Slam: the lid flies open, the picture holds for 4 frames, then shakes.
        // 4. The light comes on with the slam and keeps turning (see Update).
        Open();
        Juice.Sfx("slam", 1f, 0.9f);
        Juice.Sfx("reveal", 1f, 0.6f);
        for (int i = 0; i < 4 && !skip; i++) yield return null;
        CameraFollow.Shake(0.35f);
        Vector2 home = card.anchoredPosition;

        // 5 + 6. Shockwave ring rushes out while the stars shoot and pop.
        var stars = new List<RectTransform>();
        var dirs = new List<Vector2>();
        for (int i = 0; i < 9 && !skip; i++)
        {
            var s = LobbyUI.MakeText(card, "Star", 44f, chest.anchoredPosition, new Vector2(60f, 60f), Gold);
            s.text = "*"; // the game font has no star glyph (it drew an empty box)
            s.fontStyle = FontStyles.Bold;
            stars.Add(s.rectTransform);
            float a = (20f + i * 17.5f) * Mathf.Deg2Rad; // a fan upward
            dirs.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Random.Range(230f, 380f));
        }
        for (float t = 0f; t < 0.8f && !skip; t += Time.unscaledDeltaTime)
        {
            float k = t / 0.8f;
            card.anchoredPosition = home + (t < 0.15f ? Random.insideUnitCircle * 9f : Vector2.zero);
            float rk = Mathf.Clamp01(t / 0.4f);
            ring.localScale = Vector3.one * Mathf.Lerp(0.5f, 9f, rk);
            ring.GetComponent<Image>().color = new Color(1f, 0.95f, 0.7f, 0.7f * (1f - rk));
            for (int i = 0; i < stars.Count; i++)
            {
                stars[i].anchoredPosition = chest.anchoredPosition + dirs[i] * (1f - (1f - k) * (1f - k));
                // Grow, then pop like a bubble at the end.
                stars[i].localScale = Vector3.one * (k < 0.8f ? Mathf.Lerp(0.3f, 1f, k / 0.8f) : Mathf.Lerp(1.5f, 0f, (k - 0.8f) / 0.2f));
            }
            yield return null;
        }
        card.anchoredPosition = home;
        if (!skip) Juice.Sfx("pop", 1.2f, 0.4f);
        ring.gameObject.SetActive(false);
        foreach (var s in stars) Destroy(s.gameObject);

        // Coins count up, then the buttons.
        coinText.gameObject.SetActive(true);
        yield return Count(coinText, "+", coins, 0.7f);
        coinText.text = "+" + coins + " COINS      TOTAL  " + ProfileManager.Profile.coins.ToString("N0");
        foreach (var b in buttons) b.SetActive(true);
    }

    void Update()
    {
        // Past the first frame, so the click that ended the run cannot skip it.
        if (Time.frameCount > startFrame + 5 && Input.GetMouseButtonDown(0)) skip = true;
        if (!open) return;
        // 4. Turning rays.  7. Dust floats up until the screen closes.
        bool calm = ProfileManager.Profile.reducedMotion;
        if (!calm) rays.Rotate(0f, 0f, 25f * Time.unscaledDeltaTime);
        foreach (var d in dust)
        {
            if (calm) { d.gameObject.SetActive(false); continue; }
            Vector2 p = d.anchoredPosition + new Vector2(0f, 60f * Time.unscaledDeltaTime);
            if (p.y > chest.anchoredPosition.y + 190f) p = chest.anchoredPosition + new Vector2(Random.Range(-90f, 90f), Random.Range(0f, 40f));
            d.anchoredPosition = p;
        }
    }

    int startFrame;
    void Awake() { startFrame = Time.frameCount; }

    void Open()
    {
        open = true;
        lid.anchoredPosition += new Vector2(-14f, 46f);
        lid.localRotation = Quaternion.Euler(0f, 0f, 24f);
        glow.gameObject.SetActive(true);
        rays.gameObject.SetActive(true);
        ring.gameObject.SetActive(true);
        foreach (var d in dust) d.gameObject.SetActive(true);
    }

    IEnumerator Wait(float seconds)
    {
        for (float t = 0f; t < seconds && !skip; t += Time.unscaledDeltaTime) yield return null;
    }

    IEnumerator Count(TMP_Text text, string prefix, int to, float seconds)
    {
        for (float t = 0f; t < seconds && !skip; t += Time.unscaledDeltaTime)
        {
            string next = prefix + Mathf.RoundToInt(to * Mathf.SmoothStep(0f, 1f, t / seconds));
            if (next != text.text && Time.frameCount % 3 == 0) Juice.Sfx("tick", 1.1f, 0.25f);
            text.text = next;
            yield return null;
        }
        text.text = prefix + to;
    }

    // --------------------------------------------------------------- drawing

    void Build()
    {
        var centre = new Vector2(0f, -55f);
        rays = Rect("Rays", card, centre, Vector2.zero, Color.clear);
        for (int i = 0; i < 8; i++)
        {
            var r = Rect("Ray", rays, Vector2.zero, new Vector2(16f, 330f), new Color(1f, 0.85f, 0.3f, 0.22f));
            r.localRotation = Quaternion.Euler(0f, 0f, i * 22.5f);
        }
        ring = Rect("Ring", card, centre, new Vector2(60f, 60f), Color.clear);
        ring.GetComponent<Image>().sprite = TouchControls.MakeCircleSprite();

        chest = Rect("Chest", card, centre, Vector2.zero, Color.clear);
        glow = Rect("Glow", chest, new Vector2(0f, 34f), new Vector2(150f, 40f), new Color(1f, 0.9f, 0.4f)).GetComponent<Image>();
        Rect("Body", chest, new Vector2(0f, -22f), new Vector2(170f, 96f), Wood);
        Rect("Band", chest, new Vector2(0f, -22f), new Vector2(170f, 14f), Gold);
        Rect("Lock", chest, new Vector2(0f, -10f), new Vector2(26f, 32f), Gold);
        lid = Rect("Lid", chest, new Vector2(0f, 46f), new Vector2(180f, 44f), WoodDark);
        Rect("LidBand", lid, Vector2.zero, new Vector2(180f, 10f), Gold);

        for (int i = 0; i < 10; i++)
        {
            var d = Rect("Dust", card, centre + new Vector2(Random.Range(-90f, 90f), Random.Range(0f, 180f)), Vector2.one * Random.Range(5f, 10f), new Color(1f, 0.9f, 0.5f, 0.8f));
            d.GetComponent<Image>().sprite = TouchControls.MakeCircleSprite();
            dust.Add(d);
            d.gameObject.SetActive(false);
        }

        coinText = LobbyUI.MakeText(card, "ChestCoins", 30f, centre + new Vector2(0f, -120f), new Vector2(580f, 40f), Gold);
        coinText.fontStyle = FontStyles.Bold;
        coinText.gameObject.SetActive(false);
        glow.gameObject.SetActive(false);
        rays.gameObject.SetActive(false);
        ring.gameObject.SetActive(false);
    }

    static RectTransform Rect(string name, Transform parent, Vector2 pos, Vector2 size, Color colour)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        var img = go.AddComponent<Image>();
        img.color = colour;
        img.raycastTarget = false;
        return rt;
    }
}
