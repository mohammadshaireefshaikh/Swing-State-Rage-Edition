using UnityEngine;
using UnityEngine.UI;
using TMPro;

// Multiplayer panel controller. Primary flow: online lobby with share code
// (Unity Relay). Secondary: LAN direct-IP. Status line polls SessionManager.
public class LobbyUI : MonoBehaviour
{
    public TMP_InputField codeInput;
    public TMP_Text statusText;
    public TMP_Text codeDisplay;
    public MainMenuUI menu;

    // Ready-up widgets, built at runtime under this panel (see BuildReadyUI).
    Button readyButton;
    Image readyButtonBg;
    TMP_Text readyButtonLabel;
    TMP_Text readyStateText;
    TMP_Text countdownText;
    Button addFriendButton;
    TMP_Text addFriendLabel;
    bool readyBuilt;

    static readonly Color ReadyOff = new Color(0.20f, 0.55f, 0.30f);
    static readonly Color ReadyOn = new Color(0.85f, 0.55f, 0.05f);

    void OnEnable()
    {
        if (statusText != null) statusText.text = "QUICK MATCH pairs you with a random player.\nOr share a code to play with someone you know.";
        if (!readyBuilt) BuildReadyUI();
    }

    public void CreateLobby()
    {
        if (SessionManager.Instance != null) SessionManager.Instance.CreateLobby();
    }

    // Random matchmaking. Wired to the QUICK MATCH button.
    public void QuickMatch()
    {
        if (SessionManager.Instance != null) SessionManager.Instance.QuickMatch();
    }

    // Offer to friend whoever we just matched with. Only meaningful for
    // strangers, so the button hides itself once they are a friend or a request
    // is already in flight.
    public async void SendFriendRequestToPartner()
    {
        var sm = SessionManager.Instance;
        var fm = FriendsManager.Instance;
        if (sm == null || fm == null) return;

        string id = sm.PartnerPlayerId;
        if (string.IsNullOrEmpty(id)) return;

        await fm.SendRequestById(id);
        UpdateAddFriendUI();
    }

    public void JoinLobby()
    {
        if (SessionManager.Instance != null && codeInput != null)
            SessionManager.Instance.JoinByCode(codeInput.text);
    }

    public void LanHost()
    {
        if (menu != null) menu.CreateRoom();
    }

    public void LanJoin()
    {
        if (menu != null) menu.JoinRoom();
    }

    void Update()
    {
        var sm = SessionManager.Instance;
        if (sm == null) return;

        if (!string.IsNullOrEmpty(sm.Status) && statusText != null)
            statusText.text = sm.Status;

        if (codeDisplay != null)
        {
            if (sm.InLobby && !string.IsNullOrEmpty(sm.JoinCode))
                codeDisplay.text = "CODE:  " + sm.JoinCode + "     PLAYERS:  " + sm.PlayerCount + " / " + SessionManager.LobbySize;
            else
                codeDisplay.text = "";
        }

        UpdateReadyUI();
        UpdateAddFriendUI();
    }

    // ------------------------------------------------------------- add friend

    void UpdateAddFriendUI()
    {
        if (addFriendButton == null) return;

        var sm = SessionManager.Instance;
        var fm = FriendsManager.Instance;
        string id = sm != null ? sm.PartnerPlayerId : "";

        // Needs: somebody to add, a working Friends service, and no existing
        // relationship in either direction.
        bool show = !string.IsNullOrEmpty(id)
                    && fm != null && fm.Ready
                    && !fm.IsFriend(id)
                    && !fm.HasOutgoingRequest(id);

        // An incoming request from them is worth surfacing too, but it belongs
        // on the FRIENDS screen where accept/decline live.
        if (show && fm.HasIncomingRequest(id)) show = false;

        if (addFriendButton.gameObject.activeSelf != show)
            addFriendButton.gameObject.SetActive(show);
    }

    // --------------------------------------------------------------- ready-up

    public void ToggleReady()
    {
        if (ReadyUpController.Instance == null) return;
        ReadyUpController.Instance.SetLocalReady(!ReadyUpController.LocalReady);
    }

    void UpdateReadyUI()
    {
        if (!readyBuilt) return;

        // The ready gate only makes sense with a partner actually connected.
        bool show = ReadyUpController.PartnerPresent;
        if (readyButton != null && readyButton.gameObject.activeSelf != show)
            readyButton.gameObject.SetActive(show);
        if (readyStateText != null && readyStateText.gameObject.activeSelf != show)
            readyStateText.gameObject.SetActive(show);

        if (!show)
        {
            if (countdownText != null) countdownText.text = "";
            return;
        }

        bool me = ReadyUpController.LocalReady;
        if (readyButtonLabel != null) readyButtonLabel.text = me ? "NOT READY" : "READY";
        if (readyButtonBg != null) readyButtonBg.color = me ? ReadyOn : ReadyOff;

        if (readyStateText != null)
        {
            readyStateText.text =
                "YOU  " + Tick(me) + "        PARTNER  " + Tick(ReadyUpController.PartnerReady);
        }

        if (countdownText != null)
        {
            if (!ReadyUpController.CountdownActive)
            {
                countdownText.text = "";
            }
            else
            {
                int secs = Mathf.CeilToInt(ReadyUpController.CountdownRemaining);
                countdownText.text = ReadyUpController.CountdownIsGrace
                    // Grace timer: says out loud that it starts regardless, so
                    // the un-ready player knows the clock is against them.
                    ? "STARTING IN " + secs + "s   (waiting on your partner)"
                    : "STARTING IN " + secs + "s";
                countdownText.color = ReadyUpController.CountdownIsGrace
                    ? new Color(1f, 0.72f, 0.20f)
                    : new Color(0.35f, 0.90f, 0.45f);
            }
        }
    }

    static string Tick(bool on)
    {
        return on ? "<color=#5AE676>READY</color>" : "<color=#9AA0AC>not ready</color>";
    }

    // Built in code rather than authored so the existing lobby card layout is
    // left untouched; anchored to the panel bottom so it sits under whatever the
    // card already contains.
    void BuildReadyUI()
    {
        readyBuilt = true;

        var host = (RectTransform)transform;
        var card = transform.Find("Card") as RectTransform;
        if (card != null) host = card;

        // These y values assume the 840px-tall lobby card with the scene rows
        // shifted up to make room for QUICK MATCH. The block sits below the LAN
        // row (bottom edge -129) and above BackButton (top edge -348); changing
        // the card height or the scene layout means recomputing all of them.
        addFriendButton = MakeButton(host, "AddFriendButton", "+  ADD FRIEND",
                                     new Vector2(0f, -160f), new Vector2(240f, 44f),
                                     new Color(0.20f, 0.45f, 0.75f), 19f,
                                     SendFriendRequestToPartner, out addFriendLabel);
        addFriendButton.gameObject.SetActive(false);

        readyStateText = MakeText(host, "ReadyState", 22f, new Vector2(0f, -210f),
                                  new Vector2(640f, 30f), new Color(0.85f, 0.88f, 0.93f));
        countdownText = MakeText(host, "Countdown", 26f, new Vector2(0f, -320f),
                                 new Vector2(700f, 34f), new Color(0.35f, 0.9f, 0.45f));

        readyButton = MakeButton(host, "ReadyButton", "READY",
                                 new Vector2(0f, -262f), new Vector2(260f, 56f),
                                 ReadyOff, 24f, ToggleReady, out readyButtonLabel);
        readyButtonBg = readyButton.GetComponent<Image>();

        readyButton.gameObject.SetActive(false);
        readyStateText.gameObject.SetActive(false);
    }

    static Button MakeButton(Transform parent, string name, string label, Vector2 pos,
                             Vector2 size, Color colour, float fontSize,
                             UnityEngine.Events.UnityAction onClick, out TMP_Text labelText)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;

        var bg = go.AddComponent<Image>();
        bg.color = colour;
        var btn = go.AddComponent<Button>();
        btn.targetGraphic = bg;
        btn.onClick.AddListener(onClick);

        labelText = MakeText(go.transform, "Label", fontSize, Vector2.zero, size, Color.white);
        labelText.text = label;
        labelText.fontStyle = FontStyles.Bold;
        var lrt = labelText.rectTransform;
        lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one;
        lrt.offsetMin = Vector2.zero; lrt.offsetMax = Vector2.zero;

        return btn;
    }

    static TMP_Text MakeText(Transform parent, string name, float size, Vector2 pos,
                             Vector2 sizeDelta, Color colour)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = sizeDelta;
        var t = go.AddComponent<TextMeshProUGUI>();
        t.fontSize = size;
        t.alignment = TextAlignmentOptions.Center;
        t.color = colour;
        t.richText = true;
        t.raycastTarget = false;
        if (TMP_Settings.defaultFontAsset != null) t.font = TMP_Settings.defaultFontAsset;
        return t;
    }
}
