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
        if (finalScoreText != null) finalScoreText.text = "SCORE  0";
        if (highScoreText != null) highScoreText.text = (DemoGameManager.LastRunCoop ? "CO-OP BEST  " : "SOLO BEST  ") + highScore;

        // One chest per run, on this card (each co-op player sees their own).
        var card = endPanel != null ? endPanel.transform.Find("Card") as RectTransform : null;
        if (card != null && finalScoreText != null)
            ChestReward.Show(card, finalScoreText, score, DemoGameManager.LastChestCoins, Net.Listening, Leave);
        else if (finalScoreText != null) finalScoreText.text = "SCORE  " + score;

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

    // Button hooks. In a connected run both buttons take the PAIR back to
    // the lobby, still connected (the host reloads it for both). RETRY also
    // readies this player up, so two RETRY presses start the next run.
    // Leaving the partner is the separate LEAVE button.
    public void Retry()
    {
        // Solo: straight back into a new run, no stop at the home screen.
        if (!Net.Listening && GameFlow.Instance != null) { GameFlow.Instance.RetrySolo(); return; }
        ReadyUpController.ReadyOnReturn = true;
        ToMenu();
    }

    public void ToMenu()
    {
        if (GameFlow.Instance != null)
        {
            if (Net.Listening) GameFlow.Instance.BackToLobby();
            else GameFlow.Instance.ReturnToMenu();
            return;
        }
        // LAN run in GameScene: no lobby to go back to.
        if (CoopRunGuard.InNetworkedRun && CoopRunGuard.Instance != null) { CoopRunGuard.Instance.LeaveRun(); return; }
        Time.timeScale = 1f;
        UnityEngine.SceneManagement.SceneManager.LoadScene("MainMenu");
    }

    public void Leave()
    {
        if (CoopRunGuard.Instance != null) CoopRunGuard.Instance.LeaveRun();
    }
}
