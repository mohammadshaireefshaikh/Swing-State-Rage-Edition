#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
#if UNITY_EDITOR_WIN
using Microsoft.Win32;
#endif

// Tools > Swing State > Player Data
//
// One window for everything this game persists:
//   - PlayerPrefs (legacy settings, name-entry flags, cached auth session)
//   - profile.json in persistentDataPath (level, XP, colour, high score, settings)
//   - the signed-in Unity Authentication session
//
// Every destructive button asks for confirmation first.
public class PlayerDataTools : EditorWindow
{
    Vector2 scroll;
    string profilePreview = "";
    bool showPrefs = true, showProfile = true, showCloud = true, showAuth = true;

    static string ProfilePath => Path.Combine(Application.persistentDataPath, "profile.json");

    [MenuItem("Tools/Swing State/Player Data")]
    static void Open()
    {
        GetWindow<PlayerDataTools>("Player Data").minSize = new Vector2(430f, 380f);
    }

    void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);

        EditorGUILayout.HelpBox(
            "Wipe saved data to test a fresh install. Deletions are permanent and " +
            "cannot be undone. Cloud data is not touched by the local buttons.",
            MessageType.Info);

        DrawPrefs();
        EditorGUILayout.Space();
        DrawProfile();
        EditorGUILayout.Space();
        DrawCloud();
        EditorGUILayout.Space();
        DrawAuth();

        EditorGUILayout.EndScrollView();
    }

    // ---------------------------------------------------------------- PlayerPrefs

    void DrawPrefs()
    {
        showPrefs = EditorGUILayout.BeginFoldoutHeaderGroup(showPrefs, "PlayerPrefs");
        if (showPrefs)
        {
            EditorGUILayout.LabelField("Location", EditorStyles.boldLabel);
            EditorGUILayout.SelectableLabel(PrefsLocation(), EditorStyles.textField,
                GUILayout.Height(EditorGUIUtility.singleLineHeight));

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Locate")) LocatePrefs();
            if (GUILayout.Button("Copy Path")) EditorGUIUtility.systemCopyBuffer = PrefsLocation();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("Stored keys", EditorStyles.boldLabel);

            var keys = ReadPrefKeys();
            if (keys.Count == 0)
            {
                EditorGUILayout.LabelField("  (none found)");
            }
            else
            {
                foreach (var k in keys)
                {
                    EditorGUILayout.BeginHorizontal();
                    EditorGUILayout.LabelField(k, GUILayout.MinWidth(140f));
                    if (GUILayout.Button("Delete", GUILayout.Width(70f)))
                    {
                        if (Confirm("Delete PlayerPrefs key?", k))
                        {
                            PlayerPrefs.DeleteKey(k);
                            PlayerPrefs.Save();
                            GUIUtility.ExitGUI();
                        }
                    }
                    EditorGUILayout.EndHorizontal();
                }
            }

            GUI.backgroundColor = new Color(1f, 0.6f, 0.6f);
            if (GUILayout.Button("Delete ALL PlayerPrefs"))
            {
                if (Confirm("Delete ALL PlayerPrefs?",
                        "Clears every key for this project, including the cached login session."))
                {
                    PlayerPrefs.DeleteAll();
                    PlayerPrefs.Save();
                    Debug.Log("PlayerPrefs cleared.");
                    GUIUtility.ExitGUI();
                }
            }
            GUI.backgroundColor = Color.white;
        }
        EditorGUILayout.EndFoldoutHeaderGroup();
    }

    static string PrefsLocation()
    {
#if UNITY_EDITOR_WIN
        return @"HKCU\Software\" + PlayerSettings.companyName + @"\" + PlayerSettings.productName;
#elif UNITY_EDITOR_OSX
        return "~/Library/Preferences/unity." + PlayerSettings.companyName + "." + PlayerSettings.productName + ".plist";
#else
        return "~/.config/unity3d/" + PlayerSettings.companyName + "/" + PlayerSettings.productName;
#endif
    }

    static void LocatePrefs()
    {
#if UNITY_EDITOR_WIN
        // PlayerPrefs live in the registry on Windows, not in a file — open
        // regedit at the right key instead of a folder.
        EditorPrefs.SetString("RegEdit_LastKey", PrefsLocation());
        System.Diagnostics.Process.Start("regedit.exe");
        Debug.Log("PlayerPrefs registry key: " + PrefsLocation() +
                  "  (path copied to clipboard — paste into regedit's address bar)");
        EditorGUIUtility.systemCopyBuffer = "Computer\\" + PrefsLocation();
#else
        EditorUtility.RevealInFinder(PrefsLocation());
#endif
    }

    // Enumerates real keys where the platform allows it; otherwise falls back to
    // the keys this project is known to write.
    static List<string> ReadPrefKeys()
    {
        var found = new List<string>();
#if UNITY_EDITOR_WIN
        string sub = @"Software\" + PlayerSettings.companyName + @"\" + PlayerSettings.productName;
        using (var key = Registry.CurrentUser.OpenSubKey(sub))
        {
            if (key != null)
            {
                foreach (var raw in key.GetValueNames())
                {
                    // Unity appends "_h<hash>" to each stored value name.
                    int h = raw.LastIndexOf("_h");
                    string clean = h > 0 ? raw.Substring(0, h) : raw;
                    if (PlayerPrefs.HasKey(clean)) found.Add(clean);
                }
            }
        }
        if (found.Count > 0) return found;
#endif
        foreach (var k in new[] { "MasterVolume", "SwingKeys", "PlayerName", "PlayerNameSet",
                                  "ss_session_user", "ss_session_pid", "ss_session_at" })
            if (PlayerPrefs.HasKey(k)) found.Add(k);
        return found;
    }

    // ------------------------------------------------------------- profile.json

    void DrawProfile()
    {
        showProfile = EditorGUILayout.BeginFoldoutHeaderGroup(showProfile, "Local Save (profile.json)");
        if (showProfile)
        {
            bool exists = File.Exists(ProfilePath);
            EditorGUILayout.SelectableLabel(ProfilePath, EditorStyles.textField,
                GUILayout.Height(EditorGUIUtility.singleLineHeight));
            EditorGUILayout.LabelField("Status", exists ? "Found" : "Not created yet");

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Open Folder")) EditorUtility.RevealInFinder(ProfilePath);
            if (GUILayout.Button("Copy Path")) EditorGUIUtility.systemCopyBuffer = ProfilePath;
            using (new EditorGUI.DisabledScope(!exists))
            {
                if (GUILayout.Button("View")) profilePreview = File.ReadAllText(ProfilePath);
            }
            EditorGUILayout.EndHorizontal();

            if (!string.IsNullOrEmpty(profilePreview))
            {
                EditorGUILayout.TextArea(profilePreview, GUILayout.MaxHeight(160f));
                if (GUILayout.Button("Hide")) profilePreview = "";
            }

            using (new EditorGUI.DisabledScope(!exists))
            {
                GUI.backgroundColor = new Color(1f, 0.6f, 0.6f);
                if (GUILayout.Button("Delete Local Save"))
                {
                    if (Confirm("Delete profile.json?",
                            "Wipes local level, XP, colour, high score and settings.\n\n" +
                            "Cloud Save is NOT touched — signing in again will pull the cloud copy back."))
                    {
                        File.Delete(ProfilePath);
                        profilePreview = "";
                        Debug.Log("Deleted " + ProfilePath);
                        GUIUtility.ExitGUI();
                    }
                }
                GUI.backgroundColor = Color.white;
            }
        }
        EditorGUILayout.EndFoldoutHeaderGroup();
    }

    // ------------------------------------------------------------------- Cloud

    void DrawCloud()
    {
        showCloud = EditorGUILayout.BeginFoldoutHeaderGroup(showCloud, "Cloud Save");
        if (showCloud)
        {
            // Deleting cloud data needs an authenticated session, which only
            // exists while the game is actually running and signed in.
            bool playing = Application.isPlaying;
            bool signedIn = playing && AuthManager.Instance != null && AuthManager.Instance.IsSignedIn;
            bool ready = signedIn && CloudSaveManager.Instance != null;

            EditorGUILayout.LabelField("Signed in as",
                signedIn ? (AuthManager.Instance.Username + "  (" + AuthManager.Instance.PlayerId + ")") : "—");

            if (!playing)
                EditorGUILayout.HelpBox(
                    "Enter Play mode and log in first — cloud deletion requires a signed-in session.",
                    MessageType.Warning);
            else if (!ready)
                EditorGUILayout.HelpBox("Waiting for sign-in...", MessageType.Warning);

            using (new EditorGUI.DisabledScope(!ready))
            {
                GUI.backgroundColor = new Color(1f, 0.55f, 0.55f);
                if (GUILayout.Button("Delete Cloud Save (this account)"))
                {
                    if (Confirm("Delete cloud save?",
                            "Permanently deletes the cloud profile for '" + AuthManager.Instance.Username +
                            "'.\n\nThis cannot be undone.\n\nTip: delete the local save too, otherwise the " +
                            "next save will upload it again."))
                    {
                        _ = CloudSaveManager.Instance.DeleteCloud();
                    }
                }
                GUI.backgroundColor = Color.white;
            }

            EditorGUILayout.HelpBox(
                "You can also delete or inspect cloud records from the Unity Cloud dashboard: " +
                "Project > Cloud Save > Player Data.",
                MessageType.None);
            if (GUILayout.Button("Open Unity Cloud Dashboard"))
                Application.OpenURL("https://cloud.unity.com/");
        }
        EditorGUILayout.EndFoldoutHeaderGroup();
    }

    // -------------------------------------------------------------------- Auth

    void DrawAuth()
    {
        showAuth = EditorGUILayout.BeginFoldoutHeaderGroup(showAuth, "Login Session");
        if (showAuth)
        {
            EditorGUILayout.HelpBox(
                "Unity Authentication caches a session token so the game can re-sign-in " +
                "silently. Clear it to force the login screen to ask for credentials again.",
                MessageType.None);

            if (GUILayout.Button("Clear Cached Login Session"))
            {
                if (Confirm("Clear login session?",
                        "You will have to type your username and password next launch."))
                {
                    // The token is kept in PlayerPrefs under Unity-internal keys.
                    foreach (var k in new[]
                    {
                        "unity.services.core.installation-id",
                        "unity.services.authentication.session-token",
                        "unity.player_session_id"
                    })
                        PlayerPrefs.DeleteKey(k);
                    PlayerPrefs.Save();
                    Debug.Log("Cached login session cleared.");
                    GUIUtility.ExitGUI();
                }
            }

            GUI.backgroundColor = new Color(1f, 0.55f, 0.55f);
            if (GUILayout.Button("FULL RESET (prefs + local save + session)"))
            {
                if (Confirm("Full local reset?",
                        "Deletes ALL PlayerPrefs, profile.json and the cached session.\n\n" +
                        "Simulates a brand-new install. Cloud data is untouched."))
                {
                    PlayerPrefs.DeleteAll();
                    PlayerPrefs.Save();
                    if (File.Exists(ProfilePath)) File.Delete(ProfilePath);
                    profilePreview = "";
                    Debug.Log("Full local reset done.");
                    GUIUtility.ExitGUI();
                }
            }
            GUI.backgroundColor = Color.white;
        }
        EditorGUILayout.EndFoldoutHeaderGroup();
    }

    static bool Confirm(string title, string message)
    {
        return EditorUtility.DisplayDialog(title, message, "Delete", "Cancel");
    }
}
#endif
