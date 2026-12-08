using UnityEditor;
using UnityEngine;

// Creates / refreshes Resources/JuiceAssets.asset from the imported packs, so
// nothing has to be dragged into the Inspector. Runs after every recompile;
// only fills empty slots, so manual picks in the Inspector are kept.
[InitializeOnLoad]
static class JuiceAssetsBuilder
{
    const string AssetPath = "Assets/Resources/JuiceAssets.asset";
    const string Fx = "Assets/JMO Assets/Cartoon FX Remaster/CFXR Prefabs/";

    static JuiceAssetsBuilder() { EditorApplication.delayCall += Build; }

    [MenuItem("Tools/Swing State/Rebuild Juice Assets")]
    static void Build()
    {
        var a = AssetDatabase.LoadAssetAtPath<JuiceAssets>(AssetPath);
        bool created = a == null;
        if (created) a = ScriptableObject.CreateInstance<JuiceAssets>();

        if (a.coinFx == null) a.coinFx = Load<GameObject>(Fx + "Impacts/CFXR Hit D 3D (Yellow).prefab");
        if (a.comboFx == null) a.comboFx = Load<GameObject>(Fx + "Explosions/CFXR4 Firework HDR Shoot Single (Random Color).prefab");
        if (a.latchFx == null) a.latchFx = Load<GameObject>(Fx + "Misc/CFXR3 Hit Misc A.prefab");
        if (a.deathFx == null) a.deathFx = Load<GameObject>(Fx + "Texts/CFXR _POW_.prefab");
        if (a.ambientLoop == null) a.ambientLoop = Load<AudioClip>("Assets/Vefects/Wind VFX HDRP/SFX/SFX_Vefects_Wind_VFX_Wind_Environmental_Loop_01.wav");

        if (created) AssetDatabase.CreateAsset(a, AssetPath);
        else EditorUtility.SetDirty(a);
        AssetDatabase.SaveAssets();
    }

    static T Load<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>(path);
}
