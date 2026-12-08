using System.Collections.Generic;
using TMPro;
using Unity.Services.Friends.Models;
using UnityEngine;
using UnityEngine.UI;

// Friends screen: your shareable handle, an add-by-name box, incoming and
// outgoing requests, and the friends list with each pair's shared best score.
//
// The whole thing is built at runtime under `content`, rather than authored as
// scene objects, because the rows are dynamic — you cannot author "one row per
// friend" in a scene, and hand-wiring a template prefab plus its buttons is
// more moving parts than generating it. Only the panel root needs wiring.
//
// Everything is TextMeshPro per the project convention; no legacy UI.Text.
public class FriendsUI : MonoBehaviour
{
    public MainMenuUI menu;

    // Layout constants — tuned to match the other menu cards.
    const float CardWidth = 900f;
    const float CardHeight = 640f;
    const float RowHeight = 54f;

    RectTransform content;
    TMP_Text handleText;
    TMP_Text statusText;
    TMP_InputField addInput;

    readonly List<GameObject> rows = new List<GameObject>();
    bool built;
    float refreshTimer;

    void OnEnable()
    {
        if (!built) Build();
        FriendsManager.Changed += Redraw;
        Redraw();
    }

    void OnDisable()
    {
        FriendsManager.Changed -= Redraw;
    }

    void Update()
    {
        var fm = FriendsManager.Instance;
        if (fm == null) return;

        // The service pushes changes via events, but the handle and any error
        // message arrive during async init, so poll those cheaply.
        if (handleText != null)
        {
            handleText.text = string.IsNullOrEmpty(fm.MyName)
                ? "YOUR NAME:  (setting up...)"
                : "YOUR NAME:  <color=#FFB80D>" + fm.MyName + "</color>       share this with friends";
        }

        if (statusText != null && !string.IsNullOrEmpty(fm.Status))
            statusText.text = fm.Status;

        // Cheap safety net: relationship events can be missed if the
        // notification socket drops, so re-read the lists every few seconds.
        refreshTimer -= Time.unscaledDeltaTime;
        if (refreshTimer <= 0f)
        {
            refreshTimer = 3f;
            if (fm.Ready) Redraw();
        }
    }

    // ------------------------------------------------------------------ actions

    public async void OnSendRequest()
    {
        var fm = FriendsManager.Instance;
        if (fm == null || addInput == null) return;
        bool ok = await fm.SendRequestByName(addInput.text);
        if (ok) addInput.text = "";
        Redraw();
    }

    public void OnBack()
    {
        if (menu != null) menu.ShowHome();
        else gameObject.SetActive(false);
    }

    // --------------------------------------------------------------- rendering

    void Redraw()
    {
        if (!built || content == null) return;

        foreach (var r in rows) if (r != null) Destroy(r);
        rows.Clear();

        var fm = FriendsManager.Instance;
        if (fm == null || !fm.Ready)
        {
            AddHeader(fm == null ? "Friends service starting..." : "Friends service unavailable");
            return;
        }

        var incoming = fm.Incoming;
        var outgoing = fm.Outgoing;
        var friends = fm.Friends;

        if (incoming.Count > 0)
        {
            AddHeader("FRIEND REQUESTS  (" + incoming.Count + ")");
            foreach (var r in incoming) AddIncomingRow(r);
        }

        if (outgoing.Count > 0)
        {
            AddHeader("SENT  (" + outgoing.Count + ")");
            foreach (var r in outgoing) AddOutgoingRow(r);
        }

        AddHeader("FRIENDS  (" + friends.Count + ")");
        if (friends.Count == 0)
            AddHeader("No friends yet - send a request using their Name#tag above.", 18f);
        else
            foreach (var r in friends) AddFriendRow(r);
    }

    void AddIncomingRow(Relationship r)
    {
        string id = r.Member != null ? r.Member.Id : null;
        var row = NewRow(FriendsManager.DisplayName(r), "wants to be friends");
        AddRowButton(row, "ACCEPT", UiStyle.Go, 2, async () =>
        {
            await FriendsManager.Instance.Accept(id); Redraw();
        });
        AddRowButton(row, "DECLINE", UiStyle.Neutral, 1, async () =>
        {
            await FriendsManager.Instance.Decline(id); Redraw();
        });
    }

    void AddOutgoingRow(Relationship r)
    {
        string id = r.Member != null ? r.Member.Id : null;
        var row = NewRow(FriendsManager.DisplayName(r), "request pending");
        AddRowButton(row, "CANCEL", UiStyle.Neutral, 1, async () =>
        {
            await FriendsManager.Instance.CancelOutgoing(id); Redraw();
        });
    }

    void AddFriendRow(Relationship r)
    {
        string id = r.Member != null ? r.Member.Id : null;

        // The pair's shared best — this is the per-friendship score, so the same
        // player shows a different number next to each different friend.
        var pair = ProfileManager.GetPair(id);
        string sub = pair != null && pair.highScore > 0
            ? "BEST TOGETHER  <color=#FFB80D>" + pair.highScore + "</color>"
            : "no runs together yet";

        bool online = FriendsManager.IsOnline(r);
        var row = NewRow(FriendsManager.DisplayName(r) + (online ? "  <color=#5AE676>online</color>" : ""), sub);
        // Invites only reach friends who are online at this moment.
        if (online)
            AddRowButton(row, "INVITE", UiStyle.Go, 2, async () =>
            {
                await FriendsManager.Instance.Invite(id); Redraw();
            });
        AddRowButton(row, "REMOVE", UiStyle.Danger, 1, async () =>
        {
            await FriendsManager.Instance.RemoveFriend(id); Redraw();
        });
    }

    // ----------------------------------------------------------- row primitives

    void AddHeader(string label, float size = 22f)
    {
        var go = new GameObject("Header", typeof(RectTransform));
        go.transform.SetParent(content, false);
        var le = go.AddComponent<LayoutElement>();
        le.minHeight = 38f; le.preferredHeight = 38f;
        var t = Text(go.transform, label, size, TextAlignmentOptions.Left,
                     new Color(0.62f, 0.66f, 0.74f), FontStyles.Bold);
        Stretch(t.rectTransform, 8f);
        rows.Add(go);
    }

    GameObject NewRow(string title, string subtitle)
    {
        var go = new GameObject("Row", typeof(RectTransform));
        go.transform.SetParent(content, false);
        var le = go.AddComponent<LayoutElement>();
        le.minHeight = RowHeight; le.preferredHeight = RowHeight;

        var bg = go.AddComponent<Image>();
        bg.color = new Color(1f, 1f, 1f, 0.05f);

        var nameT = Text(go.transform, title, 24f, TextAlignmentOptions.Left,
                         Color.white, FontStyles.Bold);
        var nrt = nameT.rectTransform;
        nrt.anchorMin = new Vector2(0f, 0.5f); nrt.anchorMax = new Vector2(0f, 0.5f);
        nrt.pivot = new Vector2(0f, 0.5f);
        nrt.anchoredPosition = new Vector2(14f, 12f);
        nrt.sizeDelta = new Vector2(420f, 26f);

        var subT = Text(go.transform, subtitle, 17f, TextAlignmentOptions.Left,
                        new Color(0.72f, 0.75f, 0.82f), FontStyles.Normal);
        var srt = subT.rectTransform;
        srt.anchorMin = new Vector2(0f, 0.5f); srt.anchorMax = new Vector2(0f, 0.5f);
        srt.pivot = new Vector2(0f, 0.5f);
        srt.anchoredPosition = new Vector2(14f, -12f);
        srt.sizeDelta = new Vector2(500f, 22f);

        rows.Add(go);
        return go;
    }

    // slotFromRight lets several buttons sit on one row without a layout group.
    void AddRowButton(GameObject row, string label, Color colour, int slotFromRight,
                      System.Action onClick)
    {
        const float w = 116f, h = 38f, gap = 8f;

        var go = new GameObject(label + "Button", typeof(RectTransform));
        go.transform.SetParent(row.transform, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(1f, 0.5f); rt.anchorMax = new Vector2(1f, 0.5f);
        rt.pivot = new Vector2(1f, 0.5f);
        rt.anchoredPosition = new Vector2(-(12f + (slotFromRight - 1) * (w + gap)), 0f);
        rt.sizeDelta = new Vector2(w, h);

        var img = go.AddComponent<Image>();
        var btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        UiStyle.Apply(btn, img, colour);

        var t = Text(go.transform, label, 18f, TextAlignmentOptions.Center,
                     Color.white, FontStyles.Bold);
        Stretch(t.rectTransform, 0f);
        t.raycastTarget = false;

        // REMOVE can't be undone: the first tap asks, a second tap within 3s
        // does it. Every action locks the row's buttons until the list redraws,
        // so a slow network can't turn one tap into two requests.
        bool destructive = label == "REMOVE";
        float armedUntil = -1f;
        btn.onClick.AddListener(() =>
        {
            if (destructive && Time.unscaledTime > armedUntil)
            {
                armedUntil = Time.unscaledTime + 3f;
                t.text = "SURE?";
                StartCoroutine(Disarm(t, label, () => armedUntil));
                return;
            }
            foreach (var b in row.GetComponentsInChildren<Button>()) b.interactable = false;
            t.text = "...";
            onClick();
        });
    }

    static System.Collections.IEnumerator Disarm(TMP_Text t, string label, System.Func<float> until)
    {
        while (Time.unscaledTime <= until()) yield return null;
        if (t != null && t.text == "SURE?") t.text = label;
    }

    // --------------------------------------------------------------- scaffolding

    void Build()
    {
        built = true;

        var card = new GameObject("Card", typeof(RectTransform));
        card.transform.SetParent(transform, false);
        var crt = card.GetComponent<RectTransform>();
        crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0.5f, 0.5f);
        crt.anchoredPosition = Vector2.zero;
        crt.sizeDelta = new Vector2(CardWidth, CardHeight);
        var cbg = card.AddComponent<Image>();
        cbg.color = new Color(0.04f, 0.04f, 0.07f, 0.94f);

        // Title
        var title = Text(card.transform, "FRIENDS", 40f, TextAlignmentOptions.Center,
                         Color.white, FontStyles.Bold);
        Place(title.rectTransform, new Vector2(0f, CardHeight * 0.5f - 44f), new Vector2(600f, 52f));

        var underline = new GameObject("TitleUnderline", typeof(RectTransform));
        underline.transform.SetParent(card.transform, false);
        Place(underline.GetComponent<RectTransform>(),
              new Vector2(0f, CardHeight * 0.5f - 74f), new Vector2(120f, 4f));
        underline.AddComponent<Image>().color = new Color(1f, 0.72f, 0.05f);

        // Your handle
        handleText = Text(card.transform, "YOUR NAME:", 20f, TextAlignmentOptions.Center,
                          new Color(0.82f, 0.85f, 0.9f), FontStyles.Normal);
        Place(handleText.rectTransform, new Vector2(0f, CardHeight * 0.5f - 108f),
              new Vector2(CardWidth - 60f, 30f));

        // Add-friend row
        addInput = MakeInput(card.transform, "Friend's Name#tag",
                             new Vector2(-110f, CardHeight * 0.5f - 156f),
                             new Vector2(520f, 46f));

        MakeButton(card.transform, "SEND REQUEST", UiStyle.Info,
                   new Vector2(268f, CardHeight * 0.5f - 156f), new Vector2(220f, 46f),
                   OnSendRequest);

        // Status line
        statusText = Text(card.transform, "", 18f, TextAlignmentOptions.Center,
                          new Color(1f, 0.72f, 0.35f), FontStyles.Normal);
        Place(statusText.rectTransform, new Vector2(0f, CardHeight * 0.5f - 194f),
              new Vector2(CardWidth - 60f, 26f));

        // Scrolling list
        var viewport = new GameObject("Viewport", typeof(RectTransform));
        viewport.transform.SetParent(card.transform, false);
        var vrt = viewport.GetComponent<RectTransform>();
        Place(vrt, new Vector2(0f, -34f), new Vector2(CardWidth - 60f, CardHeight - 300f));
        viewport.AddComponent<Image>().color = new Color(1f, 1f, 1f, 0.03f);
        viewport.AddComponent<Mask>().showMaskGraphic = true;

        var contentGO = new GameObject("Content", typeof(RectTransform));
        contentGO.transform.SetParent(viewport.transform, false);
        content = contentGO.GetComponent<RectTransform>();
        content.anchorMin = new Vector2(0f, 1f); content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.anchoredPosition = Vector2.zero;
        content.sizeDelta = new Vector2(0f, 0f);

        var vlg = contentGO.AddComponent<VerticalLayoutGroup>();
        vlg.spacing = 6f;
        vlg.padding = new RectOffset(6, 6, 6, 6);
        vlg.childForceExpandHeight = false;
        vlg.childControlHeight = true;
        vlg.childControlWidth = true;
        vlg.childForceExpandWidth = true;
        var fitter = contentGO.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var scroll = viewport.AddComponent<ScrollRect>();
        scroll.content = content;
        scroll.viewport = vrt;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 28f;

        // Back
        MakeButton(card.transform, "BACK", UiStyle.Gold,
                   new Vector2(0f, -CardHeight * 0.5f + 44f), new Vector2(220f, 54f),
                   OnBack);
    }

    // ------------------------------------------------------------------ helpers

    static void Place(RectTransform rt, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    static void Stretch(RectTransform rt, float inset)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(inset, 0f);
        rt.offsetMax = new Vector2(-inset, 0f);
    }

    static TMP_Text Text(Transform parent, string value, float size,
                         TextAlignmentOptions align, Color colour, FontStyles style)
    {
        var go = new GameObject("Text", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        t.text = value;
        t.fontSize = size;
        t.alignment = align;
        t.color = colour;
        t.fontStyle = style;
        t.richText = true;
        t.raycastTarget = false;
        if (TMP_Settings.defaultFontAsset != null) t.font = TMP_Settings.defaultFontAsset;
        return t;
    }

    static void MakeButton(Transform parent, string label, Color colour,
                           Vector2 pos, Vector2 size, UnityEngine.Events.UnityAction onClick)
    {
        var go = new GameObject(label + "Button", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        Place(go.GetComponent<RectTransform>(), pos, size);
        var img = go.AddComponent<Image>();
        var btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        UiStyle.Apply(btn, img, colour);
        btn.onClick.AddListener(onClick);
        var t = Text(go.transform, label, 20f, TextAlignmentOptions.Center,
                     Color.white, FontStyles.Bold);
        Stretch(t.rectTransform, 0f);
    }

    static TMP_InputField MakeInput(Transform parent, string placeholder,
                                    Vector2 pos, Vector2 size)
    {
        var go = new GameObject("Input", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        Place(go.GetComponent<RectTransform>(), pos, size);
        var bg = go.AddComponent<Image>();
        bg.color = new Color(1f, 1f, 1f, 0.10f);

        var textArea = new GameObject("Text Area", typeof(RectTransform));
        textArea.transform.SetParent(go.transform, false);
        var art = textArea.GetComponent<RectTransform>();
        art.anchorMin = Vector2.zero; art.anchorMax = Vector2.one;
        art.offsetMin = new Vector2(12f, 4f); art.offsetMax = new Vector2(-12f, -4f);
        textArea.AddComponent<RectMask2D>();

        var ph = Text(textArea.transform, placeholder, 20f, TextAlignmentOptions.Left,
                      new Color(0.6f, 0.62f, 0.68f), FontStyles.Italic);
        Stretch(ph.rectTransform, 0f);

        var txt = Text(textArea.transform, "", 20f, TextAlignmentOptions.Left,
                       Color.white, FontStyles.Normal);
        Stretch(txt.rectTransform, 0f);
        txt.raycastTarget = false;

        var input = go.AddComponent<TMP_InputField>();
        input.textViewport = art;
        input.textComponent = txt;
        input.placeholder = ph;
        input.targetGraphic = bg;
        input.characterLimit = 40;
        input.lineType = TMP_InputField.LineType.SingleLine;
        return input;
    }
}
