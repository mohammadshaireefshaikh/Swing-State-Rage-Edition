using System;
using UnityEngine;

// Endless mode rules (attached to the player). Score = how high you climb
// with the web-swing. The run ends when you fall too far below your peak
// height. Checkpoint/respawn/goal logic was removed for endless mode.
public class DemoGameManager : MonoBehaviour
{
    public float scorePerUnit = 10f;   // score points per world unit climbed
    public float fallThreshold = 12f;  // fall this far below your peak = game over

    public static event Action<int> ScoreChanged;        // live score
    public static event Action<int, int, bool> GameOver; // score, highScore, isNewHigh

    float startY;
    float peakY;
    int score;
    bool over;

    void Start()
    {
        startY = transform.position.y;
        peakY = startY;
        score = 0;
        over = false;
        ScoreChanged?.Invoke(0);
    }

    void Update()
    {
        if (over) return;

        float y = transform.position.y;
        if (y > peakY)
        {
            peakY = y;
            int s = Mathf.FloorToInt((peakY - startY) * scorePerUnit);
            if (s > score) { score = s; ScoreChanged?.Invoke(score); }
        }

        if (y < peakY - fallThreshold)
            EndGame();
    }

    // Ends the run from an external hazard (e.g. hitting a bird).
    public void Kill()
    {
        EndGame();
    }

    void EndGame()
    {
        if (over) return;
        over = true;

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

        bool newHigh = score > ProfileManager.Profile.highScore;
        if (newHigh)
        {
            ProfileManager.Profile.highScore = score;
            ProfileManager.AddAchievement("New personal best: " + score);
            ProfileManager.Save(); // persists highScore + pushes to cloud
        }

        // Co-op runs also count toward the score shared with THIS partner, which
        // is tracked separately from the solo best (and from every other
        // partner). CoopRunGuard banks the same thing when a run ends because
        // somebody disconnected; RecordPairScore is safe to reach twice since it
        // only ever raises the stored value.
        string partnerId = NetworkPlayerSetup.PartnerAuthId;
        if (!string.IsNullOrEmpty(partnerId) && score > 0)
        {
            bool pairBest = ProfileManager.RecordPairScore(
                partnerId, NetworkPlayerSetup.PartnerName, score);
            if (pairBest)
                ProfileManager.AddAchievement(
                    "Best with " + NetworkPlayerSetup.PartnerName + ": " + score);
        }

        GameOver?.Invoke(score, ProfileManager.Profile.highScore, newHigh);
    }
}
