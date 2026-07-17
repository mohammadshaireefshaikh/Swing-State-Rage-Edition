using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Offline player profile persisted as JSON in Application.persistentDataPath.
[Serializable]
public class PlayerProfile
{
    public string playerName = "STICK-MAN";
    public int level = 1;
    public int xp = 20;
    public int xpToNext = 100;
    public int colorIndex = 0;
    public List<string> achievements = new List<string> { "Welcome Aboard - created a profile" };
}

public static class ProfileManager
{
    static PlayerProfile cached;

    static string PathOnDisk => Path.Combine(Application.persistentDataPath, "profile.json");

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
            if (File.Exists(PathOnDisk))
            {
                cached = JsonUtility.FromJson<PlayerProfile>(File.ReadAllText(PathOnDisk));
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

    public static void Save()
    {
        try
        {
            File.WriteAllText(PathOnDisk, JsonUtility.ToJson(cached, true));
        }
        catch (Exception e)
        {
            Debug.LogError("Profile save failed: " + e.Message);
        }
    }

    public static void AddAchievement(string name)
    {
        if (!Profile.achievements.Contains(name))
        {
            Profile.achievements.Add(name);
            Save();
        }
    }

    public static void AddXp(int amount)
    {
        Profile.xp += amount;
        while (Profile.xp >= Profile.xpToNext)
        {
            Profile.xp -= Profile.xpToNext;
            Profile.level++;
            Profile.xpToNext = 100 + Profile.level * 25;
        }
        Save();
    }
}
