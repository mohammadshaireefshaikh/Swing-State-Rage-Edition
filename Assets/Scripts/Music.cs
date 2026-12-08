using UnityEngine;
using UnityEngine.SceneManagement;

// Background music, picked from game state and crossfaded (1.2 s):
//   Login scene                  -> signup
//   menu / lobby                 -> Loop-Menu
//   run intro (score < 10)       -> Loading_and_start (0 or 1, random per run)
//   run, score < EasyUntil       -> game_start_easy
//   run, score < MediumUntil     -> game_start_medium
//   run, higher                  -> when_it_gets_difficult
//   dead (game over / chest)     -> Before_death
// Clips come from Resources/JuiceAssets (filled by the editor builder).
public class Music : MonoBehaviour
{
    // Tune these to the difficulty curve.
    public const int EasyUntil = 150, MediumUntil = 400;
    const float Fade = 1.2f, Volume = 0.45f;

    AudioSource a, b; // a = current, b = fading out
    AudioClip want;
    int score;
    bool dead;
    AudioClip intro;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var go = new GameObject("Music");
        DontDestroyOnLoad(go);
        go.AddComponent<Music>();
    }

    void Awake()
    {
        a = Source(); b = Source();
        DemoGameManager.ScoreChanged += s => { score = s; if (s == 0) { dead = false; PickIntro(); } };
        SceneManager.sceneLoaded += (s, m) => { score = 0; dead = false; };
    }

    AudioSource Source()
    {
        var s = gameObject.AddComponent<AudioSource>();
        s.loop = true; s.playOnAwake = false; s.volume = 0f;
        return s;
    }

    void PickIntro()
    {
        var j = JuiceAssets.Get();
        if (j != null) intro = Random.value < 0.5f ? j.runIntro0 : j.runIntro1;
    }

    public static void Died() { var m = FindFirstObjectByType<Music>(); if (m != null) m.dead = true; }

    void Update()
    {
        var j = JuiceAssets.Get();
        if (j == null) return;

        bool playing = GameFlow.Instance != null && GameFlow.Instance.Playing
                       || SceneManager.GetActiveScene().name == ReadyUpController.GameSceneName;
        AudioClip next;
        if (SceneManager.GetActiveScene().name == "Login") next = j.signup;
        else if (!playing) next = j.menu;
        else if (dead) next = j.beforeDeath;
        else if (score < 10) next = intro != null ? intro : j.runEasy;
        else if (score < EasyUntil) next = j.runEasy;
        else if (score < MediumUntil) next = j.runMedium;
        else next = j.runHard;

        if (next != want && next != null)
        {
            want = next;
            (a, b) = (b, a);           // old track becomes the fading one
            a.clip = next; a.time = 0f; a.volume = 0f; a.Play();
        }
        float step = Time.unscaledDeltaTime / Fade * Volume;
        a.volume = Mathf.MoveTowards(a.volume, Volume, step);
        b.volume = Mathf.MoveTowards(b.volume, 0f, step);
        if (b.isPlaying && b.volume <= 0f) b.Stop();
    }
}
