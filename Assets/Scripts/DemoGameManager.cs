using System;
using UnityEngine;

// Endless mode rules (attached to the player). Score = how high you climb
// with the web-swing. The run ends when you fall too far below your peak
// height, or when a brick cuts the rope between the two players.
public class DemoGameManager : MonoBehaviour
{
    public static event Action<int> ScoreChanged;        // live score
    public static event Action<int, int, bool> GameOver; // score, best for this kind of run, isNewBest

    // Result of the run that just ended, for the game over screen.
    public static bool LastRunCoop { get; private set; }
    public static int LastChestCoins { get; private set; }
    // True from game over until the next run starts on this machine.
    public static bool RunOver { get; private set; }

    public float StartY => startY;
    public int Score => score;

    float startY;
    float peakY;
    int score;
    bool over;
    bool resumed;

    void Start()
    {
        RunOver = false;
        if (resumed) { ScoreChanged?.Invoke(score); return; }
        startY = transform.position.y;
        peakY = startY;
        score = 0;
        over = false;
        ScoreChanged?.Invoke(0);
    }

    // The host left mid-run: this offline body carries on from the networked
    // one's start height and score instead of starting again from zero.
    public void Resume(float fromStartY, int fromScore)
    {
        resumed = true;
        over = false;
        RunOver = false;
        startY = fromStartY;
        score = fromScore;
        peakY = Mathf.Max(transform.position.y, startY + score / GameConfig.Current.scorePerUnit);
        ScoreChanged?.Invoke(score);
    }

    void Update()
    {
        if (over) return;

        var cfg = GameConfig.Current;
        float y = transform.position.y;
        if (y > peakY)
        {
            peakY = y;
            int s = Mathf.FloorToInt((peakY - startY) * cfg.scorePerUnit);
            if (s > score) { score = s; ScoreChanged?.Invoke(score); }
        }

        if (y < peakY - cfg.fallThreshold)
            EndGame();
    }

    // Ends the run from outside (rope cut, partner died).
    public void Kill()
    {
        EndGame();
    }

    void EndGame()
    {
        if (over) return;
        over = true;
        RunOver = true;
        Juice.Death();

        // Freeze the player so the corpse doesn't keep swinging.
        foreach (SpringJoint j in GetComponents<SpringJoint>()) Destroy(j);
        // isKinematic, not just zeroed velocity: zeroing alone leaves gravity on,
        // so the corpse immediately starts accelerating downward again and falls
        // forever (caught it at y=-19000 doing 380 u/s).
        var rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.isKinematic = true;
        }
        var controller = GetComponent<WebShooterController>();
        if (controller != null) controller.enabled = false;

        // A run only counts as co-op if the partner is still here at the end.
        // If they left, the whole run is a solo run (owner decision, Q3).
        var p = ProfileManager.Profile;
        bool coop = CoopRunGuard.Coop;
        LastRunCoop = coop;
        int best = coop ? p.coopHighScore : p.highScore;
        bool newHigh = score > best;
        if (newHigh)
        {
            if (coop) p.coopHighScore = score; else p.highScore = score;
            best = score;
            ProfileManager.AddAchievement((coop ? "New co-op best: " : "New personal best: ") + score);
        }

        var cfg = GameConfig.Current;
        LastChestCoins = cfg.chestBaseCoins + score / Mathf.Max(1, cfg.chestScorePerCoin);
        p.coins += LastChestCoins;
        ProfileManager.AddRunScore(score);

        // Per-partner best, kept apart from both bests above. RecordPairScore
        // saves; the solo path saves here. One save per run either way.
        string partnerId = NetworkPlayerSetup.PartnerAuthId;
        if (coop && !string.IsNullOrEmpty(partnerId) && score > 0)
        {
            if (ProfileManager.RecordPairScore(partnerId, NetworkPlayerSetup.PartnerName, score))
                ProfileManager.AddAchievement("Best with " + NetworkPlayerSetup.PartnerName + ": " + score);
        }
        else ProfileManager.Save();

        GameOver?.Invoke(score, best, newHigh);
    }
}
