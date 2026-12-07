using System.Collections;
using TMPro;
using UnityEngine;

// HUD + end screen for endless mode. Shows the live score during play, and
// on game over shows final score, high score, and a small reward animation
// when the player beats their best. Subscribes to DemoGameManager events.
public class EndlessUI : MonoBehaviour
{
    [Header("Live HUD")]
    public TMP_Text liveScoreText;

    [Header("End screen")]
    public GameObject endPanel;
    public TMP_Text finalScoreText;
    public TMP_Text highScoreText;
    public GameObject newHighBadge;   // "NEW HIGH SCORE!" reward, animated

    void Awake()
    {
        if (endPanel != null) endPanel.SetActive(false);
        if (newHighBadge != null) newHighBadge.SetActive(false);
    }

    void OnEnable()
    {
        DemoGameManager.ScoreChanged += OnScoreChanged;
        DemoGameManager.GameOver += OnGameOver;
    }

    void OnDisable()
    {
        DemoGameManager.ScoreChanged -= OnScoreChanged;
        DemoGameManager.GameOver -= OnGameOver;
    }

    void OnScoreChanged(int score)
    {
        if (liveScoreText != null) liveScoreText.text = score.ToString();
    }

    void OnGameOver(int score, int highScore, bool newHigh)
    {
        if (endPanel != null) endPanel.SetActive(true);
        if (finalScoreText != null) finalScoreText.text = "SCORE  " + score;
        if (highScoreText != null) highScoreText.text = "BEST  " + highScore;

        if (newHighBadge != null)
        {
            newHighBadge.SetActive(newHigh);
            if (newHigh) StartCoroutine(RewardPop(newHighBadge.transform));
        }
    }

    // Small achievement-style pop: scale bounce + settle. Unscaled so it plays
    // even if the game is paused.
    IEnumerator RewardPop(Transform t)
    {
        float d = 0.5f;
        float e = 0f;
        while (e < d)
        {
            e += Time.unscaledDeltaTime;
            float k = e / d;
            // overshoot then settle
            float s = k < 0.6f ? Mathf.Lerp(0f, 1.25f, k / 0.6f)
                               : Mathf.Lerp(1.25f, 1f, (k - 0.6f) / 0.4f);
            t.localScale = Vector3.one * s;
            yield return null;
        }
        t.localScale = Vector3.one;
    }

    // Co-op: a local scene reload (Retry) would rip one client out of the
    // shared session, and a bare Shutdown leaves the relay lobby joinable. Both
    // buttons end the run for the pair the same way the pause menu does.
    static bool LeaveCoopRun()
    {
        if (!CoopRunGuard.InNetworkedRun || CoopRunGuard.Instance == null) return false;
        CoopRunGuard.Instance.LeaveRun();
        return true;
    }

    // Button hooks.
    public void Retry()
    {
        if (LeaveCoopRun()) return;
        // Solo run inside the menu scene: both buttons ease back to the menu.
        if (GameFlow.Instance != null) { GameFlow.Instance.ReturnToMenu(); return; }
        Time.timeScale = 1f;
        UnityEngine.SceneManagement.SceneManager.LoadScene(
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
    }

    public void ToMenu()
    {
        if (LeaveCoopRun()) return;
        if (GameFlow.Instance != null) { GameFlow.Instance.ReturnToMenu(); return; }
        Time.timeScale = 1f;
        var nm = Unity.Netcode.NetworkManager.Singleton;
        if (nm != null && nm.IsListening) nm.Shutdown();
        UnityEngine.SceneManagement.SceneManager.LoadScene("MainMenu");
    }
}
