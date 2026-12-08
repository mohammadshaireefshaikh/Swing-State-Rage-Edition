using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Game feel, all built in code (no imported assets):
//   - coin pickup: gold particle burst + combo popup for quick chains
//   - web latch: small spark + tiny shake
//   - death: short hit-stop + big shake
//   - camera: post-processing look (bloom, vignette, warm grade) and a
//     speed FOV kick while swinging fast
// Everything that moves respects reduced motion.
public class Juice : MonoBehaviour
{
    static Juice inst;
    ParticleSystem burst;
    float lastCoin = -10f;
    int combo;
    float baseFov = -1f;
    AudioSource audio;

    // Short one-shots from Resources/Sfx (Kenney CC0). Master volume is
    // AudioListener.volume, set by SettingsManager.
    public static void Sfx(string name, float pitch = 1f, float vol = 0.8f)
    {
        if (inst == null) return;
        var clip = Resources.Load<AudioClip>("Sfx/" + name);
        if (clip == null) return;
        if (inst.audio == null) { inst.audio = inst.gameObject.AddComponent<AudioSource>(); inst.audio.playOnAwake = false; }
        inst.audio.pitch = pitch * Random.Range(0.96f, 1.04f); // avoids machine-gun repetition
        inst.audio.PlayOneShot(clip, vol);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (inst != null) return;
        var go = new GameObject("Juice");
        DontDestroyOnLoad(go);
        inst = go.AddComponent<Juice>();
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, m) => inst.Look();
        inst.Look();
    }

    static bool Calm => ProfileManager.Profile != null && ProfileManager.Profile.reducedMotion;

    // ---------- events ----------

    public static void Coin(Vector3 pos)
    {
        if (inst == null) return;
        if (!Fx(JuiceAssets.Get()?.coinFx, pos)) inst.Burst(pos, new Color(1f, 0.78f, 0.15f), 14, 5f);
        int combo = Time.unscaledTime - inst.lastCoin < 1.5f ? inst.combo + 1 : 1;
        inst.combo = combo;
        inst.lastCoin = Time.unscaledTime;
        Sfx(combo % 2 == 0 ? "coin2" : "coin", 1f + Mathf.Min(combo - 1, 8) * 0.06f, 0.6f); // pitch climbs with the chain
        if (combo >= 3 && combo % 3 == 0) { Sfx("combo", 1f, 0.5f); Fx(JuiceAssets.Get()?.comboFx, pos); }
        if (combo >= 3)
            TowerSpawner.Popup("x" + combo + " COMBO!", pos + Vector3.up * 0.8f, new Color(1f, 0.45f, 0.75f));
    }

    public static void Latch(Vector3 pos)
    {
        if (inst == null) return;
        if (!Fx(JuiceAssets.Get()?.latchFx, pos)) inst.Burst(pos, new Color(0.85f, 0.95f, 1f), 6, 3f);
        CameraFollow.Shake(0.04f);
        Sfx("latch", 1f, 0.35f);
    }

    public static void Death()
    {
        if (inst == null) return;
        var cam = Camera.main;
        if (cam != null) Fx(JuiceAssets.Get()?.deathFx, cam.transform.position + cam.transform.forward * 6f);
        CameraFollow.Shake(0.5f);
        Music.Died();
        Sfx("death", 0.9f, 0.9f);
        if (!Calm) inst.StartCoroutine(inst.HitStop(0.12f));
    }

    // Imported Cartoon FX prefab, if the slot is filled. Returns false so the
    // caller can fall back to the code-made burst.
    static bool Fx(GameObject prefab, Vector3 pos)
    {
        if (prefab == null) return false;
        var go = Instantiate(prefab, pos, Quaternion.identity);
        Destroy(go, 3f); // CFXR effects are all under 3 s
        return true;
    }

    // Wind at altitude under everything; quiet so it never fights the SFX.
    AudioSource ambient;
    void Ambient()
    {
        var clip = JuiceAssets.Get()?.ambientLoop;
        if (clip == null || (ambient != null && ambient.isPlaying)) return;
        if (ambient == null) ambient = gameObject.AddComponent<AudioSource>();
        ambient.clip = clip; ambient.loop = true; ambient.volume = 0.12f; ambient.Play();
    }

    IEnumerator HitStop(float seconds)
    {
        float was = Time.timeScale;
        Time.timeScale = 0.05f;
        yield return new WaitForSecondsRealtime(seconds);
        if (Time.timeScale == 0.05f) Time.timeScale = was; // pause menu may have taken over
    }

    // ---------- particles ----------

    void Burst(Vector3 pos, Color c, int count, float speed)
    {
        if (burst == null) burst = MakeBurst();
        var e = new ParticleSystem.EmitParams { position = pos, startColor = c, applyShapeToPosition = true };
        if (Calm) count = Mathf.Max(1, count / 3);
        for (int i = 0; i < count; i++)
        {
            e.velocity = Random.onUnitSphere * speed * Random.Range(0.4f, 1f);
            e.startSize = Random.Range(0.08f, 0.2f);
            burst.Emit(e, 1);
        }
    }

    ParticleSystem MakeBurst()
    {
        var go = new GameObject("JuiceBurst");
        go.transform.SetParent(transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.startLifetime = 0.55f;
        main.gravityModifier = 0.6f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 400;
        var em = ps.emission; em.enabled = false;
        var sh = ps.shape; sh.enabled = false;
        var sz = ps.sizeOverLifetime; sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));
        var r = go.GetComponent<ParticleSystemRenderer>();
        var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader != null) r.sharedMaterial = new Material(shader);
        ps.Play();
        return ps;
    }

    // ---------- camera look ----------

    void Look()
    {
        Ambient();
        var cam = Camera.main;
        if (cam == null) return;
        baseFov = -1f;
        var data = cam.GetUniversalAdditionalCameraData();
        if (data != null) data.renderPostProcessing = true;

        // Reuse the scene's global volume if there is one; add only missing effects.
        Volume vol = null;
        foreach (var v in FindObjectsByType<Volume>(FindObjectsSortMode.None))
            if (v.isGlobal) { vol = v; break; }
        if (vol == null)
        {
            vol = new GameObject("JuiceVolume").AddComponent<Volume>();
            vol.isGlobal = true;
        }
        var p = vol.profile; // runtime copy, never edits the asset
        if (p == null) p = vol.profile = ScriptableObject.CreateInstance<VolumeProfile>();

        if (!p.Has<Bloom>())
        {
            var b = p.Add<Bloom>(true);
            b.intensity.Override(0.6f); b.threshold.Override(1.0f); b.scatter.Override(0.65f);
        }
        if (!p.Has<Vignette>())
        {
            var v = p.Add<Vignette>(true);
            v.intensity.Override(0.28f); v.smoothness.Override(0.45f);
        }
        if (!p.Has<ColorAdjustments>())
        {
            var c = p.Add<ColorAdjustments>(true);
            c.saturation.Override(12f); c.contrast.Override(8f); c.postExposure.Override(0.1f);
        }
        if (!p.Has<Tonemapping>())
            p.Add<Tonemapping>(true).mode.Override(TonemappingMode.ACES);
    }

    // Fredoka (OFL) on every TMP text, code-built ones included.
    // ponytail: 1 s scan of live texts; a font hook in each builder is the upgrade if menus grow.
    TMP_FontAsset fredoka;
    float nextFontScan;
    void SwapFonts()
    {
        if (fredoka == null)
        {
            var f = Resources.Load<Font>("Fonts/Fredoka");
            if (f == null) { nextFontScan = float.MaxValue; return; }
            fredoka = TMP_FontAsset.CreateFontAsset(f);
        }
        foreach (var txt in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (txt.font != fredoka) txt.font = fredoka;
    }

    // Speed FOV kick while swinging fast: sells velocity.
    void LateUpdate()
    {
        if (Time.unscaledTime >= nextFontScan) { nextFontScan = Time.unscaledTime + 1f; SwapFonts(); }

        var cam = Camera.main;
        var follow = cam != null ? cam.GetComponent<CameraFollow>() : null;
        if (follow == null || !follow.enabled || follow.target == null) { baseFov = -1f; return; }
        if (baseFov < 0f) baseFov = cam.fieldOfView;
        var rb = follow.target.GetComponent<Rigidbody>();
        float speed = rb != null && !rb.isKinematic ? rb.linearVelocity.magnitude : 0f;
        float kick = Calm ? 0f : Mathf.Clamp01((speed - 8f) / 20f) * 8f;
        cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, baseFov + kick, 1f - Mathf.Exp(-6f * Time.unscaledDeltaTime));
    }
}
