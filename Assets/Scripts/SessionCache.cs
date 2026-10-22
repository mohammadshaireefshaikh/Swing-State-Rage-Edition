using System;
using UnityEngine;

// Remembers that this machine has a signed-in account, so the player is not
// asked to log in on every launch.
//
// What is stored: username, PlayerId, and the UTC timestamp of the last
// successful login. NO PASSWORD IS EVER STORED. The actual credential is
// Unity Authentication's own session token, which the Authentication package
// keeps encrypted in PlayerPrefs and which we never read.
//
// The record expires after MaxDays. Unity's own session token lives ~30 days,
// so ours is the stricter of the two and is what actually decides whether the
// login screen appears.
public static class SessionCache
{
    // Re-login is forced once the cached login is this old.
    public const int MaxDays = 7;

    const string UserKey = "ss_session_user";
    const string PlayerIdKey = "ss_session_pid";
    const string StampKey = "ss_session_at";   // DateTime.UtcNow.Ticks as string

    public static string Username => PlayerPrefs.GetString(UserKey, "");
    public static string PlayerId => PlayerPrefs.GetString(PlayerIdKey, "");

    public static bool Exists => !string.IsNullOrEmpty(Username)
                                 && PlayerPrefs.HasKey(StampKey);

    // Age of the cached login. TimeSpan.MaxValue when there is no record, so
    // callers can compare against MaxDays without a null check.
    public static TimeSpan Age
    {
        get
        {
            if (!long.TryParse(PlayerPrefs.GetString(StampKey, ""), out long ticks))
                return TimeSpan.MaxValue;
            var when = new DateTime(ticks, DateTimeKind.Utc);
            // A clock rolled backwards would give a negative age; treat that as
            // expired rather than as an infinitely fresh session.
            var age = DateTime.UtcNow - when;
            return age < TimeSpan.Zero ? TimeSpan.MaxValue : age;
        }
    }

    public static bool IsValid => Exists && Age.TotalDays < MaxDays;

    public static int DaysLeft
    {
        get
        {
            if (!IsValid) return 0;
            return Mathf.Max(0, Mathf.CeilToInt((float)(MaxDays - Age.TotalDays)));
        }
    }

    // Called after every successful manual login/sign-up. Re-stamping on each
    // login means an active player is never logged out, only an absent one.
    public static void Save(string username, string playerId)
    {
        if (string.IsNullOrWhiteSpace(username)) return;
        PlayerPrefs.SetString(UserKey, username);
        PlayerPrefs.SetString(PlayerIdKey, playerId ?? "");
        PlayerPrefs.SetString(StampKey, DateTime.UtcNow.Ticks.ToString());
        PlayerPrefs.Save();
    }

    public static void Clear()
    {
        PlayerPrefs.DeleteKey(UserKey);
        PlayerPrefs.DeleteKey(PlayerIdKey);
        PlayerPrefs.DeleteKey(StampKey);
        PlayerPrefs.Save();
    }

    public static string Describe()
    {
        if (!Exists) return "no cached session";
        return IsValid
            ? Username + " (" + DaysLeft + "d left)"
            : Username + " (expired " + Mathf.FloorToInt((float)Age.TotalDays) + "d old)";
    }
}
