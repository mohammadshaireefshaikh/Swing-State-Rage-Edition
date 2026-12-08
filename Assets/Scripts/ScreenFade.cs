using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Full-screen dip to black that survives a scene load, so the game -> menu
// reload (and the menu building itself) happens behind black instead of
// popping on screen.
public class ScreenFade : MonoBehaviour
{
    static ScreenFade inst;
    CanvasGroup group;
    const float OutSeconds = 0.25f, InSeconds = 0.35f;

    static ScreenFade Get()
    {
        if (inst != null) return inst;
        var go = new GameObject("ScreenFade");
        DontDestroyOnLoad(go);
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;
        inst = go.AddComponent<ScreenFade>();
        inst.group = go.AddComponent<CanvasGroup>();
        inst.group.alpha = 0f;
        inst.group.blocksRaycasts = false;
        var img = new GameObject("Black").AddComponent<Image>();
        img.transform.SetParent(go.transform, false);
        img.color = Color.black;
        var rt = img.rectTransform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        return inst;
    }

    // Fade to black, then fade back in a couple of frames after the next scene load
    // (gives code-built menus a frame to lay out).
    public static IEnumerator OutThenInOnLoad()
    {
        var f = Get();
        f.group.blocksRaycasts = true;
        SceneManager.sceneLoaded -= f.OnLoaded;
        SceneManager.sceneLoaded += f.OnLoaded;
        yield return f.To(1f, OutSeconds);
    }

    void OnLoaded(Scene s, LoadSceneMode m)
    {
        SceneManager.sceneLoaded -= OnLoaded;
        StartCoroutine(In());
    }

    IEnumerator In()
    {
        yield return null; yield return null;
        yield return To(0f, InSeconds);
        group.blocksRaycasts = false;
    }

    IEnumerator To(float target, float seconds)
    {
        if (ProfileManager.Profile != null && ProfileManager.Profile.reducedMotion) seconds *= 0.5f;
        float from = group.alpha;
        for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
        {
            group.alpha = Mathf.Lerp(from, target, Mathf.SmoothStep(0f, 1f, t / seconds));
            yield return null;
        }
        group.alpha = target;
    }
}
