using UnityEngine;
using UnityEngine.UI;
using TMPro;

// Multiplayer panel controller. Primary flow: online lobby with share code
// (Unity Relay). Secondary: LAN direct-IP. Status line polls SessionManager.
public class LobbyUI : MonoBehaviour
{
    public InputField codeInput;
    public TMP_Text statusText;
    public TMP_Text codeDisplay;
    public MainMenuUI menu;

    void OnEnable()
    {
        if (statusText != null) statusText.text = "Add a friend by lobby code. No friends list yet -\ncreate a lobby and send them your code!";
    }

    public void CreateLobby()
    {
        if (SessionManager.Instance != null) SessionManager.Instance.CreateLobby();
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
    }
}
