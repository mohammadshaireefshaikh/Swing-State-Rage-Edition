using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Forces Play mode to always begin at the Login scene, whatever scene happens
// to be open in the editor.
//
// Why this exists: pressing Play on MainMenu or GameScene skips authentication
// entirely — no username, no cloud profile, and multiplayer silently fails.
// That trap has cost real debugging time, so the editor now removes it.
//
// EditorSceneManager.playModeStartScene is NOT persisted by Unity across
// editor restarts or script reloads, which is why this re-applies on load
// rather than being a one-time setting.
[InitializeOnLoad]
public static class PlayModeStartSceneSetup
{
    const string LoginScenePath = "Assets/Scenes/Login.unity";
    const string MenuPath = "Tools/Swing State/Always Start Play From Login";
    const string PrefKey = "SwingState.AlwaysStartFromLogin";

    static bool Enabled
    {
        get { return EditorPrefs.GetBool(PrefKey, true); } // on by default
        set { EditorPrefs.SetBool(PrefKey, value); }
    }

    static PlayModeStartSceneSetup()
    {
        // Deferred: asset databases are not reliably queryable during static init.
        EditorApplication.delayCall += Apply;
    }

    static void Apply()
    {
        if (!Enabled)
        {
            EditorSceneManager.playModeStartScene = null;
            return;
        }

        var login = AssetDatabase.LoadAssetAtPath<SceneAsset>(LoginScenePath);
        if (login == null)
        {
            Debug.LogWarning("PlayModeStartSceneSetup: " + LoginScenePath +
                             " not found — Play will start from the open scene.");
            return;
        }

        if (EditorSceneManager.playModeStartScene != login)
            EditorSceneManager.playModeStartScene = login;
    }

    [MenuItem(MenuPath)]
    static void Toggle()
    {
        Enabled = !Enabled;
        Apply();
        Debug.Log("Always start Play from Login: " + (Enabled ? "ON" : "OFF"));
    }

    [MenuItem(MenuPath, true)]
    static bool ToggleValidate()
    {
        Menu.SetChecked(MenuPath, Enabled);
        return true;
    }
}
