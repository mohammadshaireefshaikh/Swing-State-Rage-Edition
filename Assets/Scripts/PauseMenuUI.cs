using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

// In-game back button flow: top-left MENU button opens a confirm panel.
// YES -> back to main menu (shutting down any network session).
// NO -> resume. Single player pauses while the panel is open; multiplayer
// does not (freezing one client's simulation would desync the pair).
public class PauseMenuUI : MonoBehaviour
{
    public GameObject confirmPanel;

    static bool Networked =>
        NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;

    public void OpenConfirm()
    {
        confirmPanel.SetActive(true);
        if (!Networked) Time.timeScale = 0f;
    }

    public void Resume()
    {
        confirmPanel.SetActive(false);
        Time.timeScale = 1f;
    }

    public void ConfirmExit()
    {
        Time.timeScale = 1f;

        // Solo run inside the menu scene: ease the camera back instead of loading.
        if (!CoopRunGuard.InNetworkedRun && GameFlow.Instance != null && GameFlow.Instance.Playing)
        {
            confirmPanel.SetActive(false);
            GameFlow.Instance.ReturnToMenu();
            return;
        }

        // Routed through CoopRunGuard so a deliberate exit does everything an
        // unexpected one does: bank the pair score, release the relay lobby (a
        // bare Shutdown() left the join code alive and re-joinable), and end the
        // run for the partner too.
        if (CoopRunGuard.Instance != null)
        {
            CoopRunGuard.Instance.LeaveRun();
            return;
        }

        // Fallback if the guard is somehow absent.
        if (Networked) NetworkManager.Singleton.Shutdown();
        SceneManager.LoadScene("MainMenu");
    }

    void Update()
    {
        // Escape as a shortcut for the back button.
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (confirmPanel.activeSelf) Resume();
            else OpenConfirm();
        }
    }
}
