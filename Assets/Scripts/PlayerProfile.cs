using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// One co-op partner's shared best. Scores are PER PAIR, not global: mo+shubham
// keep a different best from mo+ajay, so each friendship has its own record.
//
// Both clients write their own copy after a co-op run (Cloud Save Player Data
// is private, so neither can write into the other's record). That makes this
// client-authoritative and therefore cheatable — acceptable for co-op, and the
// same trade-off the physics already makes.
[Serializable]
public class PairScore
{
    public string friendId;      // partner's Unity PlayerId — the stable key
    public string friendName;    // cached so the list still reads well offline
    public int highScore;
    public string lastPlayedUtc; // ISO-8601, "" when never recorded
}

// Offline player profile persisted as JSON in Application.persistentDataPath.
[Serializable]
public class PlayerProfile
{
    public string playerName = "STICK-MAN";
    public int level = 1;
    public int xp = 20;
    public int xpToNext = 100;
    public int colorIndex = 0;
    public int highScore = 0;

    // Settings live in the profile so they follow the account through Cloud Save
    // instead of being stuck on one machine.
    public float masterVolume = 1f;
    public bool swingKeys = true;
    // On-screen joystick + hand buttons. -1 = auto (on for mobile, off for
    // desktop), 0 = forced off, 1 = forced on. int, not bool, so a touch laptop
    // can opt in without the default flipping for every desktop player.
    public int touchControls = -1;

    // Added for PRD v2. New fields only: renaming an old one would drop that
    // value from every profile already saved in the cloud.
    public int coins = 0;
    public long totalScore = 0;      // every run added up; the level comes from this
    public int coopHighScore = 0;    // highScore above stays the solo best
    public bool rightHand = true;    // which hand shoots the web
    public bool reelKeys = true;     // W/S reel. Off = harder
    public bool qeKeys = true;       // Q/E swing left/right, as in the earlier build. Off = harder
    public bool reducedMotion = false;
    // Painted skin: one "RRGGBB" per body part (PaintUI.Parts order), "" = not painted.
    public string paint = "";
    public List<string> achievements = new List<string> { "Welcome Aboard - created a profile" };

    // Per-partner co-op bests. JsonUtility cannot serialize a Dictionary, so
    // this is a list keyed by friendId — small enough that a linear lookup is
    // cheaper than maintaining a parallel index.
    public List<PairScore> pairScores = new List<PairScore>();
}

public static class ProfileManager
{
    static PlayerProfile cached;

    static string PathOnDisk => Path.Combine(Application.persistentDataPath, "profile.json");

    // WebGL has no real filesystem. Unity maps persistentDataPath to an
    // IndexedDB-backed virtual FS, but a raw File.WriteAllText only lands in
    // memory until an explicit FS.syncfs flush — which Unity performs for
    // PlayerPrefs and not for arbitrary file writes. Progress would therefore
    // vanish on page reload. PlayerPrefs.Save() does flush, so the browser build
    // stores the same JSON there instead.
    const string WebKey = "ss_profile_json";

    static void WriteRaw(string json)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        PlayerPrefs.SetString(WebKey, json);
        PlayerPrefs.Save();
#else
        File.WriteAllText(PathOnDisk, json);
#endif
    }

    static string ReadRaw()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        return PlayerPrefs.GetString(WebKey, null);
#else
        return File.Exists(PathOnDisk) ? File.ReadAllText(PathOnDisk) : null;
#endif
    }

    public static PlayerProfile Profile
    {
        get
        {
            if (cached == null) Load();
            return cached;
        }
    }

    public static void Load()
    {
        try
        {
            string json = ReadRaw();
            if (!string.IsNullOrEmpty(json))
            {
                cached = JsonUtility.FromJson<PlayerProfile>(json);
                if (cached != null) return;
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("Profile load failed, using defaults: " + e.Message);
        }
        cached = new PlayerProfile();
        Save();
    }

    // Raised after every local Save. CloudSaveManager subscribes to push the
    // profile up to Unity Cloud Save (when signed in).
    public static Action CloudPush;

    public static void Save()
    {
        try
        {
            WriteRaw(JsonUtility.ToJson(cached, true));
        }
        catch (Exception e)
        {
            Debug.LogError("Profile save failed: " + e.Message);
        }
        CloudPush?.Invoke();
    }

    public static string ToJson() => JsonUtility.ToJson(Profile);

    // Back to a fresh-install profile, without pushing to the cloud.
    //
    // Called on manual logout. Cloud Save's Pull() seeds a brand-new account
    // from whatever is in profile.json, so a leftover profile would leak the
    // previous player's name, level and high score into the next account that
    // logs in on this machine. Deliberately does NOT invoke CloudPush — that
    // would upload the blank profile over the account we are leaving.
    public static void ResetLocal()
    {
        cached = new PlayerProfile();
        try
        {
            WriteRaw(JsonUtility.ToJson(cached, true));
        }
        catch (Exception e) { Debug.LogWarning("Profile reset failed: " + e.Message); }
    }

    // Overwrite the in-memory + local profile from a cloud JSON blob, without
    // re-triggering a cloud push (avoids a save loop on pull).
    public static void ReplaceFromJson(string json)
    {
        if (string.IsNullOrEmpty(json)) return;
        try
        {
            var loaded = JsonUtility.FromJson<PlayerProfile>(json);
            if (loaded != null)
            {
                cached = loaded;
                WriteRaw(JsonUtility.ToJson(cached, true));
            }
        }
        catch (Exception e) { Debug.LogWarning("Cloud profile parse failed: " + e.Message); }
    }

    public static void AddAchievement(string name)
    {
        if (!Profile.achievements.Contains(name))
        {
            Profile.achievements.Add(name);
            Save();
        }
    }

    // ------------------------------------------------------- pair high scores

    public static PairScore GetPair(string friendId)
    {
        if (string.IsNullOrEmpty(friendId)) return null;
        var list = Profile.pairScores;
        for (int i = 0; i < list.Count; i++)
            if (list[i] != null && list[i].friendId == friendId) return list[i];
        return null;
    }

    public static int GetPairHighScore(string friendId)
    {
        var p = GetPair(friendId);
        return p != null ? p.highScore : 0;
    }

    // Records the result of one co-op run with this partner. Returns true when
    // it beat the pair's previous best. Always saves (and so pushes to cloud),
    // even on a non-record run, so lastPlayedUtc and the cached name stay fresh.
    public static bool RecordPairScore(string friendId, string friendName, int score)
    {
        if (string.IsNullOrEmpty(friendId)) return false;

        var p = GetPair(friendId);
        if (p == null)
        {
            p = new PairScore { friendId = friendId, highScore = 0 };
            Profile.pairScores.Add(p);
        }

        if (!string.IsNullOrWhiteSpace(friendName)) p.friendName = friendName;
        p.lastPlayedUtc = DateTime.UtcNow.ToString("o");

        bool newHigh = score > p.highScore;
        if (newHigh) p.highScore = score;

        Save();
        return newHigh;
    }

    public const int MaxLevel = 1000;
    public const int ScorePerLevel = 1000;

    // One level per 1,000 total score, capped at 1000. The old xp fields are
    // kept and filled from the total so the existing level UI needs no change.
    public static void AddRunScore(int score)
    {
        var p = Profile;
        // Profiles from before the total existed keep the level they had.
        if (p.totalScore < (long)p.level * ScorePerLevel) p.totalScore = (long)p.level * ScorePerLevel;
        p.totalScore += Mathf.Max(0, score);
        p.level = (int)Math.Min(MaxLevel, p.totalScore / ScorePerLevel);
        p.xp = p.level >= MaxLevel ? ScorePerLevel : (int)(p.totalScore % ScorePerLevel);
        p.xpToNext = ScorePerLevel;
    }
}
