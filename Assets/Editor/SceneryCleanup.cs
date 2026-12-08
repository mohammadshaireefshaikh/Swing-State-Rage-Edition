using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// One-shot: strips the old ice scenery (Mountain_*, FloatingIsland_*, the
// mountain water) from MainMenu and GameScene so new environment art can go
// in. Gameplay objects (towers, stages, HeroIsland, StartRock) are left alone.
// Undo works per scene until it is saved; git has the old scenes too.
static class SceneryCleanup
{
    static readonly string[] Scenes = { "Assets/Scenes/MainMenu.unity", "Assets/Scenes/GameScene.unity" };

    [MenuItem("Tools/Swing State/Remove Ice Scenery")]
    static void Run()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string active = EditorSceneManager.GetActiveScene().path;
        int removed = 0;
        foreach (var path in Scenes)
        {
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            foreach (var root in scene.GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t == null) continue; // parent already removed
                    string n = t.name;
                    if (n.StartsWith("Mountain_") || n.StartsWith("FloatingIsland_"))
                    {
                        var go = PrefabUtility.GetOutermostPrefabInstanceRoot(t.gameObject) ?? t.gameObject;
                        Undo.DestroyObjectImmediate(go);
                        removed++;
                    }
                }
            EditorSceneManager.SaveScene(scene);
        }
        if (!string.IsNullOrEmpty(active)) EditorSceneManager.OpenScene(active);
        Debug.Log("SceneryCleanup: removed " + removed + " ice scenery objects.");
    }
}
