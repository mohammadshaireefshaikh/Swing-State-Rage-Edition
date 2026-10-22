#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

// Intercepts the normal Unity Build button with a release checklist reminder.
//
// Why this exists: mobile/WebGL testing now happens across multiple targets, and
// every release needs deliberate version, service, QA, and deployment checks.
[InitializeOnLoad]
public static class BuildChecklistReminder
{
    const string BuildChecklistPath = "BUILD_CHECKLIST.md";
    const string QaChecklistPath = "MULTI_TARGET_QA_CHECKLIST.md";
    const string MenuPath = "Tools/Swing State/Open Build Checklist";

    static BuildChecklistReminder()
    {
        BuildPlayerWindow.RegisterBuildPlayerHandler(OnBuildRequested);
    }

    static void OnBuildRequested(BuildPlayerOptions options)
    {
        string buildChecklist = FullPath(BuildChecklistPath);
        string qaChecklist = FullPath(QaChecklistPath);

        string message =
            "Before building, confirm the per-release deployment checklist is marked:\n\n" +
            "- Version/bundle changes\n" +
            "- Target platform settings\n" +
            "- Unity Services smoke tests\n" +
            "- Mobile + WebGL QA pass\n" +
            "- Release notes / build output\n\n" +
            "Primary checklist:\n" + buildChecklist + "\n\n" +
            "QA checklist:\n" + qaChecklist;

        int choice = EditorUtility.DisplayDialogComplex(
            "Deployment Checklist Reminder",
            message,
            "Open Checklist",
            "Continue Build",
            "Cancel Build");

        if (choice == 0)
        {
            OpenChecklist();
            Debug.LogWarning("Build cancelled. Review the deployment checklist, then click Build again.");
            return;
        }

        if (choice == 2)
        {
            Debug.Log("Build cancelled from deployment checklist reminder.");
            return;
        }

        BuildPlayerWindow.DefaultBuildMethods.BuildPlayer(options);
    }

    [MenuItem(MenuPath)]
    static void OpenChecklist()
    {
        string path = FullPath(BuildChecklistPath);
        if (!File.Exists(path))
        {
            EditorUtility.DisplayDialog(
                "Checklist Not Found",
                "Could not find " + BuildChecklistPath + " at:\n" + path,
                "OK");
            return;
        }

        EditorUtility.OpenWithDefaultApp(path);
    }

    static string FullPath(string relativePath)
    {
        return Path.GetFullPath(Path.Combine(Application.dataPath, "..", relativePath));
    }
}
#endif
