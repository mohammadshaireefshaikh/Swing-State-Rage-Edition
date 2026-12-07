using UnityEngine;

// Every gameplay tunable for the swing, web, tether and score systems lives
// here so the game is tuned in one place. Systems read GameConfig.Current at
// the point of use (never cached), so edits to the asset apply live in Play mode.
[CreateAssetMenu(fileName = "GameConfig", menuName = "Swing State/Game Config")]
public class GameConfig : ScriptableObject
{
    [Header("Web")]
    [Tooltip("Furthest a web can reach to find an anchor.")]
    public float maxWebRange = 10f;
    [Tooltip("How fast a fired web travels to its anchor. 30 = about 0.33 s at max range.")]
    public float webShootSpeed = 30f;
    [Tooltip("Reel-in speed (W / Q, joystick up).")]
    public float pullSpeed = 6f;
    [Tooltip("Slack-out speed (S / E, joystick down).")]
    public float slackSpeed = 6f;
    [Tooltip("Rope stiffness. Applied live to attached webs.")]
    public float spring = 60f;
    [Tooltip("Rope bounce damping. Applied live to attached webs.")]
    public float damper = 8f;
    [Tooltip("Web snaps if rock comes between your hand and the anchor.")]
    public bool cutWebOnObstruction = false;
    [Tooltip("Obstruction check stops this short of the anchor.")]
    public float ropeClearance = 0.5f; // so the surface we're attached to doesn't count as an obstruction
    [Tooltip("Stop reeling before the body is winched into the rock face.")]
    public bool keepRopeDistance = false;
    [Tooltip("Shortest rope when Keep Rope Distance is on.")]
    public float minRopeLength = 2f;

    [Header("Swing")]
    [Tooltip("A / D pump the swing sideways. The Settings menu can also disable this.")]
    public bool swingKeys = true;
    [Tooltip("Sideways acceleration from A / D while attached.")]
    public float swingForce = 10f;
    // Reeling pumps energy into the pendulum on every swing. With nothing to
    // bleed it off the player accelerates without bound, so these cap it.
    [Tooltip("Overall speed cap.")]
    public float maxSpeed = 18f;
    [Tooltip("Separate, tighter cap on upward speed. Stops \"hold W and rocket away\".")]
    public float maxClimbSpeed = 11f;
    [Tooltip("Energy bled off per second while attached.")]
    public float ropeDrag = 0.4f;

    [Header("Tether")]
    [Tooltip("Rope goes taut past this. About one player height (1.8) plus the gap between the two start stages.")]
    public float tetherRestLength = 2.3f;
    [Tooltip("Pull per unit of stretch (acceleration, so mass does not matter).")]
    public float tetherPullStrength = 40f;
    [Tooltip("Cap on the pull. A soft capped spring instead of a hard limit, so two machines that disagree slightly do not fight.")]
    public float tetherMaxForce = 70f;
    [Tooltip("Damps motion along the rope. Stops the two bodies bouncing against each other.")]
    public float tetherDamping = 5f;
    [Tooltip("Seconds to look ahead along the partner's velocity, to hide network delay.")]
    public float tetherLookahead = 0.1f;

    [Header("Tower")]
    [Tooltip("Half the gap between the two walls.")]
    public float towerHalfWidth = 6f;
    [Tooltip("How fast bricks fall. Fixed speed, straight down, so both machines agree.")]
    public float brickSpeed = 7f;
    [Tooltip("Seconds between bricks at the bottom of the tower.")]
    public float brickStartInterval = 3.5f;
    [Tooltip("Seconds between bricks once the score reaches Brick Ramp Score.")]
    public float brickMinInterval = 0.9f;
    public int brickRampScore = 3000;
    [Tooltip("No bricks below this score, so the start is calm.")]
    public int brickStartScore = 100;

    [Header("Rewards")]
    [Tooltip("Chest coins = this + score / Chest Score Per Coin.")]
    public int chestBaseCoins = 5;
    public int chestScorePerCoin = 50;
    [Tooltip("Coins to paint one body part.")]
    public int paintCost = 25;

    [Header("Score and death")]
    [Tooltip("Score points per world unit climbed.")]
    public float scorePerUnit = 10f;
    [Tooltip("Fall this far below your peak = game over.")]
    public float fallThreshold = 20f;

    static GameConfig current;

    // Never null: a missing asset falls back to code defaults so the game
    // still runs, with one warning so the missing file gets noticed.
    public static GameConfig Current
    {
        get
        {
            if (current == null)
            {
                current = Resources.Load<GameConfig>("GameConfig");
                if (current == null)
                {
                    Debug.LogWarning("GameConfig asset missing at Assets/Resources/GameConfig.asset; using built-in defaults.");
                    current = CreateInstance<GameConfig>();
                }
            }
            return current;
        }
    }
}
