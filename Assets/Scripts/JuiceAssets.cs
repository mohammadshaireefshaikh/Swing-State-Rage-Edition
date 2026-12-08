using UnityEngine;

// References to imported art the game picks up at runtime (Cartoon FX
// Remaster prefabs, ambient audio). Filled in automatically by
// Editor/JuiceAssetsBuilder.cs; lives at Resources/JuiceAssets.asset.
// Any slot left empty falls back to the code-made effect.
public class JuiceAssets : ScriptableObject
{
    public GameObject coinFx, comboFx, latchFx, deathFx;
    public AudioClip ambientLoop;

    static JuiceAssets cached;
    static bool looked;
    public static JuiceAssets Get()
    {
        if (!looked) { cached = Resources.Load<JuiceAssets>("JuiceAssets"); looked = true; }
        return cached;
    }
}
