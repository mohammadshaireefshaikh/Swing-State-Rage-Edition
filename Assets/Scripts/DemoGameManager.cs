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
        var rb = GetComponent<Rigidbody>();
        if (rb != null) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
        var controller = GetComponent<WebShooterController>();
        if (controller != null) controller.enabled = false;

        bool newHigh = score > ProfileManager.Profile.highScore;
        if (newHigh)
        {
            ProfileManager.Profile.highScore = score;
            ProfileManager.AddAchievement("New personal best: " + score);
            ProfileManager.Save(); // persists highScore + pushes to cloud
        }

        GameOver?.Invoke(score, ProfileManager.Profile.highScore, newHigh);
    }
}
